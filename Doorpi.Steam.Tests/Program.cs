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
var doorpiOnly = new Dictionary<int, SteamGameData> {
    [91] = new() { AppId = 91, Name = "Local", Achievements = [new() { AppId = 91, ApiName = "A" }, new() { AppId = 91, ApiName = "B" }] }
};
var localProof = new Dictionary<string, long> { ["91/A"] = 100, ["91/B"] = 101, ["99/C"] = 102 };
var withoutAccount = SteamProfileMerge.ProjectTrophies(doorpiOnly, localProof, null).Single();
Check(withoutAccount.Achievements.Count == 2 && withoutAccount.Achievements.All(a => a.Unlocked),
    "Doorpi-only platinum must work without a Steam profile or a purchase");
var shorter = new SteamProfileData { Games = [new() { AppId = 91, Achievements = [new() { AppId = 91, ApiName = "A" }] }] };
Check(SteamProfileMerge.ProjectTrophies(doorpiOnly, localProof, shorter).Single().Achievements.Count(a => a.Unlocked) == 2,
    "A shorter Steam list suppressed Doorpi trophies");
shorter.Games.Single().Achievements.Add(new() { AppId = 91, ApiName = "C" });
var extended = SteamProfileMerge.ProjectTrophies(doorpiOnly, localProof, shorter).Single();
Check(extended.Achievements.Count == 3 && extended.Achievements.Count(a => a.Unlocked) == 2,
    "A shorter catalog or a different game's unlock produced a false platinum");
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
const string id = "76561198000000000", key = "test-session-fixture-0000000000000000000000";
Check(SteamWebApiClient.ParseAccount("https://steamcommunity.com/profiles/" + id) == id, "SteamID URL parsing failed");
Check(SteamWebApiClient.ParseAccount("https://steamcommunity.com/id/my-profile/") == "my-profile", "Vanity URL parsing failed");
await Reject<InvalidDataException>(() => Task.FromResult(SteamWebApiClient.ParseAccount("https://steamcommunity.com.evil.test/id/foo")), "Lookalike domain accepted");
await Reject<InvalidDataException>(() => Task.FromResult(SteamWebApiClient.ParseAccount("http://steamcommunity.com/id/foo")), "Insecure profile URL accepted");
Check(!SteamLinkClient.ValidToken("not a token") && SteamLinkClient.ValidToken(key), "Session format invalid");
Check(!SteamLinkClient.ValidSteamId("76561190000000000") && SteamLinkClient.ValidSteamId(id), "SteamID bounds failed");
await SteamLinkTests.Run();
var personalKey = new string('b',32);
var direct = new FixtureHandler(personalKey) { Personal=true };
using var personalClient = new HttpClient(direct);
var access = new SteamPersonalAccess(personalKey);
await access.VerifyAsync(personalClient,id,default);
var privateImport = await new SteamWebApiClient(personalClient) { Personal=access }.ImportAsync(id,"",null,null,default);
Check(privateImport.Games.Count == 2 && !privateImport.RetryRequired && !JsonSerializer.Serialize(privateImport).Contains(personalKey),
    "Private import without shared token did not preserve account data");
