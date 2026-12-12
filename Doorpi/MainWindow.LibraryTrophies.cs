using System.IO;
using System.Text.Json;
using Doorpi.Storage;
using Doorpi.Steam;
using System.Windows.Threading;

namespace Doorpi;
public partial class MainWindow
{
    private bool _trophyServicesStarted;
    private string _trophySessionOwner="";
    private long _trophySessionGeneration=-1;
    private LocalTrophySession? _localSession;
    private bool _gameLaunchPreparing;
    private sealed record PreparedTrophyGame(string Identifier, string Owner, long Generation, int App, GameModel Game, LocalTrophySession Session);
    private volatile PreparedTrophyGame? _preparedTrophySession;
    private PreparedTrophyGame? _awaitingTrophyClock;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, Lazy<int>> _runningTrophyProbes = new();

    private static string ProbeSignature(GameModel game, long stamp) =>
        JsonSerializer.Serialize(new[]{"4",game.Id,game.Path,game.LaunchUrl,game.Source,stamp.ToString()});

    private int ProbeLocalGame(GameModel game, string signature)
    {
        var probe = _runningTrophyProbes.GetOrAdd(signature, _ => new Lazy<int>(() => LocalSteamCatalog.Identify(game)));
        try { return probe.Value; }
        finally { _runningTrophyProbes.TryRemove(new KeyValuePair<string, Lazy<int>>(signature, probe)); }
    }

    private sealed record AdditionTrophies(string Signature, int App, SteamGameData? Catalog);

