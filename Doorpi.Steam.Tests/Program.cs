using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using Doorpi;
using Doorpi.ProfileSync;
using Doorpi.Steam;
using Doorpi.Storage;

if(args is ["--check-local-progress",var appNumber,var sourcePath])
{
    using var http=new HttpClient();
    var catalog=await LocalSteamCatalog.FetchAsync(http,int.Parse(appNumber),"Teste");
    foreach(var row in LocalTrophySession.Read(sourcePath))
        Console.WriteLine($"{row.Key} {row.Value} => {catalog.Achievements.Find(a=>a.ApiName.Equals(row.Key,StringComparison.OrdinalIgnoreCase))?.ApiName}");
    return;
}
if(args is ["--check-installed-catalog",var installedExe])
{
    int app=LocalSteamCatalog.Identify(new GameModel{Path=installedExe});
    if(app<=0)throw new InvalidDataException("No AppID");
    using var http=new HttpClient();
    var game=await LocalSteamCatalog.FetchAsync(http,app,Path.GetFileNameWithoutExtension(installedExe));
    Console.WriteLine($"AppID {app}, {game.Achievements.Count} achievements, {game.Achievements.Count(a=>a.IconUrl!=null)} icons, {LocalTrophySession.Sources(app,installedExe).Count(File.Exists)} progress sources on disk");
    return;
}
if(args is ["--check-public-catalog", var publicApp])
{
    using var catalogClient=new HttpClient(new HttpClientHandler{AllowAutoRedirect=false});
    var catalog=await LocalSteamCatalog.FetchAsync(catalogClient,int.Parse(publicApp),"Teste");
    Console.WriteLine($"Public catalog: {catalog.Achievements.Count} definitions, {catalog.Achievements.Count(a=>a.IconUrl!=null)} icons");
    if(catalog.Achievements.Count==0 || catalog.Achievements.All(a=>a.IconUrl==null)) throw new InvalidDataException();
    return;
}
if (args is ["--inspect-cache", var cacheRoot])
{
    int games = 0, unlocked = 0, unsupported = 0, partial = 0;
    foreach (var file in Directory.EnumerateFiles(cacheRoot, "UserGameStats_*.bin"))
    {
        if (!int.TryParse(Path.GetFileNameWithoutExtension(file).Split('_').Last(), out var app)) continue;
        string schema = Path.Combine(cacheRoot, $"UserGameStatsSchema_{app}.bin");
        if (!File.Exists(schema)) continue;
        try
        {
            var earned = SteamCachedAchievements.ReadUnlocked(file,schema,app);
            var catalog = SteamCachedAchievements.ReadCatalog(schema,app);
            if (earned.Any(a => !catalog.Any(def => def.ApiName == a.ApiName))) throw new Exception("Unlock outside schema");
            if (earned.Count > 0 && earned.Count < catalog.Count) partial++;
            unlocked += earned.Count;
            games++;
        }
        catch (InvalidDataException) { unsupported++; }
    }
    Console.WriteLine($"Parsed {games} game caches, {unlocked} unlocked, {unsupported} unsupported, {partial} partial games incorrectly completed by an unlock-only list");
    if (unlocked == 0) throw new InvalidDataException("No cache unlocks verified");
    return;
}
int checks = 0;
var mainPc=new CloudProfileV1{PhantomBladeTrophies=new(){["4115450/ACH_001"]=71},TrophyCatalogs=new(){[4115450]=new(){AppId=4115450,Name="Phantom Blade Zero",Achievements=[new(){ApiName="ACH_001",Name="Primeira conquista"},new(){ApiName="ACH_002",Name="Segunda conquista"}]}}};
mainPc.TrophyCatalogs![123456]=new(){AppId=123456,Name="Outro jogo local",Achievements=[new(){ApiName="ACH_001",Name="Outro objetivo"}]};
mainPc.PhantomBladeTrophies!["123456/ACH_001"]=92;
var secondPc=ProfileSyncSerializer.DeserializeProfile(ProfileSyncSerializer.SerializeProfile(mainPc))!;
Check(secondPc.TrophyCatalogs![4115450].Achievements.Count==2 && secondPc.PhantomBladeTrophies!["4115450/ACH_001"]==71,"Second PC lost trophy catalog or unlock");
Check(ProfileSyncEngine.MergeCatalogs(secondPc.TrophyCatalogs,null)![4115450].Achievements.Count==2,"Old cloud snapshot erased catalog");
Check(secondPc.TrophyCatalogs!.Count==2 && secondPc.TrophyCatalogs[123456].Achievements.Single().Name=="Outro objetivo","Cloud catalog was restricted to one app");
var combinedUnlocks=ProfileSyncEngine.MergePilotTrophies(secondPc.PhantomBladeTrophies,new(){["123456/ACH_002"]=99})!;
Check(combinedUnlocks.Count==3 && combinedUnlocks["4115450/ACH_001"]==71 && combinedUnlocks["123456/ACH_001"]==92,"Identical achievement IDs collided across local games");
var oldSnapshot=new CloudProfileV1{PhantomBladeTrophies=mainPc.PhantomBladeTrophies};
Check(ProfileSyncSerializer.ComputeContentHash(mainPc)!=ProfileSyncSerializer.ComputeContentHash(oldSnapshot),"Catalog backfill invisible to Drive sync");
Check(ProfileSyncEngine.Compare(mainPc,oldSnapshot).Differences.Any(d=>d.Path=="trophyCatalogs"),"Catalog backfill absent from profile diff");
var starting=DateTimeOffset.UtcNow;
var aliceTrophies=new LocalTrophySession(starting);
Check(aliceTrophies.Observe("shared",new(){["earlier"]=0}).Count==0,"Prior Windows unlock credited to Alice");
Check(aliceTrophies.Observe("shared",new(){["earlier"]=0,["new"]=0}).ContainsKey("new"),"New untimed unlock not recorded");
var bobTrophies=new LocalTrophySession(starting.AddSeconds(1));
Check(bobTrophies.Observe("shared",new(){["earlier"]=0,["new"]=0,["oldTimed"]=starting.ToUnixTimeSeconds()-10}).Count==0,"Shared save copied unlocks to Bob");
Check(aliceTrophies.Observe("second source",new(){["recent"]=starting.ToUnixTimeSeconds()}).ContainsKey("recent"),"Early unlock during this session lost");
var localEdition = new SteamGameData { Achievements = [
    new() { ApiName = "local", Unlocked = true }, new() { ApiName = "both", Unlocked = true, UnlockTimeUnix = 12 }, new() { ApiName = "official" }] };