direct.Mode = "denied";
await Reject<SteamLinkException>(()=>access.VerifyAsync(personalClient,id,default),"Invalid private key accepted");
var handler = new FixtureHandler(key);
using var client = new HttpClient(handler);
var imported = await new SteamWebApiClient(client).ImportAsync(id, key, null, null, CancellationToken.None);
Check(imported.Games.Count == 2 && imported.DisplayName == "Steam Player", "Steam profile import failed");
Check(imported.Games[0].PlaytimeMinutes == 7200, "Steam minutes were incorrectly converted");
Check(imported.Games[0].Achievements.Single().Unlocked, "Unlocked achievement was not imported");
Check(imported.Games[0].Achievements.Single().IconFile == new string('a',40)+".jpg", "Missing Steam artwork");
Check(handler.Calls == 7, "Missing recent games or achievement check for an unplayed game");
Check(imported.Games[0].Achievements.Single().GlobalUnlockPercent == 0.5, "Global percentages did not match API identity");
using (var percent = JsonDocument.Parse("\"0.5\"")) Check(SteamMedals.ParsePercent(percent.RootElement) == 0.5, "Steam string percentages were not classified");
using (var percent = JsonDocument.Parse("\"invalid\"")) Check(SteamMedals.ParsePercent(percent.RootElement) == null, "Invalid rarity became a iron trophy");
Check(SteamMedals.Classify(0) == "gold" && SteamMedals.Classify(7) == "gold" && SteamMedals.Classify(7.01) == "silver" && SteamMedals.Classify(20) == "silver" && SteamMedals.Classify(20.01) == "bronze" && SteamMedals.Classify(50) == "bronze" && SteamMedals.Classify(50.01) == "iron" && SteamMedals.Classify(100) == "iron" && SteamMedals.Classify(null) == null && SteamMedals.Classify(double.NaN) == null, "Medal thresholds incorrect");
// Frozen public examples at retroachievements.org/achievement/{id}. RetroPoints can change independently.
var retroSamples = new[] {
    (636835, 1, 12, 1301, "silver"),
    (408328, 4, 48, 335, "silver"), (624700, 11, 132, 164, "silver"),
    (273581, 7, 100, 155, "gold"), (6, 12753, 62697, 19, "bronze"), (467933, 81, 100, 14, "iron")
};
foreach (var (retroId, awarded, players, rp, medal) in retroSamples)
{
    var item = new RetroAchievement(retroId, "RA", "", true, false, 0, RetroAchievement.Rarity(awarded,players),
        RetroPoints: rp, NumAwarded: awarded, NumDistinctPlayers: players);
    Check(SteamMedals.Classify(item.GlobalUnlockPercent) == medal, $"Unexpected RA medal for {retroId}");
}
Check(RetroAchievement.Rarity(1, 0) == null && RetroAchievement.Rarity(2, 1) == null &&
    RetroAchievement.Rarity(null, 50) == null && RetroAchievement.Rarity(1, null) == null &&
    SteamMedals.Classify(RetroAchievement.Rarity(7001, 100000)) == "silver", "Missing or rounded RA rates");
handler.Calls = 0;
await new SteamWebApiClient(client).ImportAsync(id, key, imported, null, CancellationToken.None);
Check(handler.Calls == 3, "Unchanged fresh achievements were downloaded again");
handler.Calls = 0;
var targeted = await new SteamWebApiClient(client).ImportAsync(id, key, imported, null, CancellationToken.None, 582660);
Check(handler.Calls == 3 && targeted.Games.Count == 2 && targeted.Games.First(g => g.AppId == 582660).Achievements.Single().IconFile != null, "Targeted refresh lost cached data or fetched the entire library");
handler.Mode = "recent";
handler.Calls = 0;
var recent = await new SteamWebApiClient(client).ImportAsync(id, key, imported, null, CancellationToken.None, recentOnly: true);
Check(handler.Calls == 2 && recent.Games.Count == 2, "Recent refresh lost dormant games or reloaded the catalog");
handler.Calls = 0;
await new SteamWebApiClient(client) { Automatic = true }.ImportAsync(id,key,imported,null,default,recentOnly:true);
Check(handler.Calls == 1,"Automatic shared refresh rechecked unchanged games");
var lastWeek = SteamProfileMerge.Merge(null, imported)!;
foreach(var g in lastWeek.Games) g.AchievementsCheckedUtc = DateTimeOffset.UtcNow.AddDays(-8);
handler.Calls = 0;
await new SteamWebApiClient(client) { Automatic = true }.ImportAsync(id,key,lastWeek,null,default);
Check(handler.Calls == 3,"Weekly scan requested unchanged achievement catalogs before the 28 day review");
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
var history = new List<GameHistoryEntry> { new() { SteamAppId = 582660, Name = "Black Desert", TotalPlaytimeMinutes = 1200 } };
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
Check(ambiguous.Count == 3 && ambiguous.Where(h => h.SteamAppId == 0).Sum(item => item.TotalPlaytimeMinutes) == 50 &&
    ambiguous.Single(h => h.SteamAppId == 582660).TotalPlaytimeMinutes == 7200, "Unrelated names acquired Steam hours");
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
handler.Mode = "family";
var family = await new SteamWebApiClient(client).ImportAsync(id, key, imported, null, CancellationToken.None);
Check(family.Games.Count == 4 && family.Games.Any(game => game.AppId == 1593500), "Family licenses beyond game_count were rejected");
handler.Mode = "family-duplicates";
var familyDuplicates = await new SteamWebApiClient(client).ImportAsync(id, key, null, null, CancellationToken.None);
Check(familyDuplicates.Games.Count == 3 && familyDuplicates.Games.Single(game => game.AppId == 582660).PlaytimeMinutes == 7200,
    "Repeated family AppIDs were not merged");
