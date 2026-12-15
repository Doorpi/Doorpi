using Doorpi;
using Doorpi.Social;
using Doorpi.Storage;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

if (args.Contains("--local-sign-in"))
{
    var localApi = new Uri("http://localhost:8080/");
    using var apiClient = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false }) { BaseAddress = localApi };
    var id = Guid.NewGuid().ToString("N");
    var email = $"doorpi-{id}@example.test";
    var password = Guid.NewGuid().ToString("N") + "!a1";
    using var registration = await apiClient.PostAsJsonAsync("v1/auth/register", new { email, password, display_name = "Doorpi QA" });
    registration.EnsureSuccessStatusCode();
    var session = await SocialSignIn.LoginAsync(apiClient,localApi,email,password,default);
    var sample = new GameModel { Id = "legacy-qa", Name = "Doorpi QA Game", TotalPlaytimeMinutes = 12 };
    async Task<string> Push(SocialSession credentials)
    {
        var oneTime = await SocialSignIn.StartAsync(apiClient,localApi,credentials.Access,default);
        var snapshot = SocialSnapshot.Build(oneTime,id,"Local QA",[sample],new Dictionary<int,TrophyCount>(),DateTimeOffset.UtcNow);
        return (await SocialSnapshot.SendWithIdentity(apiClient,new Uri(localApi,"v1/connections/doorpi/complete"),snapshot,default)).Id;
    }
    var connection = await Push(session);
    var resumed = await SocialSignIn.RenewAsync(apiClient,localApi,session.Refresh,default);
    if (resumed.Name != "Doorpi QA" || string.IsNullOrWhiteSpace(connection) || await SocialSignIn.ConnectionIdAsync(apiClient,localApi,resumed.Access,default) != connection)
        throw new Exception("Falha ao retomar o perfil do Social.");
    sample.TotalPlaytimeMinutes = 84;
    if (await Push(resumed) != connection) throw new Exception("Vínculo duplicado.");
    using var historyRequest = new HttpRequestMessage(HttpMethod.Get,"v1/me/doorpi/legacy-games");
    historyRequest.Headers.Authorization = new("Bearer",resumed.Access);
    using var historyResponse = await apiClient.SendAsync(historyRequest);
    historyResponse.EnsureSuccessStatusCode();
    using var historyResult = JsonDocument.Parse(await historyResponse.Content.ReadAsStringAsync());
    if (historyResult.RootElement.GetProperty("items").EnumerateArray().Single().GetProperty("playtime_minutes").GetInt32() != 84)
        throw new Exception("O site não recebeu as novas horas.");
    await SocialSignIn.DisconnectAsync(apiClient,localApi,resumed.Access,default);
    if (await SocialSignIn.ConnectionIdAsync(apiClient,localApi,resumed.Access,default) != "") throw new Exception("Vínculo não removido.");
    Console.WriteLine("API local: login, renovação, horas de 12 para 84 minutos e desvínculo confirmados.");
    return;
}

int checks = 0;
void Check(bool ok, string name)
{
    if (!ok) throw new Exception(name);
    checks++;
}
var libraryTargets = new List<GameModel>
{
    new() { Id = "path-a", Name = "A", Path = @"C:\Games\A\A.exe" },
    new() { Id = "path-b", Name = "B", Path = @"D:\Games\B\B.exe" },
    new() { Id = "rom-c", Name = "C", EmulatorId = "ps2", RomPath = @"D:\Roms\C.iso" },
    new() { Id = "rom-d", Name = "D", EmulatorId = "ps2", RomPath = @"D:\Roms\D.iso" },
    new() { Id = "url-e", Name = "E", LaunchUrl = "https://example.test/game" },
    new() { Id = "store-path", Name = "F", LaunchUrl = "com.epicgames.launcher://apps/x", Path = @"E:\Games\F\F.exe" }
};
Check(GameExecutable.FindLibraryDuplicate(libraryTargets, new GameModel { Path = @"c:/games/A/A.EXE" })?.Id == "path-a",
    "Capitalização e separadores do mesmo executável são duplicata");
Check(GameExecutable.FindLibraryDuplicate(libraryTargets, libraryTargets[0]) == null,
    "A edição do próprio jogo não é duplicata");
Check(GameExecutable.FindLibraryDuplicate(libraryTargets, new GameModel { Path = @"C:\Games\C\C.exe" }) == null,
    "Executável diferente não é duplicata");
Check(GameExecutable.FindLibraryDuplicate(libraryTargets,
        new GameModel { EmulatorId = "ps2", RomPath = @"d:/roms/C.ISO" })?.Id == "rom-c",
    "Mesmo emulador e ROM são duplicata");
Check(GameExecutable.FindLibraryDuplicate(libraryTargets,
        new GameModel { EmulatorId = "ps2", RomPath = @"D:\Roms\E.iso" }) == null,
    "ROM diferente no mesmo emulador não é duplicata");
Check(GameExecutable.FindLibraryDuplicate(libraryTargets,
        new GameModel { LaunchUrl = "HTTPS://EXAMPLE.TEST/GAME" })?.Id == "url-e",
    "URL idêntica sem diferenciar maiúsculas é duplicata");
Check(GameExecutable.FindLibraryDuplicate(libraryTargets,
        new GameModel { Path = @"e:/games/F/F.EXE" })?.Id == "store-path",
    "Executável cadastrado de um item de loja também é duplicata");
Check(GameExecutable.FindLibraryDuplicate(libraryTargets,
        new GameModel { LaunchUrl = "COM.EPICGAMES.LAUNCHER://APPS/X" })?.Id == "store-path",
    "URL do item de loja também é identidade da biblioteca");
Check(GameExecutable.FindLibraryDuplicate(libraryTargets, new GameModel()) == null,
    "Destino vazio não é duplicata");