var purchasedEdition = new SteamGameData { AppId = 4115450, PlaytimeMinutes = 130, Achievements = [
    new() { ApiName = "local" }, new() { ApiName = "both", Unlocked = true, UnlockTimeUnix = 22 }, new() { ApiName = "official", Unlocked = true, UnlockTimeUnix = 30 }] };
var combinedEdition = SteamProfileMerge.CombineDoorpiTrophies(localEdition, purchasedEdition, true);
Check(combinedEdition.Achievements.Count(a => a.Unlocked) == 3 && combinedEdition.PlaytimeMinutes == 130, "Local-to-official transition lost progress");
Check(combinedEdition.Achievements.Single(a => a.ApiName == "both").UnlockTimeUnix == 12, "Purchase lost the earliest unlock time");
Check(!purchasedEdition.Achievements[0].Unlocked, "Doorpi unlocks overwrote official account state");
var pilotLocal = new CloudProfileV1 { PhantomBladeTrophies = new() { ["ACH_001"] = 22 } };
var pilotRemote = new CloudProfileV1 { PhantomBladeTrophies = new() { ["ACH_001"] = 18, ["ACH_002"] = 30 } };
var pilotMerged = ProfileSyncEngine.MergePilotTrophies(pilotLocal.PhantomBladeTrophies, pilotRemote.PhantomBladeTrophies)!;
Check(pilotMerged.Count == 2 && pilotMerged["ACH_001"] == 18, "Pilot merge lost an unlock or its first timestamp");
Check(ProfileSyncSerializer.ComputeContentHash(pilotLocal) != ProfileSyncSerializer.ComputeContentHash(pilotRemote), "Pilot unlocks missing from cloud hash");
Check(ProfileSyncSerializer.DeserializeProfile(ProfileSyncSerializer.SerializeProfile(pilotLocal))?.PhantomBladeTrophies?["ACH_001"] == 22, "Pilot unlock lost in cloud round-trip");
SteamAchievementData[] mixedUnlocks = [
    new() { Name="locked rare", GlobalUnlockPercent=0.1 },
    new() { Name="earned common", Unlocked=true, GlobalUnlockPercent=70 },
    new() { Name="unknown" },
    new() { Name="earned rare", Unlocked=true, GlobalUnlockPercent=1 },
    new() { Name="locked common", GlobalUnlockPercent=60 }
];
Check(SteamMedals.InDisplayOrder(mixedUnlocks).Select(item=>item.Name).SequenceEqual(
    new[] {"earned rare","earned common","locked rare","locked common","unknown"}), "Earned trophies must precede locked trophies in rarity order");