var statsOnly = new FixtureHandler(key) { Mode = "stats-only" };
using var statsOnlyClient = new HttpClient(statsOnly);
var statsOnlyProfile = await new SteamWebApiClient(statsOnlyClient).ImportAsync(id, key, null, null, CancellationToken.None);
Check(statsOnlyProfile.Games.Count == 1 && statsOnlyProfile.Games.Single().Achievements.Count == 0 && !statsOnlyProfile.RetryRequired,
    "A game without achievements blocked the Steam import");
var savedError = new SteamProfileData { SteamId = id, Games = [
    new SteamGameData { AppId = 31, Name = "Server Error Game", PlaytimeMinutes = 10, AchievementsCheckedUtc = DateTimeOffset.UtcNow.AddDays(-2),
        Achievements = [new SteamAchievementData { Id = "31/ACH", AppId = 31, ApiName = "ACH", Name = "Saved", Unlocked = true }] }] };
var serverError = new FixtureHandler(key) { Mode = "achievements-500" };
using var serverErrorClient = new HttpClient(serverError);
var serverErrorProfile = await new SteamWebApiClient(serverErrorClient).ImportAsync(id, key, savedError, null, CancellationToken.None);
Check(!serverErrorProfile.RetryRequired && serverErrorProfile.Games.Single(game => game.AppId == 31).Achievements.Single().Unlocked,
    "A per-game 500 blocked the sync or erased saved achievements");
var savedEmpty = new SteamProfileData { SteamId = id, Games = [
    new SteamGameData { AppId = 32, Name = "Empty Game", PlaytimeMinutes = 10, AchievementsCheckedUtc = DateTimeOffset.UtcNow.AddDays(-2),
        Achievements = [new SteamAchievementData { Id = "32/ACH", AppId = 32, ApiName = "ACH", Name = "Saved", Unlocked = true }] }] };
var emptyAchievements = new FixtureHandler(key) { Mode = "achievements-empty" };
using var emptyAchievementsClient = new HttpClient(emptyAchievements);
var emptyAchievementsProfile = await new SteamWebApiClient(emptyAchievementsClient).ImportAsync(id, key, savedEmpty, null, CancellationToken.None);
Check(!emptyAchievementsProfile.RetryRequired && emptyAchievementsProfile.Games.Single(game => game.AppId == 32).Achievements.Single().Unlocked,
    "An empty achievements list blocked the sync or erased saved achievements");
var outage = new FixtureHandler(key) { Mode = "achievements-503" };
using var outageClient = new HttpClient(outage);
var outageProfile = await new SteamWebApiClient(outageClient).ImportAsync(id, key, null, null, CancellationToken.None);
Check(outageProfile.RetryRequired && outageProfile.PendingAppIds.Contains(33), "A Steam service outage stopped being retryable");
handler.Mode = "private";
await Reject<InvalidOperationException>(() => new SteamWebApiClient(client).ImportAsync(id, key, imported, null, CancellationToken.None), "Private library became an empty collection");
handler.Mode = "incomplete";
await Reject<InvalidDataException>(() => new SteamWebApiClient(client).ImportAsync(id, key, imported, null, CancellationToken.None), "Incomplete Steam response was accepted");
handler.Mode = "rate-limit";
var limitedClient = new SteamWebApiClient(client);
await Reject<InvalidOperationException>(() => limitedClient.ImportAsync(id, key, imported, null, CancellationToken.None), "Rate limit was ignored");
Check(limitedClient.RetryAt > DateTimeOffset.UtcNow.AddSeconds(59), "Rate limit retry scheduled too soon");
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
var sessionPath = SteamProfileStore.SessionPath(directory);
var accountPath = Path.Combine(directory, SteamProfileStore.DataNames[0]);
var fixtureSession = new SteamSession(id, key);
var legacyCredentialPath = Path.Combine(directory,"steam-credentials.json");
var oldConnection = Path.Combine(directory,"steam-connection.json");
StateStorage.WriteAllText(legacyCredentialPath, access.Protect(directory));
StateStorage.WriteAllText(oldConnection, JsonSerializer.Serialize(id));
var legacyAccess = SteamProfileStore.ReadSession(directory)!;
Check(legacyAccess.Personal == true && legacyAccess.SteamId == id && legacyAccess.Token == "", "Legacy user lost personal mode");
Check(!StateStorage.ReadAllText(legacyCredentialPath).Contains(personalKey), "Plaintext legacy key");
direct.Mode = "ok";
await SteamPersonalAccess.Read(directory).VerifyAsync(personalClient, id, default);
var oldVersions = SteamProfileStore.ModeRevisions(directory);
await Reject<OperationCanceledException>(()=>Task.Run(()=>SteamProfileStore.ChangeMode(directory,legacyAccess,true,access,oldVersions,()=>false)),
    "Switched profile overwrote mode");