Check(GameExecutable.FindLibraryDuplicate(libraryTargets,
        new GameModel { Path = @"C:\Games\A\A.exe", LaunchCommand = @"""C:\Games\A\A.exe"" --profile 2" }) == null,
    "Mesmo executável com argumentos diferentes continua sendo outro jogo");
const string code = "00123456", owner = "júnior-1234";
var now = new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.FromHours(-3));
var counts = new Dictionary<int,TrophyCount> { [100] = new(4, 6, false) };
var root = Path.Combine(AppContext.BaseDirectory, "test-data", Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(Path.Combine(root, "Data"));
StateStorage.Initialize(root);
var path = Path.Combine(root, "Data", "users", owner, "games.json");
StateStorage.WriteAllText(path, """[{"Name":"Original","Path":"C:\\private\\run.exe","TotalPlaytimeMinutes":75,"LastSessionMinutes":2}]""");
GameModel ReadGame() => JsonSerializer.Deserialize<GameModel>(StateStorage.ReadEntitySnapshot(path).Entities.Single().Payload)!;
var original = ReadGame();
Check(original.IgdbId == 0 && original.Id.Length > 0, "Legacy library");
var libraryFolder = Path.GetDirectoryName(path)!;
try { LegacyCatalog.Confirm(libraryFolder,[(original,"",123)],()=>false); throw new Exception("Late write"); }
catch(OperationCanceledException) { Check(ReadGame().IgdbId==0,"Switching profiles cancels pending confirmation"); }
StateStorage.UpdateCollectionItem(path, original.Id, """{"Name":"Other"}""", StateStorage.GetRevision(path));
try { LegacyCatalog.Confirm(libraryFolder,[(original,"",123)],()=>true); throw new Exception("Stale write"); }
catch(InvalidOperationException) { Check(ReadGame().IgdbId==0,"A concurrent rename invalidates the confirmation"); }
StateStorage.UpdateCollectionItem(path, original.Id, """{"Name":"Original","LastSessionMinutes":3}""", StateStorage.GetRevision(path));
LegacyCatalog.Confirm(libraryFolder,[(original,"",123)],()=>true);
var adopted = ReadGame();
foreach (long replacement in new long[] { 456, 0 })
{
    try { LegacyCatalog.Confirm(libraryFolder,[(adopted,"",replacement)],()=>true); throw new Exception("Binding changed"); }
    catch (InvalidOperationException) { Check(ReadGame().IgdbId == 123, "Confirmed IGDB cannot be replaced or cleared"); }
}
Check(adopted.IgdbId==123 && adopted.Id==original.Id && adopted.TotalPlaytimeMinutes==75 && adopted.LastSessionMinutes==3,
    "Confirmation preserves identity, hours and concurrent session updates");
StateStorage.UpdateCollectionItem(path, original.Id, """{"IgdbId":9000000001}""", StateStorage.GetRevision(path));
StateStorage.UpdateCollectionItem(path, original.Id, """{"Name":"Renamed"}""", StateStorage.GetRevision(path));
var renamed = ReadGame();
Check(renamed.Id == original.Id && renamed.IgdbId == 9000000001, "Rename persisted through SQLite");
var consolidated = SocialSnapshot.ProfileGames([new GameModel {Id="played-local",Name="Local",TotalPlaytimeMinutes=4}],
    [new GameHistoryEntry {LibraryGameKey="played-local",TotalPlaytimeMinutes=11},
     new GameHistoryEntry {LibraryGameKey="removed-local",Name="Removed",IgdbId=8,TotalPlaytimeMinutes=15},
     new GameHistoryEntry {Name="Unknown legacy key",TotalPlaytimeMinutes=2}]).ToList();
Check(consolidated.Count==2 && consolidated.Single(g=>g.Id=="played-local").TotalPlaytimeMinutes==11 &&
    consolidated.Single(g=>g.Id=="removed-local").IgdbId==8,"Consolidated totals and original keys of removed games");
var historyPath = Path.Combine(Path.GetDirectoryName(path)!,"game-history.json");
StateStorage.WriteAllText(historyPath, """[{"Id":"old-switch","Name":"Old Game","TotalPlaytimeMinutes":92}]""");
List<GameModel> ReadArchive() => SocialSnapshot.ProfileGames([],JsonSerializer.Deserialize<List<GameHistoryEntry>>(StateStorage.ReadAllText(historyPath))!).ToList();
var archived = ReadArchive().Single();
Check(archived.HistoryEntryId=="old-switch" && archived.Id=="old-switch","History-only game keeps its persisted key");
using(var before=JsonDocument.Parse(SocialSnapshot.Build(code,owner,"Perfil",ReadArchive(),counts,now)))
    Check(before.RootElement.GetProperty("games").GetArrayLength()==0 &&
        before.RootElement.GetProperty("pending_games")[0].GetProperty("total_playtime_seconds").GetInt64()==5520,
        "Unidentified hours stay separate even when linking with zero identified games");
LegacyCatalog.Confirm(Path.GetDirectoryName(historyPath)!, [(archived,"",0)], () => true);
Check(ReadArchive().Single().CatalogReviewDeferred && ReadArchive().Single().TotalPlaytimeMinutes==92,"Deferral persists without losing historical hours");
using(var omitted=JsonDocument.Parse(SocialSnapshot.Build(code,owner,"Perfil",ReadArchive(),counts,now)))
    Check(omitted.RootElement.GetProperty("pending_games").GetArrayLength()==0 &&
        omitted.RootElement.GetProperty("games").GetArrayLength()==0, "Unavailable history isn't submitted or counted");
LegacyCatalog.Confirm(Path.GetDirectoryName(historyPath)!, [(ReadArchive().Single(),"",789)], () => true);
using(var after=JsonDocument.Parse(SocialSnapshot.Build(code,owner,"Perfil",ReadArchive(),counts,now)))
    Check(after.RootElement.GetProperty("pending_games").GetArrayLength()==0 &&
        after.RootElement.GetProperty("games")[0].GetProperty("game_key").GetString()=="old-switch" &&
        after.RootElement.GetProperty("games")[0].GetProperty("igdb_id").GetInt64()==789 &&
        after.RootElement.GetProperty("games")[0].GetProperty("total_playtime_seconds").GetInt64()==5520,
        "Confirming a historical game promotes the same hours and key on the next snapshot");
var homonyms = SocialSnapshot.ProfileGames([new GameModel {Id="pc",Name="Classic",IgdbId=56,TotalPlaytimeMinutes=10,Source="Epic"}],
    [new GameHistoryEntry {Id="handheld",Name="Classic",TotalPlaytimeMinutes=300,Source="emulator"}]).ToList();
Check(homonyms.Count==2 && homonyms.Single(g=>g.Id=="pc").TotalPlaytimeMinutes==10 &&
    LegacyCatalog.Unidentified(homonyms.Single(g=>g.Id=="handheld")), "A historical homonym cannot supply hours to a confirmed game");
var identityGuard = SocialSnapshot.ProfileGames(
    [new GameModel {Id="steam-game",Name="Same",LocalSteamAppId=100,TotalPlaytimeMinutes=0}],
    [new GameHistoryEntry {Id="igdb-history",Name="Same",IgdbId=200,TotalPlaytimeMinutes=9000}]).ToList();
Check(identityGuard.Single(g=>g.Id=="steam-game").TotalPlaytimeMinutes==0 &&
    identityGuard.Single(g=>g.Id=="igdb-history").IgdbId==200,
    "An IGDB history cannot supply hours to a Steam game with a different identity");
var restoredIdentity = SocialSnapshot.ProfileGames(
    [new GameModel {Id="restore-identity",Name="Game",TotalPlaytimeMinutes=0}],
    [new GameHistoryEntry {Id="restore-history",Name="Game",IgdbId=200,
        LibraryGameKey="restore-identity",TotalPlaytimeMinutes=9000}]).Single();
Check(restoredIdentity.IgdbId==200 && restoredIdentity.TotalPlaytimeMinutes==9000,
    "A linked history restores the confirmed identity of a local item");
var steam = new GameModel { Id="local-2", LocalSteamAppId=100, Name="Steam", TotalPlaytimeMinutes=6, LastPlayed=now.UtcDateTime };
string Build(IEnumerable<GameModel> games, string account = owner) => SocialSnapshot.Build(code,account,"Perfil",games,counts,now);
var doorpiLocal = new GameModel { Id="slot-1", StatisticsKey="source-1", Name="Nome escolhido", Path="local.exe",
    LocalSteamAppId=111, TotalPlaytimeMinutes=0 };
var platinumLocal = new Dictionary<int,TrophyCount> { [111] = new(2,2,true) };
using(var onlyDoorpi = JsonDocument.Parse(SocialSnapshot.Build(code,owner,"Perfil",[doorpiLocal],platinumLocal,now)))
{
    var posted = onlyDoorpi.RootElement.GetProperty("games").EnumerateArray().Single();
    Check(posted.GetProperty("game_key").GetString()=="source-1" && posted.GetProperty("platinum").GetBoolean() &&
        posted.GetProperty("total_playtime_seconds").GetInt64()==0,"Doorpi trophies require neither Steam ownership nor fabricated hours");
}
doorpiLocal.StatisticsTarget=doorpiLocal.TargetFingerprint();
doorpiLocal.LaunchCommand="other.exe";
doorpiLocal.TotalPlaytimeMinutes=600000;
using(var changedTarget = JsonDocument.Parse(Build([doorpiLocal])))
    Check(changedTarget.RootElement.GetProperty("games").GetArrayLength()==0,"A different target inherited Doorpi evidence");
doorpiLocal.StatisticsTarget="";
doorpiLocal.LaunchCommand="steam://run/222";
using(var conflict = JsonDocument.Parse(Build([doorpiLocal])))
    Check(conflict.RootElement.GetProperty("games").GetArrayLength()==0,"Conflicting Steam IDs were exported");
var json = Build([renamed, steam, new GameModel {Id="unplayed", Name="Unplayed", TotalPlaytimeMinutes=0}]);
using var doc = JsonDocument.Parse(json);
var body = doc.RootElement;
Check(body.GetProperty("code").GetString() == code && body.GetProperty("schema_version").GetInt32() == 1 &&
    body.GetProperty("account_id").GetString() == owner && body.GetProperty("generated_at").GetDateTime() == now.UtcDateTime, "Snapshot header");
var entries = body.GetProperty("games");
Check(entries.GetArrayLength()==2, "Only played games");
var local = entries[1];
Check(local.GetProperty("game_key").GetString()==original.Id && local.GetProperty("igdb_id").GetInt64()==renamed.IgdbId &&
    local.GetProperty("total_playtime_seconds").GetInt64()==4500 && !local.TryGetProperty("last_played_utc",out _) &&
    !local.TryGetProperty("achievements_total",out _), "Consolidated time and optional fields");
Check(entries[0].GetProperty("steam_app_id").GetInt32()==100 && entries[0].GetProperty("achievements_unlocked").GetInt32()==4 &&
    !entries[0].GetProperty("platinum").GetBoolean() && entries[0].GetProperty("last_played_utc").GetDateTime()==now.UtcDateTime, "Steam snapshot");
Check(!json.Contains("private") && local.EnumerateObject().Count()==5, "Whitelist");
try { Build([], "bad/id"); throw new Exception("Accepted invalid account"); } catch(ArgumentException) { checks++; }
using(var limits=JsonDocument.Parse(Build(Enumerable.Range(1,5100).Select(i=>new GameModel {Id=i.ToString(), IgdbId=i, Name="Game", TotalPlaytimeMinutes=1}))))
    Check(limits.RootElement.GetProperty("games").GetArrayLength()==5000,"5000 limit");
using(var limits=JsonDocument.Parse(Build([new GameModel {Id="long",IgdbId=1,Name=string.Concat(Enumerable.Repeat("🎮",100)),TotalPlaytimeMinutes=1},
    new GameModel {Id=new string('a',201),IgdbId=2,Name="Invalid",TotalPlaytimeMinutes=1}])))
    Check(limits.RootElement.GetProperty("games").GetArrayLength()==1 && Encoding.UTF8.GetByteCount(limits.RootElement.GetProperty("games")[0].GetProperty("name").GetString()!)==300,"UTF-8 limits");
Check(SocialEndpoint.Resolve(null,null,false)==null && SocialEndpoint.Resolve(null,null,true)!.Port==8080,"Release and dev defaults");
foreach(var value in new[]{"http://example.org","http://127.0.0.2","http://localhost.example.org","https://user:password@example.org","file:///C:/bad"})
    Check(SocialEndpoint.Resolve(value,null,false)==null,value);
var endpoint = SocialEndpoint.Resolve("https://server.example/base",null,false)!;
Check(endpoint.AbsolutePath=="/base/v1/connections/doorpi/complete","Endpoint path");
Check(SocialEndpoint.Resolve(null,"https://build.example",false)!.Host=="build.example","Build setting");
Check(SocialEndpoint.Resolve("http://localhost:8081","https://build.example",false)!.Port==8081,"Dev override");
var socialApi = SocialEndpoint.ResolveBase("https://social.example/base",null,false)!;
using (var http = new HttpClient(new LoginHttp(socialApi, allowed: true)))
    Check(await SocialSignIn.RequestCodeAsync(http,socialApi,"profile@example.test","fixture",default)==code,
        "Native sign-in obtains a one-time connection code");
using (var http = new HttpClient(new LoginHttp(socialApi, allowed: false)))
{
    try
    {
        await SocialSignIn.RequestCodeAsync(http,socialApi,"profile@example.test","wrong",default);
        throw new Exception("Invalid credentials accepted");
    }
    catch (SocialApiException ex) { Check(ex.Code=="invalid_credentials","Invalid credentials do not start a link"); }
}
var link = SocialEndpoint.ResolveLink("https://server.example/base",null,false)!;
Check(link.AbsolutePath=="/base/v1/connections/doorpi/link","Link endpoint path");
Check(SocialEndpoint.ResolveLink(null,null,false)==null && SocialEndpoint.ResolveLink(null,null,true)!.Port==8080,"Link endpoint defaults");
Check(new SocialApiException(409,"provider_already_connected","x") is InvalidOperationException,"API error is dialog friendly");
Check(!SocialSnapshot.ValidCode("1234567a") && !SocialSnapshot.ValidCode("１２３４５６７８") && SocialSnapshot.ValidCode(code),"Eight ASCII digits");
var linkPage = new Uri("https://social.example/base/v1/connections/doorpi/link?nonce=abc");
Check(SocialLinkMessage.IsSamePage(linkPage, "https://social.example/base/v1/connections/doorpi/link?nonce=abc") &&
    SocialLinkMessage.IsSamePage(linkPage, "https://SOCIAL.example/base/v1/connections/doorpi/link") &&
    !SocialLinkMessage.IsSamePage(linkPage, "https://social.example/base/v1/connections/doorpi/link/extra") &&
    !SocialLinkMessage.IsSamePage(linkPage, "https://social.example/other/v1/connections/doorpi/link") &&
    !SocialLinkMessage.IsSamePage(linkPage, "http://social.example/base/v1/connections/doorpi/link") &&
    !SocialLinkMessage.IsSamePage(linkPage, null), "Link source");
Check(SocialLinkMessage.TryReadCode(
        """doorpi_social_link:{"type":"doorpiSocialLinkCode","nonce":"abc","code":"12345678"}""", "abc", out var parsedCode) &&
    parsedCode == "12345678", "Link code message");
Check(!SocialLinkMessage.TryReadCode(
        """doorpi_social_link:{"type":"doorpiSocialLinkCode","nonce":"abc","code":"1234567a"}""", "abc", out _) &&
    !SocialLinkMessage.TryReadCode(
        """doorpi_social_link:{"type":"doorpiSocialLinkCode","nonce":"other","code":"12345678"}""", "abc", out _) &&
    !SocialLinkMessage.TryReadCode(
        """doorpi_social_link:{"type":1,"nonce":"abc","code":"12345678"}""", "abc", out _) &&
    !SocialLinkMessage.TryReadCode("doorpi_social_link:not json", "abc", out _) &&
    !SocialLinkMessage.TryReadCode("close_app", "abc", out _), "Invalid link messages");
var catalogItem = JsonSerializer.Deserialize<IgdbGame>(
    """{"id":1,"name":"Demo","landscapes":["first"],"background":{"imageId":"best","width":5120,"height":2880}}""",
    new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
var background = catalogItem.Background!;
var importBanner = background.ForImport(new GameModel { IsPendingArtwork = true });
Check(importBanner.Preferred?.EndsWith("/t_1080p_2x/best.jpg") == true &&
    importBanner.Fallback?.EndsWith("/t_1080p/best.jpg") == true && catalogItem.Landscapes.Single() == "first",
    "Use the best background within 4K, preserving the gallery");
Check(new IgdbBackground("medium", 2560, 1440).ForImport(new()).Preferred?.EndsWith("/t_original/medium.jpg") == true,
    "Native QHD without upscaling");
Check(new IgdbBackground("small", 1920, 1080).ForImport(new()).Fallback == null &&
    new IgdbBackground("../invalid", 3000, 1600).ForImport(new()).Preferred == null, "Avoid redundant or invalid URLs");
Check(background.ForImport(new() { HeroImage = "custom.png" }) == default &&
    background.ForImport(new() { HeroSourceUrl = "https://example.test/preview" }) == default &&
    background.ForImport(new() { HeroStaticImage = "manual.jpg" }) == default, "Preserve selected backgrounds");
var attempts = new List<(string Url, int Timeout)>();
var downloaded = await IgdbBackground.DownloadAsync("large", "small", 3500, (url, timeout) => {
    attempts.Add((url, timeout));
    return Task.FromResult("local");
}, () => true);
Check(downloaded == ("local","large") && attempts.Count == 1, "Single successful download");
attempts.Clear();
downloaded = await IgdbBackground.DownloadAsync("large", "small", 3500, async (url, timeout) => {
    attempts.Add((url, timeout));
    if (url == "small") return "local";
    await Task.Delay(30);
    return "";
}, () => true);
Check(downloaded == ("local","small") && attempts.Count == 2 && attempts[0].Timeout == 2100 &&
    attempts[1].Timeout is > 0 and < 3500, "Retry uses the remaining time and stores the actual URL");
var expired = await IgdbBackground.DownloadAsync("large", "small", 15, async (url, _) => {
    Check(url == "large", "Do not start a second transfer after the time budget expires");
    await Task.Delay(45);
    return "";
}, () => true);
Check(expired.Local == "", "Timeout leaves the background unchanged");
var stillCurrent = true;
await IgdbBackground.DownloadAsync("large", "small", 3500, (url, _) => {
    Check(url == "large", "A profile change prevents the fallback");
    stillCurrent = false;
    return Task.FromResult("");
}, () => stillCurrent);

var fixture = new[] {
    new IgdbGame(1,"Resident Evil 2",null,[],1998,["PlayStation"]),
    new IgdbGame(2,"Resident Evil 2",null,[],2019,["PC (Microsoft Windows)"]),
    new IgdbGame(3,"Resident Evil",null,[],1996,["PlayStation"])};
Check(fixture[0].Background == null, "Catalog records without dimensions retain the existing selection path");
Check(IgdbRanking.Order(fixture,["Resident Evil 2"],"PlayStation",1998).First().Id==1,"Original");
Check(IgdbRanking.Order(fixture,["Resident Evil 2"],"PC (Microsoft Windows)",2019).First().Id==2,"Remake");
Check(!IgdbRanking.Unambiguous(fixture[0],fixture,["Resident Evil 2"],"",0),"Ambiguous releases require individual review");
Check(!IgdbRanking.Unambiguous(fixture[0],fixture,["Resident"],"PlayStation",1998),"A fuzzy title cannot be batch-confirmed");
Check(IgdbRanking.Unambiguous(fixture[1],fixture,["Resident Evil 2"],"PC (Microsoft Windows)",2019),"Distinguished edition");
Check(IgdbRanking.Match(fixture,"Resident Evil 2","") == null, "Homonyms need review");
Check(IgdbRanking.Match(fixture,"Resident Evil 2 (1998)","")?.Id == 1, "Explicit year");
Check(IgdbRanking.Match(fixture,"Resident Evil 2","Nintendo Switch") == null, "Incompatible platform");
Check(IgdbRanking.Match(fixture,"Resident Evil 2","PlayStation")?.Id == 1, "Unique compatible release");
Check(IgdbRanking.Match(fixture,"Resident","") == null && IgdbRanking.Match([],"Missing","") == null, "No automatic partial matches");
Check(IgdbRanking.Match(fixture,"Resident Evil 2","",99) == null, "Never replace confirmed ID");
Check(IgdbRanking.Match([new(25877,"Pokémon: Let's Go, Pikachu!",null,[])],"Pokemon Lets Go Pikachu","Nintendo Switch")?.Id == 25877 &&
    IgdbRanking.Match([new(138227,"Super Mario 3D World + Bowser’s Fury",null,[])],"Super Mario 3D World Bowsers Fury","Nintendo Switch")?.Id == 138227,
    "ROM punctuation and accents");
var guitarHero = new[] {
    new IgdbGame(85864,"Guitar Hero III Mobile",null,[],2007,["Legacy Mobile Device"]),
    new IgdbGame(2671,"Guitar Hero III: Legends of Rock",null,[],2007,
        ["PlayStation 3","Wii","PC (Microsoft Windows)","Mac","Xbox 360","PlayStation 2"]) { RatingCount = 402 },
    new IgdbGame(265027,"Guitar Hero III Mobile: Song Pack 1",null,[],0,["Legacy Mobile Device"])};
Check(IgdbRanking.Order(guitarHero,["Guitar Hero III"],"",0).First().Id==2671,
    "The main game must outrank a mobile version with the same prefix");
Check(IgdbRanking.Order(guitarHero,["Guitar Hero III"],"PC (Microsoft Windows)",0).First().Id==2671,
    "The main game must lead the review on its platform");
List<IgdbGame> Review(IEnumerable<IgdbGame> rows, string original, string query, string platform = "PC (Microsoft Windows)", bool rom = false) =>
    IgdbRanking.Review(rows,[query],[original],original,platform,0,true,rom);
Check(Review(guitarHero,"Guitar Hero III","Guitar Hero III").Single().Id == 2671 &&
    IgdbRanking.Match(guitarHero,"Guitar Hero III","") == null, "A subtitle needs manual review");
Check(Review(guitarHero,"Guitar Hero 3","Guitar Hero III: Legends of Rock").Single().Id == 2671 &&
    IgdbRanking.AlternateNumber("Guitar Hero III") == "Guitar Hero 3", "Numeric sequel in a full-title search");
var legacyRows = new[] { new IgdbGame(420885,"Guitar Hero III: Anubis",null,[]),
    new IgdbGame(2671,"Guitar Hero III: Legends of Rock",null,["cover"]),
    new IgdbGame(417826,"Guitar Hero III: Legends of Rock + Guitar Hero: Aerosmith Dual Pack",null,[]) };
Check(Review(legacyRows,"Guitar Hero III","Guitar Hero III").Select(g=>g.Id).SequenceEqual(new long[] {2671,420885}),
    "Old service response without platforms or ratings");
Check(Review(guitarHero,"Guitar Hero II","Guitar Hero III").Count == 0 &&
    Review(guitarHero,"Guitar Hero","Guitar Hero III").Count == 0 &&
    Review(guitarHero,"Guitar Hero III (2019)","Guitar Hero III").Count == 0 &&
    Review(guitarHero,"Guitar Hero III","Guitar Hero III","Nintendo Switch",true).Count == 0 &&
    Review(guitarHero,"Marvel Rivals","Guitar Hero III").Count == 0, "Typed text cannot substitute a different game");
var yarg = new[] {
    new IgdbGame(191429,"YARG",null,[],2021,["PC (Microsoft Windows)"]),
    new IgdbGame(191430,"YARG 2",null,[],2024,["PC (Microsoft Windows)"])};
Check(Review(yarg,"YARC Launcher","YARG").Count == 0,
    "The strict history guard still rejects a typed title that does not match the record");
Check(IgdbRanking.ReviewFallback(yarg,["YARG"],"PC (Microsoft Windows)",0).First().Id == 191429,
    "An explicit search trusts the typed title over the stored record name");
var platformHint = new[] {
    new IgdbGame(1,"YARG",null,[],2021,["PlayStation 2"]),
    new IgdbGame(2,"YARG",null,[],2021,["PC (Microsoft Windows)"])};
var hinted = IgdbRanking.ReviewFallback(platformHint,["YARG"],"PC (Microsoft Windows)",0);
Check(hinted.First().Id == 2 && hinted.Any(g => g.Id == 1),
    "Platform only orders an explicit search; it never excludes the other results");
var skippedFolder = Path.Combine(root,"Data","users","skip-review");
var skippedLibrary = Path.Combine(skippedFolder,"games.json");
var skippedHistory = Path.Combine(skippedFolder,"game-history.json");
StateStorage.WriteAllText(skippedLibrary, """[{"Id":"launcher","Name":"YARC Launcher","TotalPlaytimeMinutes":75}]""");
GameModel ReadSkipped() => JsonSerializer.Deserialize<GameModel>(StateStorage.ReadEntitySnapshot(skippedLibrary).Entities.Single().Payload)!;
var priorSkip = ReadSkipped();
StateStorage.WriteAllText(skippedHistory,JsonSerializer.Serialize(new[] { new GameHistoryEntry { Id="launcher-history",
    LibraryGameKey=priorSkip.Id,Name=priorSkip.Name,TotalPlaytimeMinutes=75 } }));
LegacyCatalog.Confirm(skippedFolder,[(priorSkip,"",0)],()=>true);
var skipped = ReadSkipped();
Check(!LegacyCatalog.NeedsImportCheck(skipped) && skipped.CatalogReviewDeferred && skipped.IgdbId==0 && skipped.TotalPlaytimeMinutes==75 &&
    JsonSerializer.Deserialize<List<GameHistoryEntry>>(StateStorage.ReadAllText(skippedHistory))!.Single().CatalogReviewDeferred,
    "Unavailable decision persists in the library and its matching history");
try { LegacyCatalog.Confirm(skippedFolder,[(priorSkip,"",2671)],()=>true); throw new Exception("Stale link"); }
catch (InvalidOperationException) { Check(ReadSkipped().CatalogReviewDeferred,"A late match cannot overwrite a dismissal"); }
var importsPath = Path.Combine(root, "Data", "users", "import-local", "games.json");
var imports = new[] { "steamgriddb", "local", "igdb-local", "no-art" }.Select((art,i) => new GameModel {
    Name = "PokéBonk", Path = $"game{i}", ArtworkSource = art, GridImage = art == "no-art" ? "" : $"cover-{i}",
    CatalogLookupHandled = true, TotalPlaytimeMinutes = i * 3, Source = "Windows"
}).ToArray();
StateStorage.WriteAllText(importsPath,JsonSerializer.Serialize(imports));
GameModel[] ReadImports() => StateStorage.ReadEntitySnapshot(importsPath).Entities.Select(e => JsonSerializer.Deserialize<GameModel>(e.Payload)!).ToArray();
var savedImports = ReadImports();
var importFolder = Path.GetDirectoryName(importsPath)!;
var late = new TaskCompletionSource<List<IgdbGame>>(TaskCreationOptions.RunContinuationsAsynchronously);
bool sessionActive = true;
var delayed = LegacyCatalog.IdentifyAsync(importFolder,savedImports[0],"",_ => late.Task,()=>sessionActive);
sessionActive = false;
late.SetResult([new(424141,"PokéBonk",null,[])]);
try { await delayed; throw new Exception("Late import after profile change"); }
catch (OperationCanceledException) { Check(ReadImports().All(g => g.IgdbId==0),"Profile switch during IGDB lookup"); }
var uncertain = await LegacyCatalog.IdentifyAsync(importFolder,savedImports[1],"",
    name => Task.FromResult(new List<IgdbGame>{new(1,name,null,[]),new(2,name,null,[])}),()=>true);
Check(uncertain == null && ReadImports().All(g => g.IgdbId==0),"Ambiguity leaves all IDs untouched");
foreach (var game in savedImports)
{
    Check(LegacyCatalog.NeedsImportCheck(game), "Identity independent of artwork " + game.ArtworkSource);
    var match = await LegacyCatalog.IdentifyAsync(importFolder,game,"PC (Microsoft Windows)",
        name => Task.FromResult(new List<IgdbGame>{new(424141,"PokéBonk",null,[])}),()=>true);
    Check(match?.Id == 424141 && game.IgdbId == match.Id,"Identified with no artwork in the response");
}
var linked = ReadImports();
Check(linked.All(g => !LegacyCatalog.NeedsImportCheck(g) && g.IgdbId == 424141 &&
    savedImports.Any(old => old.Id == g.Id && old.GridImage == g.GridImage && old.ArtworkSource == g.ArtworkSource)),
    "Preserve all art sources and the local key without requiring IGDB artwork");
using (var socialImports = JsonDocument.Parse(Build(linked)))
    Check(socialImports.RootElement.GetProperty("games").GetArrayLength() == 3 &&
        socialImports.RootElement.GetProperty("games").EnumerateArray().All(g=>g.GetProperty("igdb_id").GetInt64()==424141) &&
        socialImports.RootElement.GetProperty("pending_games").GetArrayLength() == 0, "Played imports sent by IGDB independent of art");
Check(!LegacyCatalog.NeedsImportCheck(steam) &&
    !LegacyCatalog.NeedsImportCheck(new GameModel {Id="later",CatalogReviewDeferred=true}), "Respect Steam and deferred identities");
Check(SocialSnapshot.SteamId(new GameModel {LaunchUrl="steam://rungameid/123"})==123 &&
    SocialSnapshot.SteamId(new GameModel {LaunchUrl="steam://run/123",LaunchCommand=@"C:\new.exe"})==0,"Launch target identity");
var exe = Path.Combine(root,"first game.exe");
File.WriteAllBytes(exe, [0]);
var recomp = new GameModel { Id = "recomp", Name = "Original", Path = exe, Source = "local", TotalPlaytimeMinutes = 845 };
recomp.StatisticsTarget = recomp.TargetFingerprint();
recomp.StatisticsDigest = GameExecutable.ContentDigest(recomp);
var localPath = Path.Combine(root, "Data","users","recomp-profile","games.json");
StateStorage.WriteAllText(localPath, JsonSerializer.Serialize(new[] { recomp }));
GameModel ReadRecomp() => JsonSerializer.Deserialize<GameModel>(StateStorage.ReadEntitySnapshot(localPath).Entities.Single().Payload)!;
using (var pendingLocal = JsonDocument.Parse(Build([ReadRecomp()])))
    Check(pendingLocal.RootElement.GetProperty("pending_games")[0].GetProperty("total_playtime_seconds").GetInt64()==50700,
        "An independent local session without Steam or IGDB lost its hours");
LegacyCatalog.Confirm(Path.GetDirectoryName(localPath)!, [(ReadRecomp(),GameExecutable.Stamp(recomp),92345)], () => true);
var localOnly = ReadRecomp();
localOnly.Name = "Título personalizado";
var serializedLocal = Build([localOnly]);
using (var verifiedLocal = JsonDocument.Parse(serializedLocal))
{
    var row = verifiedLocal.RootElement.GetProperty("games").EnumerateArray().Single();
    Check(row.GetProperty("total_playtime_seconds").GetInt64()==50700 && row.GetProperty("igdb_id").GetInt64()==92345 &&
        row.GetProperty("steam_app_id").GetInt32()==0 && row.GetProperty("game_key").GetString()==recomp.Id &&
        !serializedLocal.Contains(recomp.StatisticsDigest) && !serializedLocal.Contains("first game.exe"),
        "A locally identified recomp lost hours or leaked executable data");
}
var target = new GameModel {Path=exe};
var initialStamp = GameExecutable.Stamp(target);
var initialDigest = GameExecutable.ContentDigest(target);
var fileTime = File.GetLastWriteTimeUtc(exe);
File.WriteAllBytes(exe,[1]);
File.SetLastWriteTimeUtc(exe,fileTime);
Check(initialDigest.Length == 64 && initialStamp == GameExecutable.Stamp(target) &&
    initialDigest != GameExecutable.ContentDigest(target),"Replacement with the same file size and timestamp escaped verification");
target.LaunchCommand = "\"" + exe + "\" --fullscreen";
Check(GameExecutable.Target(target)==exe && GameExecutable.Stamp(target)==initialStamp,"Changing arguments keeps the same executable");
File.WriteAllBytes(exe, [0,1]);
Check(initialStamp.Length>0 && GameExecutable.Stamp(target)!=initialStamp,"In-place replacement requests another review");
target.LaunchCommand = "\"" + Path.Combine(root,"replacement.exe") + "\"";
Check(GameExecutable.Target(target)!=exe,"Changing the executable requires review");
foreach(var (status,response,expected) in new[]{
    (HttpStatusCode.OK,"""{"connection":{"display_name":"Perfil"}}""","Perfil"),
    (HttpStatusCode.BadRequest,"""{"code":"invalid_state"}""","expirado"),
    (HttpStatusCode.Gone,"","expirado"),
    (HttpStatusCode.ServiceUnavailable,"unavailable","503")})
{
    using var http=new HttpClient(new FakeHttp(status,response,endpoint,json));
    try { Check(await SocialSnapshot.Send(http,endpoint,json,default)==expected && status==HttpStatusCode.OK,"Response"); }
    catch(InvalidOperationException e) { Check(status!=HttpStatusCode.OK && e.Message.Contains(expected),"Error status"); }
}
using (var retroHttp = new HttpClient(new RetroHttp()))
{
    var retro = new RetroClient(retroHttp, new Uri("https://example.test/"), "session");
    var challenge = await retro.Start("Jogador", default);
    Check(RetroClient.ValidCode(challenge.Code) && !RetroClient.ValidCode(challenge.Code + "\n"), "Código RA");
    await retro.Complete(challenge.Code, default);
    await retro.Sync(default);
    var collection = (await retro.Games(default))!;
    var game = collection.Games.Single();
    Check(game.Unlocked == 1 && game.Hardcore == 1 && game.Achievements[0].GlobalUnlockPercent == 7.01,
        "Raridade preservada sem arredondamento");
    var cache = Path.Combine(root, "Data", "users", owner, "retro-achievements.json");
    StateStorage.WriteAllText(cache, JsonSerializer.Serialize(new RetroCache("social", "https://example.test/",collection)));
    Check(!File.Exists(cache) && JsonSerializer.Deserialize<RetroCache>(StateStorage.ReadAllText(cache))!
        .Collection.Validate().Games.Single().Achievements.Length == 2, "Cache SQLite do perfil");
    var localRetroPath = Path.Combine(libraryFolder, "retro-local.json");
    var revision = StateStorage.GetRevision(localRetroPath);
    var localRetroLink = new RetroLocalLink("protected-fixture", collection with { Syncing = true, PendingGameIds = [8, 17] });
    StateStorage.WriteBatchIfRevision(new Dictionary<string,string?> { [localRetroPath] = JsonSerializer.Serialize(localRetroLink), [localRetroPath+".bak"] = null },
        new Dictionary<string,long> { [localRetroPath] = revision });
    Check(!File.Exists(localRetroPath) && JsonSerializer.Deserialize<RetroLocalLink>(StateStorage.ReadAllText(localRetroPath))!
        .Collection.Validate().PendingGameIds is [8, 17], "Retomada do lote local pelo SQLite");
    try
    {
        StateStorage.WriteBatchIfRevision(new Dictionary<string,string?> { [localRetroPath] = null },
            new Dictionary<string,long> { [localRetroPath] = revision });
        throw new Exception("Alteração tardia aceita");
    }
    catch (StorageConflictException) { Check(StateStorage.Exists(localRetroPath), "Vínculo preservado em conflito de revisão"); }
    StateStorage.WriteBatchIfRevision(new Dictionary<string,string?> { [localRetroPath] = null, [localRetroPath+".bak"] = null },
        new Dictionary<string,long> { [localRetroPath] = StateStorage.GetRevision(localRetroPath) });
    Check(!StateStorage.Exists(localRetroPath) && !StateStorage.Exists(localRetroPath+".bak") && StateStorage.Exists(cache),
        "Desvínculo local isolado da coleção Social");
    foreach (var invalid in new[] { game with { Total = 0 }, game with { Unlocked = 2 },
        game with { Achievements = [game.Achievements[0],game.Achievements[0]] } })
    {
        try { (collection with { Games = [invalid] }).Validate(); throw new Exception("Conjunto inválido aceito"); }
        catch (InvalidDataException) { checks++; }
    }
    await retro.Disconnect(default);
    Check(await retro.Games(default) == null,"Desvínculo RA");
}
RetroArtworkTests.Run(libraryFolder, Check);
await RetroLocalTests.Run();
Console.WriteLine($"{checks} verificações do Doorpi Social e testes do cliente local passaram.");

sealed class RetroHttp : HttpMessageHandler
{
    private bool linked;
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
    {
        if (request.Headers.Authorization?.ToString() != "Bearer session") throw new Exception("Sessão RA");
        var body = request.Content == null ? "" : await request.Content.ReadAsStringAsync(token);
        var result = new HttpResponseMessage(HttpStatusCode.OK);
        switch (request.Method.Method + " " + request.RequestUri!.PathAndQuery)
        {
            case "POST /v1/connections/retroachievements/start" when body == """{"username":"Jogador"}""":
                result.Content = JsonContent.Create(new {username="Jogador",code="DP-ABCD-1234",expires_at=DateTimeOffset.UtcNow.AddMinutes(10)});
                break;
            case "POST /v1/connections/retroachievements/complete" when body == """{"code":"DP-ABCD-1234"}""":
                linked = true;
                break;
            case "POST /v1/me/connections/retroachievements/sync" when linked: break;
            case "GET /v1/connections/retroachievements/games" when linked:
                result.Content = new StringContent("""
                  {"connection":{"id":"id","display_name":"Jogador"},"games":[{"id":3,"console_id":1,"console":"Console",
                  "title":"Jogo","total":2,"unlocked":1,"hardcore":1,"updated_at":"2026-12-13T10:10:10Z","achievements":[
                  {"id":1,"title":"Início","unlocked":true,"hardcore":true,"unlocked_at":1700000000,"global_unlock_percent":7.01},
                  {"id":2,"title":"Final","unlocked":false,"global_unlock_percent":null}]}]}
                  """);
                break;
            case "DELETE /v1/me/connections/retroachievements":
                linked = false;
                result.StatusCode = HttpStatusCode.NoContent;
                break;
            case "GET /v1/connections/retroachievements/games":
                result.StatusCode = HttpStatusCode.NotFound;
                result.Content = JsonContent.Create(new {code="connection_not_found"});
                break;
            default: throw new Exception("Contrato RetroAchievements inesperado");
        }
        return result;
    }
}

sealed class FakeHttp(HttpStatusCode status,string response,Uri endpoint,string json) : HttpMessageHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
    {
        if(request.Method!=HttpMethod.Post || request.RequestUri!=endpoint || request.Content?.Headers.ContentType?.MediaType!="application/json" ||
            await request.Content.ReadAsStringAsync(token)!=json) throw new Exception("Wrong request");
        return new HttpResponseMessage(status){Content=new StringContent(response)};
    }
}

sealed class LoginHttp(Uri api, bool allowed) : HttpMessageHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
    {
        if (request.RequestUri==new Uri(api,"v1/auth/login"))
        {
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));
            if (request.Method!=HttpMethod.Post || request.Headers.Authorization!=null || body.RootElement.GetProperty("email").GetString()!="profile@example.test")
                throw new Exception("Invalid login request");
            return new HttpResponseMessage(allowed ? HttpStatusCode.OK : HttpStatusCode.Unauthorized)
                { Content = new StringContent("""{"access_token":"fixture-token"}""") };
        }
        if (!allowed || request.RequestUri!=new Uri(api,"v1/connections/doorpi/start") || request.Method!=HttpMethod.Post ||
            request.Headers.Authorization?.ToString()!="Bearer fixture-token" || request.Content!=null)
            throw new Exception("Invalid link request");
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"code":"00123456"}""") };
    }
}