Check(SteamMedals.InDisplayOrder(mixedUnlocks.Where(item=>!item.Unlocked)).First().Name=="locked rare", "Locked-only collection must start with rarest");
void Check(bool value, string message) { if (!value) throw new Exception(message); checks++; }
async Task Reject<T>(Func<Task> operation, string message) where T : Exception
{ try { await operation(); } catch (T) { checks++; return; } throw new Exception(message); }
const string id = "76561198000000000", key = "0123456789abcdef0123456789abcdef";
Check(SteamWebApiClient.ParseAccount("https://steamcommunity.com/profiles/" + id) == id, "SteamID URL parsing failed");
Check(SteamWebApiClient.ParseAccount("https://steamcommunity.com/id/my-profile/") == "my-profile", "Vanity URL parsing failed");
await Reject<InvalidDataException>(() => Task.FromResult(SteamWebApiClient.ParseAccount("https://steamcommunity.com.evil.test/id/foo")), "Lookalike domain accepted");
await Reject<InvalidDataException>(() => Task.FromResult(SteamWebApiClient.ParseAccount("http://steamcommunity.com/id/foo")), "Insecure profile URL accepted");
Check(!SteamWebApiClient.IsValidKey("not a key"), "Malformed key accepted");
string captureMessage = SteamConnectionCapture.Prefix + JsonSerializer.Serialize(new {nonce="session",key,account=id});
Check(SteamConnectionCapture.Parse("https://steamcommunity.com/dev/apikey",captureMessage,"session")?.Account == id, "Official-page capture rejected");
Check(SteamConnectionCapture.Parse("https://steamcommunity.com.evil.test/dev/apikey",captureMessage,"session") == null, "Lookalike capture origin accepted");
Check(SteamConnectionCapture.Parse("https://steamcommunity.com/profiles/"+id,captureMessage,"session") == null, "Capture accepted outside the key page");
Check(SteamConnectionCapture.Parse("https://steamcommunity.com/dev/apikey",captureMessage,"other-session") == null, "Stale capture session accepted");
Check(SteamConnectionCapture.Parse("https://steamcommunity.com/dev/apikey",SteamConnectionCapture.Prefix+"{}","session") == null, "Malformed capture accepted");
var handler = new FixtureHandler(key);
using var client = new HttpClient(handler);
var imported = await new SteamWebApiClient(client).ImportAsync(id, key, null, null, CancellationToken.None);
Check(imported.Games.Count == 2 && imported.DisplayName == "Steam Player", "Steam profile import failed");
Check(imported.Games[0].PlaytimeMinutes == 7200, "Steam minutes were incorrectly converted");
Check(imported.Games[0].Achievements.Single().Unlocked, "Unlocked achievement was not imported");
Check(imported.Games[0].Achievements.Single().IconFile == new string('a',40)+".jpg", "Missing Steam artwork");
Check(handler.Calls == 5, "Never-played game caused achievement requests");
Check(imported.Games[0].Achievements.Single().GlobalUnlockPercent == 0.5, "Global percentages did not match API identity");
using (var percent = JsonDocument.Parse("\"0.5\"")) Check(SteamMedals.ParsePercent(percent.RootElement) == 0.5, "Steam string percentages were not classified");
using (var percent = JsonDocument.Parse("\"invalid\"")) Check(SteamMedals.ParsePercent(percent.RootElement) == null, "Invalid rarity became a iron trophy");
Check(SteamMedals.Classify(0) == "gold" && SteamMedals.Classify(7) == "gold" && SteamMedals.Classify(7.01) == "silver" && SteamMedals.Classify(20) == "silver" && SteamMedals.Classify(20.01) == "bronze" && SteamMedals.Classify(50) == "bronze" && SteamMedals.Classify(50.01) == "iron" && SteamMedals.Classify(100) == "iron" && SteamMedals.Classify(null) == null && SteamMedals.Classify(double.NaN) == null, "Medal thresholds incorrect");
handler.Calls = 0;
await new SteamWebApiClient(client).ImportAsync(id, key, imported, null, CancellationToken.None);
Check(handler.Calls == 2, "Unchanged fresh achievements were downloaded again");
handler.Calls = 0;
var targeted = await new SteamWebApiClient(client).ImportAsync(id, key, imported, null, CancellationToken.None, 582660);
Check(handler.Calls == 1 && targeted.Games.Count == 2 && targeted.Games.First(g => g.AppId == 582660).Achievements.Single().IconFile != null, "Targeted refresh lost cached data or fetched the entire library");
handler.Mode = "recent";
handler.Calls = 0;
var recent = await new SteamWebApiClient(client).ImportAsync(id, key, imported, null, CancellationToken.None, recentOnly: true);
Check(handler.Calls == 2 && recent.Games.Count == 2, "Recent refresh lost dormant games or reloaded the catalog");
handler.Mode = "unlisted";
var unlisted = await new SteamWebApiClient(client).ImportAsync(id, key, imported, null, CancellationToken.None, 123);
Check(unlisted.Games.Any(game => game.AppId == 123 && game.Achievements.Single().Unlocked), "New game with player stats was skipped");
handler.Mode = "";
handler.Mode = "shared-hours";
var shared = await new SteamWebApiClient(client).ImportAsync(id, key, imported, null, CancellationToken.None,
    localGames: new Dictionary<int,string> { [1593500] = "God of War" });