var sharedSession = new SteamSession(id,key) { Personal=false };
SteamProfileStore.SaveSession(directory,sharedSession,StateStorage.GetRevision(sessionPath),StateStorage.GetRevision(accountPath));
Check(SteamProfileStore.ReadSession(directory)!.Personal==false && SteamProfileStore.HasPersonal(directory,id),"Cannot switch from legacy to shared");
await Reject<StorageConflictException>(()=>Task.Run(()=>SteamProfileStore.ChangeMode(directory,sharedSession,true,access,oldVersions,()=>true)),
    "A stale mode change overwrote a new connection");
var stagePath = Path.Combine(directory,"steam-import-stage.json");
StateStorage.WriteAllText(stagePath,"{}");
SteamProfileStore.ChangeMode(directory,sharedSession,true,access,SteamProfileStore.ModeRevisions(directory),()=>true);
Check(SteamProfileStore.ReadSession(directory)!.Personal==true && StateStorage.Exists(stagePath),"Mode switch lost the batch");
SteamProfileStore.ChangeMode(directory,sharedSession,false,null,SteamProfileStore.ModeRevisions(directory),()=>true);
Check(SteamProfileStore.ReadSession(directory)!.Personal==false && StateStorage.Exists(stagePath),"Return to shared mode lost the batch");
SteamProfileStore.Disconnect(directory,StateStorage.GetRevision(sessionPath),removeLegacy:false);
Check(!SteamProfileStore.HasSession(directory) && SteamProfileStore.ReadSession(directory)==null && StateStorage.Exists(stagePath),
    "Expired authorization reactivated a dormant credential or lost the batch");
SteamProfileStore.SaveSession(directory,new SteamSession(id,key),StateStorage.GetRevision(sessionPath),StateStorage.GetRevision(accountPath));
Check(SteamProfileStore.ReadSession(directory)?.Personal==false && StateStorage.Exists(stagePath),"Renewal lost mode or progress");
SteamProfileStore.Disconnect(directory,StateStorage.GetRevision(sessionPath));
StateStorage.WriteAllText(legacyCredentialPath, JsonSerializer.Serialize("opaque-test-envelope"));
SteamProfileStore.SaveSession(directory, fixtureSession, StateStorage.GetRevision(sessionPath), StateStorage.GetRevision(accountPath));
Check(StateStorage.ReadAllText(legacyCredentialPath)==JsonSerializer.Serialize("opaque-test-envelope"), "Login discarded the encrypted legacy configuration");
Check(SteamProfileStore.ReadSession(directory)?.Token == key && SteamProfileStore.ReadSession(directory)?.SteamId == id, "Session round-trip");
Check(!StateStorage.ReadAllText(sessionPath).Contains(key), "Steam session exposed in plain text");
await Reject<SteamLinkException>(() => Task.Run(() => SteamProfileStore.SaveSession(directory, new SteamSession("76561198000000001", key),
    StateStorage.GetRevision(sessionPath), StateStorage.GetRevision(accountPath))), "Cross-account session accepted");
await Reject<StorageConflictException>(() => Task.Run(() => SteamProfileStore.SaveSession(directory, fixtureSession,
    StateStorage.GetRevision(sessionPath) - 1, StateStorage.GetRevision(accountPath))), "Late connection wrote stale revision");