    private async Task<SteamGameData> FetchLibraryCatalogAsync(int app, string name)
    {
        try { return await LocalSteamCatalog.FetchAsync(SteamHttpClient,app,name).ConfigureAwait(false); }
        catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or InvalidDataException or TaskCanceledException)
        {
            var install=GetSteamInstallPath();
            if(string.IsNullOrEmpty(install)) install=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),"Steam");
            var schema=Path.Combine(install,"appcache","stats",$"UserGameStatsSchema_{app}.bin");
            if (!File.Exists(schema)) throw;
            var items=SteamCachedAchievements.ReadCatalog(schema,app);
            if (items.Count==0) throw;
            return new(){AppId=app,Name=name,AchievementsCheckedUtc=DateTimeOffset.UtcNow.AddDays(-7),Achievements=items};
        }
    }

    private async Task<AdditionTrophies?> ReadAdditionTrophiesAsync(GameModel game, string dir)
    {
        bool store = LocalSteamCatalog.IsStoreGame(game);
        int app = SteamHistoryImport.AppIdFromUrl(game.LaunchUrl);
        if (store && app <= 0) return null;
        var stamp = store ? 0 : File.GetLastWriteTimeUtc(game.Path).Ticks;
        var signature = ProbeSignature(game,stamp);
        if (!store)
        {
            try { app = ProbeLocalGame(game,signature); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                System.Diagnostics.Debug.WriteLine("[Steam discovery] "+ex.Message);
                return null;
            }
        }
        if (app <= 0 || ReadProfileCatalogs(dir)?.GetValueOrDefault(app)?.Achievements.Count > 0 ||
            SteamProfileStore.Read(dir)?.Games.Any(g=>g.AppId==app && g.Achievements.Count>0)==true)
            return new(signature,app,null);
        try
        {
            var catalog = await FetchLibraryCatalogAsync(app,game.Name).ConfigureAwait(false);
            return new(signature,app,catalog);
        }
        catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or IOException or InvalidDataException or
            TaskCanceledException or JsonException or KeyNotFoundException or InvalidOperationException or System.Text.RegularExpressions.RegexMatchTimeoutException)
        {
            System.Diagnostics.Debug.WriteLine("[Steam catalog] "+ex.Message);
            return new(signature,app,null);
        }
    }

    private void CommitGameAddition(List<GameModel> games, GameModel game, AdditionTrophies? result,
        string dir, string owner, long profileRevision)
    {
        var writes = new Dictionary<string,string?>();
        var revisions = new Dictionary<string,long>{[Path.Combine(dir,"user.json")]=profileRevision};
        Dictionary<int,SteamGameData>? catalogs = null;
        if (result != null)
        {
            var index = Path.Combine(dir,"local-steam-scan-v1.json");
            revisions[index]=StateStorage.GetRevision(index);
            var probes=StateStorage.Exists(index) ? JsonSerializer.Deserialize<Dictionary<string,int>>(StateStorage.ReadAllText(index))
                ?? throw new InvalidDataException("Índice de jogos inválido.") : new();
            probes[result.Signature]=result.App;
            writes[index]=JsonSerializer.Serialize(probes);
            if (result.Catalog != null)
            {
                var cache=Path.Combine(dir,"local-steam-catalogs.json");
                revisions[cache]=StateStorage.GetRevision(cache);
                catalogs=ProfileSync.ProfileSyncEngine.MergeCatalogs(ReadProfileCatalogs(dir),new(){[result.App]=result.Catalog});
                writes[cache]=JsonSerializer.Serialize(catalogs);
            }
        }
        game.LocalSteamAppId = result?.App ?? 0;
        game.CatalogLookupHandled = game.IgdbId > 0 || Social.SocialSnapshot.SteamId(game) > 0;
        games.Add(game);
        SaveGames(games,writes,revisions);
        if (result is {App: >0})
        {
            if (CatalogOwnerMatches)
            {
                if (catalogs != null) _localCatalogs=catalogs;
                foreach (var alias in new[]{game.Id,game.Path,game.LaunchUrl})
                    if (!string.IsNullOrEmpty(alias)) _sessionTrophyIds[alias]=(result.App,LocalSteamCatalog.IsStoreGame(game));
            }
            if (catalogs!=null) ScheduleProfileSync(owner);
            PublishTrophyChange(owner);
        }
    }

    private async Task PrepareLocalTrophyLaunch(GameModel game, string identifier)
    {
        _preparedTrophySession = null;
        Interlocked.Exchange(ref _awaitingTrophyClock,null);
        if (LocalSteamCatalog.IsStoreGame(game)) return;
        var owner = currentUserId;
        var generation = _themeProfileGeneration;
        var dir = Path.Combine(dataFolder,"users",ProfileSync.GoogleOAuthClient.SafeProfileId(owner));
        var userPath = Path.Combine(dir,"user.json");
        var gamesPath = Path.Combine(dir,"games.json");
        var revision = StateStorage.GetRevision(userPath);
        var libraryRevision = StateStorage.GetRevision(gamesPath);
        var knownNames = ProfileGameNames(dir,LoadGameHistoryForOwner(owner));
        var result = await Task.Run(() =>
        {
            var signature = ProbeSignature(game, File.GetLastWriteTimeUtc(game.Path).Ticks);
            var index = Path.Combine(dir,"local-steam-scan-v1.json");
            var cached = StateStorage.Exists(index)
                ? JsonSerializer.Deserialize<Dictionary<string,int>>(StateStorage.ReadAllText(index)) ?? throw new InvalidDataException()
                : new Dictionary<string,int>();
            if (!cached.TryGetValue(signature, out int app)) app = ProbeLocalGame(game, signature);
            if (app<=0) app=knownNames.GetValueOrDefault(NormalizeGameName(game.Name));
            var session = new LocalTrophySession(DateTimeOffset.UtcNow);
            if (app > 0)
                foreach (var path in session.ProgressSources(app, game.Path))
                    session.SetBaseline(path, LocalTrophySession.Read(path));
            return (app, session);
        });
        if (currentUserId != owner || generation != _themeProfileGeneration || StateStorage.GetRevision(userPath) != revision ||
            StateStorage.GetRevision(gamesPath) != libraryRevision) throw new OperationCanceledException();
        if (result.app <= 0) return;
        _preparedTrophySession = new(identifier,owner,generation,result.app,game,result.session);
    }
    private Dictionary<int,GameModel> _registeredSteamGames = new();
    private Dictionary<int,SteamGameData> _localCatalogs = new();
    private Dictionary<string,(int App,bool Official)> _sessionTrophyIds = new(StringComparer.OrdinalIgnoreCase);
    private (int App,bool Official) _recentTrophySession;
    private DateTimeOffset _recentTrophyUntil;
    private (int App,bool Official) CurrentTrophySession()
    {
        if (!CatalogOwnerMatches || _trophySessionOwner!=currentUserId || _trophySessionGeneration!=_themeProfileGeneration) return default;
        if (_gameSessionActive)
        {
            var identifier = _activeSessionGameId ?? "";
            var explicitApp=SteamHistoryImport.AppIdFromUrl(identifier);
            var prepared = _preparedTrophySession;
            _recentTrophySession=prepared != null && prepared.Session == _localSession && prepared.Identifier == identifier
                ? (prepared.App,false) : explicitApp>0 ? (explicitApp,true) : _sessionTrophyIds.GetValueOrDefault(identifier);
            _recentTrophyUntil=DateTimeOffset.UtcNow.AddSeconds(20);
        }
        return DateTimeOffset.UtcNow <= _recentTrophyUntil ? _recentTrophySession : default;
    }
    private string _catalogOwner = "";
    private long _catalogGeneration = -1;
    private bool CatalogOwnerMatches => _interactiveUserSessionStarted && _catalogOwner == currentUserId && _catalogGeneration == _themeProfileGeneration;

    private void ReconcileTrophyObservations(string dir, string owner, long revision, SteamProfileData? official)
    {
        var path = Path.Combine(dir,"local-trophy-observations.json");
        var version = StateStorage.GetRevision(path);
        var queue = ReadLocalTrophies(path);
        if (queue.Count == 0) return;
        var ledgerPath = LocalTrophyLedger(dir);
        var ledgerVersion = StateStorage.GetRevision(ledgerPath);
        var ledger = ReadLocalTrophies(ledgerPath);
        var changed = false;
        foreach (var item in queue.ToArray())
        {
            var slash = item.Key.IndexOf('/');
            if (slash < 1 || !int.TryParse(item.Key[..slash],out var app)) continue;
            var catalog = _localCatalogs.GetValueOrDefault(app) ?? official?.Games.Find(game=>game.AppId==app);
            if (catalog?.Achievements.Any(a=>a.ApiName==item.Key[(slash+1)..]) != true) continue;
            ledger.TryAdd(item.Key,item.Value);
            queue.Remove(item.Key);
            changed = true;
        }
        if (!changed) return;
        StateStorage.WriteBatchIfRevision(new Dictionary<string,string?> {
            [path]=JsonSerializer.Serialize(queue),[ledgerPath]=JsonSerializer.Serialize(ledger)
        },new Dictionary<string,long> {
            [path]=version,[ledgerPath]=ledgerVersion,[Path.Combine(dir,"user.json")]=revision
        });
        ScheduleProfileSync(owner);
        PublishTrophyChange(owner);
    }
    private void StartLibraryTrophies()
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        bool busy=false;
        bool fetching=false;
        var nextScan=DateTimeOffset.MinValue;
        var nextCatalogCheck=DateTimeOffset.MinValue;
        var retry=new Dictionary<int,DateTimeOffset>();
        long scannedRevision=-1;
        var probes=new Dictionary<string,int>();
        timer.Tick += async (_,_) =>
        {
            if(busy || !_interactiveUserSessionStarted || string.IsNullOrEmpty(currentUserId)) return;
            busy=true;
            try
            {
                var owner=currentUserId;
                var generation=_themeProfileGeneration;
                string dir=Path.Combine(dataFolder,"users",ProfileSync.GoogleOAuthClient.SafeProfileId(owner));
                string cache=Path.Combine(dir,"local-steam-catalogs.json");
                if(!CatalogOwnerMatches)
                {
                    _catalogOwner=owner; _catalogGeneration=generation; _registeredSteamGames=new(); _localCatalogs=new();
                    _sessionTrophyIds.Clear(); _recentTrophySession=default; _recentTrophyUntil=default;
                    retry.Clear();nextScan=DateTimeOffset.MinValue;scannedRevision=-1;
                    var index=Path.Combine(dir,"local-steam-scan-v1.json");
                    probes=StateStorage.Exists(index) ? JsonSerializer.Deserialize<Dictionary<string,int>>(StateStorage.ReadAllText(index)) ?? throw new InvalidDataException() : new();
                    if(StateStorage.Exists(cache)) _localCatalogs=ReadProfileCatalogs(dir)!;
                }
                var userPath=Path.Combine(dir,"user.json");
                var revision=StateStorage.GetRevision(userPath);
                var gamesPath=Path.Combine(dir,"games.json");
                var libraryRevision=StateStorage.GetRevision(gamesPath);
                bool Current() => _interactiveUserSessionStarted && currentUserId==owner && generation==_themeProfileGeneration && StateStorage.GetRevision(userPath)==revision && StateStorage.GetRevision(gamesPath)==libraryRevision;
                if(libraryRevision!=scannedRevision || DateTimeOffset.UtcNow>=nextScan)
                {
                    bool repaired=SteamProfileStore.ArchiveUnverifiedCacheRows(dir);
                    if(repaired) { ScheduleProfileSync(owner); PublishTrophyChange(owner); }
                    var games=LoadGames().ToArray();
                    var knownNames=ProfileGameNames(dir,LoadGameHistoryForOwner(owner));
                    var indexPath=Path.Combine(dir,"local-steam-scan-v1.json");
                    var indexRevision=StateStorage.GetRevision(indexPath);
                    var refreshed=new Dictionary<string,int>();
                    var sessions=new Dictionary<string,(int App,bool Official)>(StringComparer.OrdinalIgnoreCase);
                    var discovered=await Task.Run(() =>
                    {
                        var ids=new Dictionary<int,GameModel>();
                        foreach(var game in games)
                        {
                            try
                            {
                                bool store=LocalSteamCatalog.IsStoreGame(game);
                                var steamId=SteamHistoryImport.AppIdFromUrl(game.LaunchUrl);
                                if(store && steamId==0) continue;
                                long stamp=0;
                                if(!store)
                                {
                                    var file=new FileInfo(game.Path);
                                    if(!file.Exists) continue;
                                    stamp=file.LastWriteTimeUtc.Ticks;
                                }
                                var signature=ProbeSignature(game,stamp);
                                if(!probes.TryGetValue(signature,out int id)) id=steamId>0 ? steamId : ProbeLocalGame(game,signature);
                                refreshed[signature]=id;
                                if(id<=0) id=knownNames.GetValueOrDefault(NormalizeGameName(game.Name));
                                if(id<=0) continue;
                                if(!ids.ContainsKey(id) || !store) ids[id]=game;
                                foreach(var alias in new[]{game.Id,game.Path,game.LaunchUrl})
                                    if(!string.IsNullOrEmpty(alias)) sessions[alias]=(id,store);
                            }
                            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or ArgumentException) { }
                        }
                        return ids;
                    });
                    if(!Current()) return;
                    bool changed = sessions.Count != _sessionTrophyIds.Count ||
                        sessions.Any(entry => !_sessionTrophyIds.TryGetValue(entry.Key, out var prior) || prior != entry.Value);
                    if(!StateStorage.Exists(indexPath) || probes.Count!=refreshed.Count || refreshed.Any(p=>!probes.TryGetValue(p.Key,out var value) || value!=p.Value))
                        StateStorage.WriteBatchIfRevision(new Dictionary<string,string?>{[indexPath]=JsonSerializer.Serialize(refreshed)},new Dictionary<string,long>{[indexPath]=indexRevision,[userPath]=revision,[gamesPath]=libraryRevision});
                    probes=refreshed;scannedRevision=libraryRevision;_sessionTrophyIds=sessions;
                    _registeredSteamGames=discovered;
                    nextScan=DateTimeOffset.UtcNow.AddMinutes(5);
                    nextCatalogCheck=DateTimeOffset.MinValue;
                    ReconcileTrophyObservations(dir,owner,revision,ReadSteamPresentation(dir,generation));
                    if(changed) PublishTrophyChange(owner);
                }
                if (!fetching && _registeredSteamGames.Count > 0 && DateTimeOffset.UtcNow >= nextCatalogCheck)
                {
                    fetching=true;
                    _ = RefreshCatalogAsync();
                }

                async Task RefreshCatalogAsync()
                {
                    try
                    {
                        var officialData=ReadSteamPresentation(dir,generation);
                        var playing=CurrentTrophySession().App;
                        var candidate=_registeredSteamGames.OrderByDescending(pair=>pair.Key==playing).FirstOrDefault(pair=>!(LocalSteamCatalog.IsStoreGame(pair.Value) && officialData?.Games.Any(g=>g.AppId==pair.Key && g.AchievementsCheckedUtc.HasValue)==true) && retry.GetValueOrDefault(pair.Key)<=DateTimeOffset.UtcNow &&
                            (!_localCatalogs.TryGetValue(pair.Key,out var c) || c.AchievementsCheckedUtc<DateTimeOffset.UtcNow.AddDays(-7)));
                        if(candidate.Key==0)
                        {
                            nextCatalogCheck = DateTimeOffset.UtcNow.AddMinutes(1);
                            return;
                        }
                        retry[candidate.Key]=DateTimeOffset.UtcNow.AddHours(1);
                        long cacheRevision=StateStorage.GetRevision(cache);
                        var fetched=await Task.Run(()=>FetchLibraryCatalogAsync(candidate.Key,candidate.Value.Name));
                        if(!Current()) { if (owner==currentUserId && generation==_themeProfileGeneration) retry.Remove(candidate.Key); return; }
                        var catalogs=ProfileSync.ProfileSyncEngine.MergeCatalogs(ReadProfileCatalogs(dir),new(){[candidate.Key]=fetched})!;
                        StateStorage.WriteBatchIfRevision(new Dictionary<string,string?>{[cache]=JsonSerializer.Serialize(catalogs)},new Dictionary<string,long>{[cache]=cacheRevision,[userPath]=revision,[gamesPath]=libraryRevision});
                        _localCatalogs=catalogs;
                        ReconcileTrophyObservations(dir,owner,revision,officialData);
                        ScheduleProfileSync(owner);PublishTrophyChange(owner);
                    }
                    catch(Exception ex) { System.Diagnostics.Debug.WriteLine("[Steam catalog] "+ex.Message); }
                    finally { fetching=false; }
                }
            }
            catch(Exception ex){System.Diagnostics.Debug.WriteLine("[Local catalog] "+ex.Message);}
            finally{busy=false;}
        };
        var watch=new DispatcherTimer{Interval=TimeSpan.FromSeconds(2)};
        bool watching=false;
        watch.Tick+=async (_,_) =>
        {
            if(watching || !CatalogOwnerMatches || string.IsNullOrWhiteSpace(currentUserId))return;
            string owner=currentUserId;
            long generation = _themeProfileGeneration;
            string dir=Path.Combine(dataFolder,"users",ProfileSync.GoogleOAuthClient.SafeProfileId(owner));
            string userPath=Path.Combine(dir,"user.json");
            try
            {
                watching=true;
                var active=CurrentTrophySession();
                var prepared = _preparedTrophySession;
                var id = active.App;
                var game = prepared?.Session == _localSession && prepared?.App == id ? prepared.Game : _registeredSteamGames.GetValueOrDefault(id);
                if (id > 0 && !active.Official && game != null)
                {
                    long revision=StateStorage.GetRevision(userPath);
                    var session=_localSession;
                    if(session==null)return;
                    var observed=new Dictionary<string,long>();
                    var samples=await Task.Run(()=> session.ProgressSources(id,game.Path).Select(path=>(Path:path,Data:LocalTrophySession.Read(path))).ToArray());
                    if(!CatalogOwnerMatches || currentUserId!=owner || generation!=_themeProfileGeneration || session!=_localSession || CurrentTrophySession()!=active || StateStorage.GetRevision(userPath)!=revision) return;
                    var official = ReadSteamPresentation(dir, generation)?.Games.Find(g => g.AppId == id);
                    var catalog = _localCatalogs.GetValueOrDefault(id) ?? (official?.AchievementsCheckedUtc != null ? official : null);
                    foreach(var sample in samples)
                        foreach(var (key,stamp) in session.Observe(sample.Path,sample.Data))
                            observed[key]=stamp;
                    if (catalog == null)
                    {
                        if (observed.Count > 0)
                        {
                            var path = Path.Combine(dir,"local-trophy-observations.json");
                            var version = StateStorage.GetRevision(path);
                            var queue = ReadLocalTrophies(path);
                            foreach (var item in observed) queue.TryAdd(id+"/"+item.Key,item.Value);
                            StateStorage.WriteBatchIfRevision(new Dictionary<string,string?>{[path]=JsonSerializer.Serialize(queue)},
                                new Dictionary<string,long>{[path]=version,[userPath]=revision});
                            session.Acknowledge(observed.Keys);
                        }
                        return;
                    }
                    var definitions = catalog.Achievements.Select(a=>a.ApiName).ToHashSet(StringComparer.Ordinal);
                    foreach (var key in observed.Keys.Where(key=>!definitions.Contains(key)).ToArray()) observed.Remove(key);
                    var added=observed.Keys.ToArray();
                    if(added.Length==0) return;
                    string ledgerPath=LocalTrophyLedger(dir);
                    long ledgerRevision=StateStorage.GetRevision(ledgerPath);
                    var ledger=ReadLocalTrophies(ledgerPath);
                    var fresh = added.Where(key => !ledger.ContainsKey(id + "/" + key)).ToHashSet(StringComparer.Ordinal);
                    if(fresh.Count>0)
                    {
                        var earnedBefore = EarnedTrophyIds(catalog, official, ledger);
                        bool platinum = ReachedFullTrophySet(catalog, earnedBefore, fresh, fresh);
                        foreach (string key in fresh)
                            ledger.Add(id + "/" + key, observed[key]);
                        StateStorage.WriteBatchIfRevision(new Dictionary<string,string?>{[ledgerPath]=JsonSerializer.Serialize(ledger)},new Dictionary<string,long>{[ledgerPath]=ledgerRevision,[userPath]=revision});
                        ScheduleProfileSync(owner);PublishTrophyChange(owner);
                        ShowLocalTrophy(game.Name, catalog.Achievements.Where(a=>fresh.Contains(a.ApiName)), followedByPlatinum: platinum);
                    }
                    session.Acknowledge(added);

                }
            }
            catch(Exception ex){System.Diagnostics.Debug.WriteLine("[Local trophies] "+ex.Message);}
            finally{watching=false;}
        };
        watch.Start();
        Closed+=(_,_)=>watch.Stop();
        timer.Start();
        Closed+=(_,_)=>timer.Stop();
    }

    private static HashSet<string> EarnedTrophyIds(SteamGameData catalog, SteamGameData? official,
        IReadOnlyDictionary<string, long> ledger)
    {
        var ids = (official?.Achievements ?? []).Where(item => item.Unlocked)
            .Select(item => item.ApiName).ToHashSet(StringComparer.Ordinal);
        foreach (var item in catalog.Achievements)
        {
            if (ledger.ContainsKey(catalog.AppId + "/" + item.ApiName))
                ids.Add(item.ApiName);
        }
        return ids;
    }

    private static bool ReachedFullTrophySet(SteamGameData catalog, IReadOnlySet<string> earnedBefore,
        IReadOnlySet<string> observed, IReadOnlySet<string> earnedInSession)
    {
        bool earnedLastTrophyInSession = false;
        foreach (var item in catalog.Achievements)
        {
            if (earnedBefore.Contains(item.ApiName)) continue;
            if (!observed.Contains(item.ApiName)) return false;
            earnedLastTrophyInSession |= earnedInSession.Contains(item.ApiName);
        }
        return earnedLastTrophyInSession;
    }

    private static Dictionary<int,SteamGameData>? ReadProfileCatalogs(string directory)
    {
        string path=Path.Combine(directory,"local-steam-catalogs.json");
        return StateStorage.Exists(path) ? JsonSerializer.Deserialize<Dictionary<int,SteamGameData>>(StateStorage.ReadAllText(path)) ?? throw new InvalidDataException("Catálogo inválido.") : null;
    }

    private List<SteamGameData> ProfileTrophyGames(string directory, SteamProfileData? profile,
        Dictionary<int, SteamGameData>? localCatalogs = null)
    {
        localCatalogs ??= ReadProfileCatalogs(directory) ?? new();
        var official=(profile?.Games ?? []).ToDictionary(g=>g.AppId);
        var catalogs=official.Values.Where(g=>g.AchievementsCheckedUtc.HasValue && g.Name!=$"Steam {g.AppId}").ToDictionary(g=>g.AppId);
        foreach(var (app,catalog) in localCatalogs) catalogs[app]=catalog;
        var ledger=ReadLocalTrophies(LocalTrophyLedger(directory));
        var games=new List<SteamGameData>();
        foreach(var (app,catalog) in catalogs)
        {
            var projection=new SteamGameData {AppId=app,Name=catalog.Name,AchievementsCheckedUtc=catalog.AchievementsCheckedUtc,
                Achievements=catalog.Achievements.Select(a=>
                {
                    bool earned=ledger.TryGetValue(app+"/"+a.ApiName,out var stamp);
                    return new SteamAchievementData{AppId=app,ApiName=a.ApiName,Name=a.Name,Description=a.Description,IconUrl=a.IconUrl,
                        IconFile=a.IconFile,GlobalUnlockPercent=a.GlobalUnlockPercent,Unlocked=earned,UnlockTimeUnix=stamp};
                }).ToList()};
            games.Add(SteamProfileMerge.CombineDoorpiTrophies(projection,official.GetValueOrDefault(app),false));
        }
        return games;
    }
}