Check(shared.Games.Single(game => game.AppId == 1593500).PlaytimeMinutes == 86, "Borrowed game lifetime playtime lost");
handler.Mode = "";
Check(shared.Games.Single(game => game.AppId == 1593500).Achievements.Single().Unlocked, "Installed shared title absent from owned list was skipped");
Check(shared.Games.Single(game => game.AppId == 1593500).Achievements.Single().IconUrl?.Contains("steamstatic.com/") == true, "Original schema icon URL was lost");
var history = new List<GameHistoryEntry> { new() { Name = "Black Desert", TotalPlaytimeMinutes = 1200 } };
var library = new List<GameModel> { new() { Name = "Black Desert", LaunchUrl = "steam://rungameid/582660", Path = "D:/local/game.exe", TotalPlaytimeMinutes = 1200 } };
SteamHistoryImport.Apply(imported, history, library);
Check(history.Single().TotalPlaytimeMinutes == 7200 && library.Single().TotalPlaytimeMinutes == 7200, "20h Doorpi / 120h Steam did not keep 120h");
Check(history[0].ShowcaseVerticalImageUrl.EndsWith("/582660/library_600x900.jpg") && history[0].HistoryHorizontalImageUrl.EndsWith("/582660/header.jpg"), "Steam history did not receive portable artwork URLs");
var remoteOnly = new List<GameHistoryEntry>();
SteamHistoryImport.Apply(imported, remoteOnly, new());
Check(remoteOnly.Single().ProfileBannerImageUrl.EndsWith("/582660/library_hero.jpg"), "Uninstalled Steam game has no banner");
var customArt = new GameHistoryEntry { SteamAppId = 582660, ShowcaseVerticalImageUrl = "https://example.invalid/custom.jpg", HistoryHorizontalLocalImage = "https://data.local/images/custom.jpg", ProfileBannerImageUrl = "https://example.invalid/banner.jpg" };
Check(!SteamHistoryArtwork.FillMissing(customArt) && customArt.ShowcaseVerticalImageUrl.Contains("custom"), "Steam backfill overwrote selected artwork");
Check(SteamHistoryArtwork.Fallback("https://cdn.cloudflare.steamstatic.com/steam/apps/582660/library_600x900.jpg")!.EndsWith("/header.jpg") && SteamHistoryArtwork.Fallback("https://example.invalid/library_hero.jpg") == null, "Steam image fallback accepted an unrelated host");
Check(library.Single().Path == "D:/local/game.exe" && library.Count == 1, "Steam import changed machine-specific installations");
var ambiguous = new List<GameHistoryEntry> { new() { Name = "Black Desert", TotalPlaytimeMinutes = 20 }, new() { Name = "Black Desert", TotalPlaytimeMinutes = 30 } };
SteamHistoryImport.Apply(imported, ambiguous, new());
Check(ambiguous.Count == 2 && ambiguous.Sum(item => item.TotalPlaytimeMinutes) == 50, "Ambiguous history names were merged or duplicated automatically");
SteamHistoryImport.Apply(imported, history, library);
Check(history.Single().TotalPlaytimeMinutes == 7200 && history.Count == 1, "Repeated import accumulated playtime or duplicated history");
history[0].TotalPlaytimeMinutes = 9000;
SteamHistoryImport.Apply(imported, history, library);
Check(history[0].TotalPlaytimeMinutes == 9000 && library[0].TotalPlaytimeMinutes == 9000, "Lower Steam total replaced higher Doorpi total");
library[0].TotalPlaytimeMinutes = 10000;
SteamHistoryImport.Apply(imported, history, library);
Check(history[0].TotalPlaytimeMinutes == 10000, "Higher library total was not reconciled into history before profile totals");
var old = SteamProfileMerge.Merge(null, imported)!;
var lower = SteamProfileMerge.Merge(null, imported)!;
lower.Games[0].PlaytimeMinutes = 5; lower.Games[0].Achievements.Clear();
var merged = SteamProfileMerge.Merge(old, lower)!;
Check(merged.Games.Single(game => game.AppId == 582660).PlaytimeMinutes == 7200 && merged.Games.Single(game => game.AppId == 582660).Achievements.Single().Unlocked, "Partial/restricted Steam data destroyed saved achievements");
handler.Mode = "private";
await Reject<InvalidOperationException>(() => new SteamWebApiClient(client).ImportAsync(id, key, imported, null, CancellationToken.None), "Private library became an empty collection");
handler.Mode = "incomplete";
await Reject<InvalidDataException>(() => new SteamWebApiClient(client).ImportAsync(id, key, imported, null, CancellationToken.None), "Incomplete Steam response was accepted");
handler.Mode = "rate-limit";
await Reject<InvalidOperationException>(() => new SteamWebApiClient(client).ImportAsync(id, key, imported, null, CancellationToken.None), "Rate limit was ignored");
handler.Mode = "malformed";
await Reject<InvalidDataException>(() => new SteamWebApiClient(client).ImportAsync(id, key, imported, null, CancellationToken.None), "Malformed response did not produce a recoverable import error");
handler.Mode = "ok";
using (var cancel = new CancellationTokenSource())
{
    cancel.Cancel();
    await Reject<OperationCanceledException>(() => new SteamWebApiClient(client).ImportAsync(id, key, imported, null, cancel.Token), "Cancellation was ignored");
}