Check(SteamProfileStore.Read(directory)!.Games[0].Achievements.Count == 1, "Normalized Steam rows did not round-trip");
Check(SteamProfileStore.Read(directory)!.Games[0].Achievements[0].GlobalUnlockPercent == 0.5, "SQLite persistence lost the global percentage");
var noPercent = SteamProfileMerge.Merge(null, imported)!;
noPercent.Games[0].Achievements[0].GlobalUnlockPercent = null;
Check(SteamProfileMerge.Merge(imported, noPercent)!.Games.Single(game => game.AppId == 582660).Achievements[0].GlobalUnlockPercent == 0.5, "Unavailable percentages erased known data");
Check(!Directory.Exists(directory), "Steam state wrote physical JSON files");
SteamProfileStore.Disconnect(directory, StateStorage.GetRevision(sessionPath));
Check(!StateStorage.Exists(legacyCredentialPath), "Explicit disconnect retained credentials");
Check(SteamProfileStore.ReadSession(directory) == null && !StateStorage.Exists(sessionPath + ".bak"), "Removing session left the local connection active");
Check(!SteamProfileStore.HasSession(directory) && SteamProfileStore.Read(directory)!.Games.Count == 2, "Disconnect deleted imported profile data");
var duplicateHistory = new List<GameHistoryEntry>
{
    new() { Name = "Supermarket Simulator", TotalPlaytimeMinutes = 492 },
    new() { Name = "Supermarket Simulator", TotalPlaytimeMinutes = 984 }
};
var deduplicated = ProfileSyncSnapshotFactory.Create(
    new UserProfile { Id = "alice", Name = "Alice" }, duplicateHistory, "device", DateTimeOffset.UtcNow);
Check(deduplicated.Games.Single().TotalPlaytimeSeconds == 984 * 60,
    "Duplicate history entries were summed into the cloud profile");
var sameTitle = Enumerable.Range(1,350).Select(i => new GameHistoryEntry { SteamAppId = 2670630, Name = i % 2 == 0 ? "Nome local" : "Supermarket Simulator", TotalPlaytimeMinutes = 492 }).ToList();
sameTitle.Add(new() { IgdbId = 555, Name = "Nome local", TotalPlaytimeMinutes = 810 });
sameTitle.Add(new() { SteamAppId = 333, Name = "Nome local", TotalPlaytimeMinutes = 13 });
var identitySnapshot = ProfileSyncSnapshotFactory.Create(new UserProfile { Id = "alice" }, sameTitle, "pc", DateTimeOffset.UtcNow);
var identityRoundTrip = ProfileSyncSerializer.DeserializeProfile(ProfileSyncSerializer.SerializeProfile(identitySnapshot))!;
Check(identityRoundTrip.Games.Count == 3 && identityRoundTrip.TotalPlaytimeSeconds == (492+810+13)*60 &&
    identityRoundTrip.Games.Single(g => g.SteamAppId == 2670630).TotalPlaytimeSeconds == 29520 &&
    identityRoundTrip.Games.Single(g => g.IgdbId == 555).TotalPlaytimeSeconds == 810*60, "Cloud identity mixed homonyms, lost IGDB or multiplied 492 minutes");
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

// Garante que um reparo de horas (204h -> 6h) propague para o Google Drive em
// vez de voltar para 204h no Math.Max, e que o IgdbId confirmado nunca se perca.
var repairBase = new CloudProfileV1
{
    SchemaVersion = 8, ProfileId = "brother", ProfileName = "Brother",
    Games = [new CloudGameHistoryEntryV1 { GameKey = "igdb:19565", IgdbId = 19565, Name = "Spider-Man", TotalPlaytimeSeconds = 204 * 3600 }],
    TotalPlaytimeSeconds = 204 * 3600
};
var repairedLocal = ProfileSyncSerializer.DeserializeProfile(ProfileSyncSerializer.SerializeProfile(repairBase))!;
repairedLocal.Games[0].TotalPlaytimeSeconds = 6 * 3600;
repairedLocal.TotalPlaytimeSeconds = 6 * 3600;
var unrepairedRemote = ProfileSyncSerializer.DeserializeProfile(ProfileSyncSerializer.SerializeProfile(repairBase))!;
var repairMerge = ProfileSyncEngine.MergeThreeWay(repairBase, repairedLocal, unrepairedRemote);
Check(!repairMerge.HasConflicts && repairMerge.RemoteNeedsUpdate && !repairMerge.LocalNeedsUpdate &&
    repairMerge.MergedProfile.Games.Single().TotalPlaytimeSeconds == 6 * 3600,
    "Corrupted cloud total overwrote the local one-time playtime repair.");