string root = Path.Combine(AppContext.BaseDirectory, "test-data", Guid.NewGuid().ToString("N"), "Doorpi");
StateStorage.Initialize(root);
string directory = Path.Combine(root, "Data", "users", "alice");
StateStorage.WriteBatch(SteamProfileStore.BuildWrites(directory, imported));
string aliceOrder=Path.Combine(directory,"trophy-game-order.json");
string bobOrder=Path.Combine(root,"Data","users","bob","trophy-game-order.json");
StateStorage.WriteAllText(aliceOrder,JsonSerializer.Serialize("hours"));
StateStorage.WriteAllText(bobOrder,JsonSerializer.Serialize("recent"));
Check(JsonSerializer.Deserialize<string>(StateStorage.ReadAllText(aliceOrder))=="hours" && JsonSerializer.Deserialize<string>(StateStorage.ReadAllText(bobOrder))=="recent","Trophy sorting must persist independently per profile");
string aliceLedger=Path.Combine(directory,"doorpi-local-trophies.json");
string bobLedger=Path.Combine(root,"Data","users","bob","doorpi-local-trophies.json");
StateStorage.WriteAllText(aliceLedger,JsonSerializer.Serialize(new Dictionary<string,long>{{"620/one",17}}));
Check(!StateStorage.Exists(bobLedger),"Independent account inherited Alice's unlock");
StateStorage.WriteAllText(bobLedger,JsonSerializer.Serialize(new Dictionary<string,long>{{"620/two",23}}));
Check(!StateStorage.ReadAllText(aliceLedger).Contains("two") && !StateStorage.ReadAllText(bobLedger).Contains("one"),"SQLite local trophies escaped their profile");
var damaged=SteamProfileMerge.Merge(null,imported)!;
damaged.Games.Add(new SteamGameData{AppId=321,Name="Steam 321",Achievements=[new(){AppId=321,ApiName="ONE",Name="One",Unlocked=true}]});
Check(SteamProfileMerge.Merge(imported,damaged)!.Games.Count==imported.Games.Count,"Old cloud snapshot resurrected placeholders");
var legacyWrites=new Dictionary<string,string?>(SteamProfileStore.BuildWrites(directory,damaged));
var placeholder=damaged.Games.Last();
legacyWrites[Path.Combine(directory,"steam-games.json")]=JsonSerializer.Serialize(damaged.Games.Select(g=>new SteamGameData{AppId=g.AppId,Id=g.AppId.ToString(),Name=g.Name,PlaytimeMinutes=g.PlaytimeMinutes,AchievementsCheckedUtc=g.AchievementsCheckedUtc}));
legacyWrites[Path.Combine(directory,"steam-achievements.json")]=JsonSerializer.Serialize(damaged.Games.SelectMany(g=>g.Achievements).Select(a=>new SteamAchievementData{Id=a.AppId+"/"+a.ApiName,AppId=a.AppId,ApiName=a.ApiName,Name=a.Name,IconFile=a.IconFile,GlobalUnlockPercent=a.GlobalUnlockPercent,Unlocked=a.Unlocked}));
StateStorage.WriteBatch(legacyWrites);
Check(SteamProfileStore.ArchiveUnverifiedCacheRows(directory),"Legacy placeholder was not repaired");
Check(!SteamProfileStore.ArchiveUnverifiedCacheRows(directory) && SteamProfileStore.Read(directory)!.Games.Count==imported.Games.Count,"Repair must be idempotent and preserve verified games");
Check(StateStorage.ReadAllText(Path.Combine(directory,"steam-cache-recovery.json")).Contains("ONE"),"Lost the original unlock during repair");
var installDir=Path.Combine(root,"game-fixture");
Directory.CreateDirectory(installDir);
string executable=Path.Combine(installDir,"Game.exe");
File.WriteAllText(executable,"fixture");
var sdkFolder=Path.Combine(installDir,"Engine","Binaries","ThirdParty","Steamworks","Steamv157","Win64");
Directory.CreateDirectory(sdkFolder);
var config=Path.Combine(sdkFolder,"tenoke.ini");
File.WriteAllText(config,"[TENOKE]\nid = 4197610 # title\n[ACHIEVEMENTS.ONE]\nid = 42");
Check(LocalSteamCatalog.Identify(new GameModel{Path=executable})==4197610,"Nested runtime AppID missing");
var runtime=Path.Combine(sdkFolder,"SteamData","user_stats.ini");
Directory.CreateDirectory(Path.GetDirectoryName(runtime)!);
File.WriteAllText(runtime,"[ACHIEVEMENTS]\n\"ONE\" = { unlocked = true, time = 1700000000 }\n\"TWO\" = { unlocked = false, progress = 8 }");
Check(LocalTrophySession.Sources(4197610,executable).Contains(runtime) && LocalTrophySession.Read(runtime).Single() is {Key:"ONE",Value:1700000000},"TENOKE unlock not read from runtime state");
File.Delete(config);
var progressFile=Path.Combine(installDir,"Achievements.ini");
File.WriteAllText(progressFile,"[ach_survivor_day]\nachieved=true\ntimestamp=1796060764\n[OLD]\nTimeUnlocked=1700000\nAchieved=True\n[LOCKED]\nachieved=false\ntimestamp=1796060764\n[CODEX]\nUnlockTime=1700000001\nAchieved=1");
var rows=LocalTrophySession.Read(progressFile);
Check(rows.Count==3 && rows["ach_survivor_day"]==1796060764 && rows["OLD"]==1700000000 && rows["CODEX"]==1700000001,"INI achievement formats or timestamps changed");
var progressJson=Path.ChangeExtension(progressFile,"json");
File.WriteAllText(progressJson,"""[{"name":"WON","earned":true,"earned_time":123},{"name":"LOCKED","earned":false}]""");
Check(LocalTrophySession.Read(progressJson).Single() is {Key:"WON",Value:123},"Array achievement state misread");
var fixConfig = Path.Combine(installDir,"OnlineFix.ini");
File.WriteAllText(fixConfig,"[Main]\nFakeAppId=480\nRealAppId=123456\n");
Check(LocalSteamCatalog.Identify(new GameModel{Path=executable})==123456,"Expected the declared game identity");
File.WriteAllText(fixConfig,"[Main]\nFakeAppId=480\n");
Check(LocalSteamCatalog.Identify(new GameModel{Path=executable})==0,"A transport identity was credited as a game");
File.Delete(fixConfig);
var earlySession = new LocalTrophySession(DateTimeOffset.UtcNow);
earlySession.SetBaseline("progress",new(){["EXISTING"]=0});
Check(earlySession.Observe("progress",new(){["EXISTING"]=0,["EARLY"]=0}).Keys.SequenceEqual(new[]{"EARLY"}),"Lost the unlock between process launch and window detection");
var custom=Path.Combine(installDir,"unknown","layout","level3","level4","level5","plugins");
Directory.CreateDirectory(custom);
File.WriteAllText(Path.Combine(custom,"steam_api64.dll"),"fixture");
Check(LocalSteamCatalog.Identify(new GameModel{Path=executable})==0,"DLL alone attributed an AppID");
File.WriteAllText(Path.Combine(custom,"steam_appid.txt"),"620");
Check(LocalSteamCatalog.Identify(new GameModel{Path=executable})==620,"Deep DLL discovery missed valid AppID");
var other=Directory.CreateDirectory(Path.Combine(custom,"other")).FullName;
File.WriteAllText(Path.Combine(other,"steam_api.dll"),"fixture");
File.WriteAllText(Path.Combine(other,"steam_appid.txt"),"123");
Check(LocalSteamCatalog.Identify(new GameModel{Path=executable})==0,"Ambiguous deep AppIDs credited a game");
File.WriteAllText(Path.Combine(installDir,"steam_appid.txt"),"620");
Check(LocalSteamCatalog.Identify(new GameModel{Path=executable})==620,"Local Steam ID not detected");
foreach(string source in new[]{"Epic","GOG Galaxy","Xbox","Steam"})
    Check(LocalSteamCatalog.Identify(new GameModel{Source=source,Path=executable})==0,"Inspected official store files");