var concurrentRemoteSession = ProfileSyncSerializer.DeserializeProfile(ProfileSyncSerializer.SerializeProfile(repairBase))!;
concurrentRemoteSession.Games[0].TotalPlaytimeSeconds = 205 * 3600;
concurrentRemoteSession.TotalPlaytimeSeconds = 205 * 3600;
var repairPlusIncrement = ProfileSyncEngine.MergeThreeWay(repairBase, repairedLocal, concurrentRemoteSession);
Check(repairPlusIncrement.MergedProfile.Games.Single().TotalPlaytimeSeconds == 7 * 3600,
    "Concurrent gameplay increment was lost or re-inflated during playtime repair merge.");
var missingLocalIgdb = new CloudProfileV1
{
    SchemaVersion = 8, ProfileId = "brother", ProfileName = "Brother",
    Games = [new CloudGameHistoryEntryV1 { GameKey = "igdb:2671", IgdbId = 0, Name = "Guitar Hero III", TotalPlaytimeSeconds = 360 * 60 }]
};
var confirmedRemoteIgdb = new CloudProfileV1
{
    SchemaVersion = 8, ProfileId = "brother", ProfileName = "Brother",
    Games = [new CloudGameHistoryEntryV1 { GameKey = "igdb:2671", IgdbId = 2671, Name = "Guitar Hero III", TotalPlaytimeSeconds = 360 * 60 }]
};
Check(ProfileSyncEngine.MergeThreeWay(missingLocalIgdb, missingLocalIgdb, confirmedRemoteIgdb).MergedProfile.Games.Single().IgdbId == 2671 &&
    ProfileSyncEngine.MergeLegacy(missingLocalIgdb, confirmedRemoteIgdb).MergedProfile.Games.Single().IgdbId == 2671,
    "Remote confirmed IGDB identity was wiped when local IgdbId was zero.");
await Reject<InvalidDataException>(() => Task.Run(() => SteamProfileStore.Validate(new SteamProfileData { SteamId = id, Games = new() { new() { AppId = 1, PlaytimeMinutes = -1 } } })), "Negative remote playtime was accepted");

{
    string syncedDir = Path.Combine(root, "Data", "users", "synced-steam");
    const string personalHex = "0123456789abcdef0123456789abcdef";
    string[] syncedPaths =
    {
        SteamProfileStore.SessionPath(syncedDir),
        SteamProfileStore.PersonalPath(syncedDir),
        Path.Combine(syncedDir, "steam-connection.json")
    };
    SteamProfileStore.ApplySynced(syncedDir, id, key, personalHex, removeSession: false, removePersonal: false,
        StateStorage.ReadRevisions(syncedPaths), personalMode: false);
    var stdSession = SteamProfileStore.ReadSession(syncedDir);
    Check(stdSession != null && stdSession.SteamId == id && stdSession.Token == key && stdSession.Personal == false,
        "ApplySynced must respect explicit Standard mode when both token and saved personal key exist");
    Check(SteamPersonalAccess.Read(syncedDir).ExportSecret() == personalHex && SteamProfileStore.PersonalAccount(syncedDir) == id,
        "ApplySynced must re-protect the synced personal key with local DPAPI");

    SteamProfileStore.ApplySynced(syncedDir, id, sessionToken: null, personalKey: personalHex, removeSession: false, removePersonal: false,
        StateStorage.ReadRevisions(syncedPaths), personalMode: false);
    var personalOnlySession = SteamProfileStore.ReadSession(syncedDir);
    Check(personalOnlySession != null && personalOnlySession.Token == "" && personalOnlySession.Personal == true,
        "Personal-only synced Steam credential must enable Personal mode even without a browser session token");

    SteamProfileStore.Disconnect(syncedDir, StateStorage.GetRevision(SteamProfileStore.SessionPath(syncedDir)), removeLegacy: false);
    Check(SteamProfileStore.HasExpiredSessionMarker(syncedDir) && !SteamProfileStore.HasSession(syncedDir),
        "Token expiry Disconnect(removeLegacy:false) must leave the dormant expiry marker instead of looking like an explicit unlink");

    SteamProfileStore.Disconnect(syncedDir, StateStorage.GetRevision(SteamProfileStore.SessionPath(syncedDir)), removeLegacy: true);
    Check(!SteamProfileStore.HasExpiredSessionMarker(syncedDir) && !SteamProfileStore.HasSession(syncedDir) &&
          !StateStorage.Exists(SteamProfileStore.PersonalPath(syncedDir)),
        "Explicit Disconnect(removeLegacy:true) must remove session, expiry marker and personal key");
}

Check(StateStorage.CheckIntegrity() == "ok", "Steam writes violated SQLite integrity");
Console.WriteLine($"PASS: {checks} Steam integration checks; HTTP fixtures, no live account used.");

sealed class FixtureHandler(string expectedKey) : HttpMessageHandler
{
    public int Calls;
    public string Mode = "ok";
    public bool Personal;
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        Calls++;
        if (Personal)
        {
            if (request.RequestUri!.GetLeftPart(UriPartial.Authority) != "https://api.steampowered.com" ||
                request.RequestUri.Query.Contains(expectedKey) || request.Headers.Authorization != null ||
                request.Headers.GetValues("x-webapi-key").Single() != expectedKey)
                throw new Exception("Personal key crossed the service boundary");
            if (Mode == "denied") return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden));
        }
        else if (!request.RequestUri!.AbsoluteUri.StartsWith(SteamLinkClient.Origin + "/v1/steam/", StringComparison.Ordinal) ||
            request.RequestUri.Query.Contains(expectedKey) || request.Headers.Authorization?.Scheme != "Bearer" ||
            request.Headers.Authorization.Parameter != expectedKey || request.Headers.Contains("x-webapi-key"))
            throw new Exception("Steam credential escaped its authorized HTTPS header");
        string body;
        if (Mode == "rate-limit") return Task.FromResult(new HttpResponseMessage(HttpStatusCode.TooManyRequests));
        if (Mode == "malformed") return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}") });
        if (Mode == "achievements-500" && request.RequestUri.AbsolutePath.Contains("GetPlayerAchievements"))
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError));
        if (Mode == "achievements-503" && request.RequestUri.AbsolutePath.Contains("GetPlayerAchievements"))
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
        if (request.RequestUri.AbsolutePath.Contains("GetPlayerSummaries")) body = "{\"response\":{\"players\":[{\"steamid\":\"76561198000000000\",\"personaname\":\"Steam Player\",\"avatarfull\":\"https://avatars.steamstatic.com/avatar.jpg\"}]}}";
        else if (request.RequestUri.AbsolutePath.Contains("GetPlayerAchievements") && request.RequestUri.Query.Contains("&appid=10&"))
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest));
        else if (Mode == "stats-only" && request.RequestUri.AbsolutePath.Contains("GetOwnedGames")) body = """{"response":{"game_count":1,"games":[{"appid":30,"name":"Stats Only","playtime_forever":60}]}}""";
        else if (Mode == "stats-only" && request.RequestUri.AbsolutePath.Contains("GetRecentlyPlayedGames")) body = """{"response":{"total_count":1,"games":[{"appid":30,"name":"Stats Only","playtime_forever":60}]}}""";
        else if (Mode == "stats-only" && request.RequestUri.AbsolutePath.Contains("GetPlayerAchievements")) body = """{"playerstats":{"steamID":"76561198000000000","gameName":"Stats Only","success":true}}""";
        else if (Mode == "achievements-500" && request.RequestUri.AbsolutePath.Contains("GetOwnedGames")) body = """{"response":{"game_count":1,"games":[{"appid":31,"name":"Server Error Game","playtime_forever":60}]}}""";
        else if (Mode == "achievements-500" && request.RequestUri.AbsolutePath.Contains("GetRecentlyPlayedGames")) body = """{"response":{"total_count":1,"games":[{"appid":31,"name":"Server Error Game","playtime_forever":60}]}}""";
        else if (Mode == "achievements-empty" && request.RequestUri.AbsolutePath.Contains("GetOwnedGames")) body = """{"response":{"game_count":1,"games":[{"appid":32,"name":"Empty Game","playtime_forever":60}]}}""";
        else if (Mode == "achievements-empty" && request.RequestUri.AbsolutePath.Contains("GetRecentlyPlayedGames")) body = """{"response":{"total_count":1,"games":[{"appid":32,"name":"Empty Game","playtime_forever":60}]}}""";
        else if (Mode == "achievements-empty" && request.RequestUri.AbsolutePath.Contains("GetPlayerAchievements")) body = """{"playerstats":{"steamID":"76561198000000000","gameName":"Empty Game","success":true,"achievements":[]}}""";
        else if (Mode == "achievements-503" && request.RequestUri.AbsolutePath.Contains("GetOwnedGames")) body = """{"response":{"game_count":1,"games":[{"appid":33,"name":"Outage Game","playtime_forever":60}]}}""";
        else if (Mode == "achievements-503" && request.RequestUri.AbsolutePath.Contains("GetRecentlyPlayedGames")) body = """{"response":{"total_count":1,"games":[{"appid":33,"name":"Outage Game","playtime_forever":60}]}}""";
        else if (Mode == "shared-hours" && request.RequestUri.AbsolutePath.Contains("GetRecentlyPlayedGames")) body = """{"response":{"total_count":1,"games":[{"appid":1593500,"playtime_forever":86,"playtime_2weeks":7}]}}""";
        else if (request.RequestUri.AbsolutePath.Contains("GetRecentlyPlayedGames")) body = """{"response":{"total_count":1,"games":[{"appid":582660,"name":"Black Desert","playtime_forever":7200}]}}""";
        else if (Mode == "unlisted" && request.RequestUri.AbsolutePath.Contains("GetOwnedGames")) body = """{"response":{"game_count":0}}""";
        else if (Mode == "unlisted" && request.RequestUri.AbsolutePath.Contains("GetPlayerAchievements")) body = """{"playerstats":{"gameName":"New game","success":true,"achievements":[{"apiname":"ACH_ONE","achieved":1}]}}""";
        else if (Mode == "family" && request.RequestUri.AbsolutePath.Contains("GetOwnedGames")) body = """{"response":{"game_count":2,"games":[{"appid":582660,"name":"Black Desert","playtime_forever":7200},{"appid":10,"name":"Never Played","playtime_forever":0},{"appid":1593500,"name":"God of War","playtime_forever":86},{"appid":20,"name":"Family Shared","playtime_forever":12}]}}""";
        else if (Mode == "family-duplicates" && request.RequestUri.AbsolutePath.Contains("GetOwnedGames")) body = """{"response":{"game_count":3,"games":[{"appid":582660,"name":"Black Desert","playtime_forever":7200},{"appid":10,"name":"Never Played","playtime_forever":0},{"appid":1593500,"name":"God of War","playtime_forever":86},{"appid":582660,"name":"Black Desert","playtime_forever":7000}]}}""";
        else if (request.RequestUri.AbsolutePath.Contains("GetOwnedGames")) body = Mode == "private" ? "{\"response\":{}}" : Mode == "incomplete" ? "{\"response\":{\"game_count\":2}}" : "{\"response\":{\"game_count\":2,\"games\":[{\"appid\":582660,\"name\":\"Black Desert\",\"playtime_forever\":7200},{\"appid\":10,\"name\":\"Never Played\",\"playtime_forever\":0}]}}";
        else if(request.RequestUri.AbsolutePath.Contains("GetSchemaForGame")) body = "{\"game\":{\"availableGameStats\":{\"achievements\":[{\"name\":\"ACH_ONE\",\"icon\":\"https://cdn.steamstatic.com/steamcommunity/public/images/apps/582660/aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa.jpg\"}]}}}";
        else if(request.RequestUri.AbsolutePath.Contains("GetGlobalAchievementPercentagesForApp")) body = "{\"achievementpercentages\":{\"achievements\":[{\"name\":\"ACH_ONE\",\"percent\":0.5}]}}";
        else body = "{\"playerstats\":{\"success\":true,\"achievements\":[{\"apiname\":\"ACH_ONE\",\"name\":\"First achievement\",\"achieved\":1,\"unlocktime\":1700000000}]}}";
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) });
    }
}