Check(LocalSteamCatalog.Identify(new GameModel{LaunchUrl="steam://rungameid/620",Path="missing.exe"})==620,"Steam link required folder access");
SteamProfileStore.SaveKey(directory, key);
Check(SteamProfileStore.ReadKey(directory) == key, "Protected Steam credential could not be recovered");
SteamProfileStore.SaveConnection(directory,key,id);
Check(SteamProfileStore.ReadKey(directory) == key && SteamProfileStore.ReadConnectedAccount(directory) == id, "Automatic connection did not persist key and account together");
Check(!StateStorage.ReadAllText(Path.Combine(directory, "steam-credentials.json")).Contains(key), "Steam key stored as plaintext");
Check(SteamProfileStore.Read(directory)!.Games[0].Achievements.Count == 1, "Normalized Steam rows did not round-trip");
Check(SteamProfileStore.Read(directory)!.Games[0].Achievements[0].GlobalUnlockPercent == 0.5, "SQLite persistence lost the global percentage");
var noPercent = SteamProfileMerge.Merge(null, imported)!;
noPercent.Games[0].Achievements[0].GlobalUnlockPercent = null;
Check(SteamProfileMerge.Merge(imported, noPercent)!.Games.Single(game => game.AppId == 582660).Achievements[0].GlobalUnlockPercent == 0.5, "Unavailable percentages erased known data");
Check(!Directory.Exists(directory), "Steam state wrote physical JSON files");
SteamProfileStore.DeleteKey(directory);
Check(SteamProfileStore.ReadConnectedAccount(directory) == "", "Removing credentials left the local connection active");
Check(!SteamProfileStore.HasKey(directory) && SteamProfileStore.Read(directory)!.Games.Count == 2, "Disconnect deleted imported profile data");
var snapshot = ProfileSyncSnapshotFactory.Create(new UserProfile { Id = "alice", Name = "Alice" }, history, "device", DateTimeOffset.UtcNow);
snapshot.Steam = imported;
string json = ProfileSyncSerializer.SerializeProfile(snapshot);
Check(!json.Contains(key) && !json.Contains("D:/local") && !json.Contains("steam-credentials"), "Cloud profile leaked local key or installation path");
Check(ProfileSyncSerializer.DeserializeProfile(json)!.Steam!.Games[0].Achievements.Single().Unlocked, "Cloud format lost achievements");
Check(ProfileSyncSerializer.DeserializeProfile(json)!.Games[0].ShowcaseVerticalImageUrl.Contains("steamstatic.com"), "Cloud profile lost Steam history artwork");
var baseline = ProfileSyncSerializer.DeserializeProfile(json)!;
var left = ProfileSyncSerializer.DeserializeProfile(json)!;
var right = ProfileSyncSerializer.DeserializeProfile(json)!;
baseline.Games[0].TotalPlaytimeSeconds = 20 * 3600;
left.Games[0].TotalPlaytimeSeconds = right.Games[0].TotalPlaytimeSeconds = 120 * 3600;
var cloudMerge = ProfileSyncEngine.MergeThreeWay(baseline, left, right);
Check(cloudMerge.MergedProfile.Games[0].TotalPlaytimeSeconds == 120 * 3600, "Two PCs importing the same Steam total double-counted hours");
Check(!cloudMerge.HasConflicts, "Identical Steam imports caused a cloud conflict");
Check(ProfileSyncEngine.Evaluate(left, baseline, ProfileSyncSerializer.ComputeContentHash(baseline)).Action == ProfileSyncAction.UploadLocal, "Preserved higher hours cannot be uploaded after applying an older remote baseline");
var changed = ProfileSyncSerializer.DeserializeProfile(json)!;
changed.Steam!.Games[0].Achievements[0].Unlocked = false;
Check(ProfileSyncSerializer.ComputeContentHash(changed) != ProfileSyncSerializer.ComputeContentHash(snapshot), "Achievement changes were invisible to cloud hashing");
Check(ProfileSyncEngine.Compare(snapshot, changed).Differences.Any(item => item.Kind == ProfileDifferenceKind.SteamProfile), "Cloud comparison ignored achievement changes");
var otherAccount = ProfileSyncSerializer.DeserializeProfile(json)!;
otherAccount.Steam!.SteamId = "76561198000000001";
Check(ProfileSyncEngine.MergeThreeWay(baseline, snapshot, otherAccount).HasConflicts, "Different Steam accounts were silently combined");
static CloudProfileV1 SyncFixture(long hours, int assignments, string profileName)
{
    var stamp = new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    var profile = new CloudProfileV1
    {
        SchemaVersion = 8,
        ProfileId = "sync-profile",
        ProfileName = profileName,
        CreatedAtUtc = stamp
    };
    profile.Games.Add(new CloudGameHistoryEntryV1 { GameKey = "supermarketsimulator", Name = "Supermarket Simulator", TotalPlaytimeSeconds = hours * 3600, LastPlayedUtc = stamp });
    profile.Games.Add(new CloudGameHistoryEntryV1 { GameKey = "littlebigplanet", Name = "LittleBigPlanet", TotalPlaytimeSeconds = hours * 60, LastPlayedUtc = stamp });
    for (int i = 0; i < assignments; i++)
        profile.ControlAssignments.Add(new CloudControlAssignmentV1 { ProfileId = "builtin-" + i, TargetFingerprint = "app-" + i, UpdatedAtUtc = stamp });
    profile.TotalPlaytimeSeconds = profile.Games.Sum(game => game.TotalPlaytimeSeconds);
    return profile;
}
var additiveBase = SyncFixture(80, 5, "Alice");
var additiveLocal = SyncFixture(97, 4, "Alice");
var additiveRemote = SyncFixture(87, 5, "Alice");
var additiveMerge = ProfileSyncEngine.MergeThreeWay(additiveBase, additiveLocal, additiveRemote);
Check(!additiveMerge.HasConflicts, "Additive playtime and control changes requested a decision");
Check(additiveMerge.MergedProfile.Games.Single(game => game.GameKey == "supermarketsimulator").TotalPlaytimeSeconds == 104 * 3600, "Playtime increments from both devices were not combined");
Check(additiveMerge.MergedProfile.ControlAssignments.Count == 5, "Control assignments from both devices were not combined");
Check(!ProfileSyncEngine.MergeLegacy(additiveLocal, additiveRemote).HasConflicts, "First sync with newer cloud data requested a decision");
var divergentName = SyncFixture(97, 4, "Alice no PC");
var divergentCloud = SyncFixture(87, 5, "Alice na nuvem");
Check(ProfileSyncEngine.MergeThreeWay(additiveBase, divergentName, divergentCloud).HasConflicts, "Divergent profile names were silently combined");
var removedGame = ProfileSyncSerializer.DeserializeProfile(ProfileSyncSerializer.SerializeProfile(additiveBase))!;
removedGame.Games.RemoveAll(game => game.GameKey == "littlebigplanet");
var editedGame = ProfileSyncSerializer.DeserializeProfile(ProfileSyncSerializer.SerializeProfile(additiveBase))!;
editedGame.Games.Single(game => game.GameKey == "littlebigplanet").TotalPlaytimeSeconds += 600;
Check(ProfileSyncEngine.MergeThreeWay(additiveBase, removedGame, editedGame).HasConflicts, "A game removed on one device was restored without confirmation");
var durationDiff = ProfileSyncEngine.Compare(
    new CloudProfileV1 { SchemaVersion = 8, TotalPlaytimeSeconds = 97 * 3600 + 6 * 60 },
    new CloudProfileV1 { SchemaVersion = 8, TotalPlaytimeSeconds = 87 * 3600 + 14 * 60 });
Check(durationDiff.Differences.Single(item => item.Path == "totalPlaytimeSeconds").LocalSummary == "97 h 6 min", "Playtime summary remained ambiguous");
var dateStamp = new DateTimeOffset(2026, 1, 2, 14, 30, 0, TimeSpan.Zero);
var dateDiff = ProfileSyncEngine.Compare(
    new CloudProfileV1 { SchemaVersion = 8, Games = [new CloudGameHistoryEntryV1 { GameKey = "g", Name = "G", TotalPlaytimeSeconds = 600, LastPlayedUtc = dateStamp }] },
    new CloudProfileV1 { SchemaVersion = 8, Games = [new CloudGameHistoryEntryV1 { GameKey = "g", Name = "G", TotalPlaytimeSeconds = 540 }] });
Check(dateDiff.Differences.Single(item => item.Path == "games.g.lastPlayedUtc").LocalSummary ==
      dateStamp.ToLocalTime().ToString("dd/MM/yyyy HH:mm", System.Globalization.CultureInfo.InvariantCulture),
    "Play date remained in an unreadable format");
var oldFormat = new CloudProfileV1 { SchemaVersion = 5 };
Check(!ProfileSyncSerializer.SerializeProfile(oldFormat).Contains("\"steam\":"), "Old cloud format was polluted with a new empty Steam field");
await Reject<InvalidDataException>(() => Task.Run(() => SteamProfileStore.Validate(new SteamProfileData { SteamId = id, Games = new() { new() { AppId = 1, PlaytimeMinutes = -1 } } })), "Negative remote playtime was accepted");
Check(StateStorage.CheckIntegrity() == "ok", "Steam writes violated SQLite integrity");
Console.WriteLine($"PASS: {checks} Steam integration checks; HTTP fixtures, no live account used.");

sealed class FixtureHandler(string expectedKey) : HttpMessageHandler
{
    public int Calls;
    public string Mode = "ok";
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Calls++;
        if (request.RequestUri!.Host != "api.steampowered.com" || request.RequestUri.Scheme != "https" || request.RequestUri.Query.Contains(expectedKey) || request.Headers.GetValues("x-webapi-key").Single() != expectedKey)
            throw new Exception("Steam credential escaped its authorized HTTPS header");
        string body;
        if (Mode == "rate-limit") return Task.FromResult(new HttpResponseMessage(HttpStatusCode.TooManyRequests));
        if (Mode == "malformed") return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}") });
        if (request.RequestUri.AbsolutePath.Contains("GetPlayerSummaries")) body = "{\"response\":{\"players\":[{\"personaname\":\"Steam Player\",\"avatarfull\":\"https://avatars.steamstatic.com/avatar.jpg\"}]}}";
        else if (Mode == "shared-hours" && request.RequestUri.AbsolutePath.Contains("GetRecentlyPlayedGames")) body = """{"response":{"games":[{"appid":1593500,"playtime_forever":86,"playtime_2weeks":7}]}}""";
        else if (request.RequestUri.AbsolutePath.Contains("GetRecentlyPlayedGames")) body = """{"response":{"total_count":1,"games":[{"appid":582660,"name":"Black Desert","playtime_forever":7200}]}}""";
        else if (Mode == "unlisted" && request.RequestUri.AbsolutePath.Contains("GetOwnedGames")) body = """{"response":{"game_count":0}}""";
        else if (Mode == "unlisted" && request.RequestUri.AbsolutePath.Contains("GetPlayerAchievements")) body = """{"playerstats":{"gameName":"New game","success":true,"achievements":[{"apiname":"ACH_ONE","achieved":1}]}}""";
        else if (request.RequestUri.AbsolutePath.Contains("GetOwnedGames")) body = Mode == "private" ? "{\"response\":{}}" : Mode == "incomplete" ? "{\"response\":{\"game_count\":2}}" : "{\"response\":{\"game_count\":2,\"games\":[{\"appid\":582660,\"name\":\"Black Desert\",\"playtime_forever\":7200},{\"appid\":10,\"name\":\"Never Played\",\"playtime_forever\":0}]}}";
        else if(request.RequestUri.AbsolutePath.Contains("GetSchemaForGame")) body = "{\"game\":{\"availableGameStats\":{\"achievements\":[{\"name\":\"ACH_ONE\",\"icon\":\"https://cdn.steamstatic.com/steamcommunity/public/images/apps/582660/aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa.jpg\"}]}}}";
        else if(request.RequestUri.AbsolutePath.Contains("GetGlobalAchievementPercentagesForApp")) body = "{\"achievementpercentages\":{\"achievements\":[{\"name\":\"ACH_ONE\",\"percent\":0.5}]}}";
        else body = "{\"playerstats\":{\"success\":true,\"achievements\":[{\"apiname\":\"ACH_ONE\",\"name\":\"First achievement\",\"achieved\":1,\"unlocktime\":1700000000}]}}";
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) });
    }
}
