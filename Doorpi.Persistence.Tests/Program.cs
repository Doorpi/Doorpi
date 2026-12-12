using Doorpi;
using Doorpi.Storage;
using System.Text.Json;

string root = Path.Combine(AppContext.BaseDirectory, "test-data", Guid.NewGuid().ToString("N"), "Doorpi");
StateStorage.Initialize(root);
var app = new MainWindow(root);
int checks = 0;
void Check(bool condition, string description) { if (!condition) throw new Exception(description); checks++; }
void Reject<T>(Action action, string description) where T : Exception
{ try { action(); } catch (T) { checks++; return; } throw new Exception(description); }

app.SelectUser("alice");
app.Save(new() { new() { Name = "Original", Path = "original.exe", TotalPlaytimeMinutes = 5 } });
var download = app.Load();
var edit = app.Load();
edit.Add(new() { Name = "New", Path = "new.exe" });
app.Save(edit);
long historyBeforeConflict = StateStorage.GetRevision(app.HistoryPath);
download[0].Name = "Stale rename";
Reject<StorageConflictException>(() => app.Save(download), "A stale whole-library snapshot overwrote an acknowledged edit.");
Check(app.Load().Any(game => game.Name == "New"), "Concurrent item was lost.");
Check(StateStorage.GetRevision(app.HistoryPath) == historyBeforeConflict, "A failed library commit partly updated history.");

var alice = app.Load();
app.SelectUser("bob");
app.Save(new() { new() { Name = "Bob", Path = "bob.exe" } });
Reject<OperationCanceledException>(() => app.Save(alice), "Alice's delayed snapshot wrote into Bob.");
Check(app.Load().Single().Name == "Bob", "Bob's library changed after rejected cross-owner commit.");

app.SelectUser("alice");
var history = app.History();
history[0].TotalPlaytimeMinutes = 12;
app.SelectUser("bob");
app.SaveHistory(history);
Check(app.History().Count == 0, "A captured Alice history wrote into Bob's current path.");
app.SelectUser("alice");
Check(app.History().Single().TotalPlaytimeMinutes == 12, "Captured history did not retain its explicit owner.");

var art = app.Load();
var unrelatedBefore = StateStorage.ReadEntities(app.GamesPath).Single(row => JsonSerializer.Deserialize<GameModel>(row.Payload)!.Name == "New");
long historyBeforeArt = StateStorage.GetRevision(app.HistoryPath);
art[0].GridImage = "https://example.invalid/new-cover.png";
app.SaveArt(art, art[0]);
Check(app.Load()[0].GridImage.EndsWith("new-cover.png"), "Artwork patch was not committed.");
Check(StateStorage.GetRevision(app.HistoryPath) == historyBeforeArt, "Artwork patch unnecessarily rewrote play history.");
Check(StateStorage.ReadEntities(app.GamesPath).Single(row => row.Id == unrelatedBefore.Id).Payload == unrelatedBefore.Payload,
    "Artwork patch rewrote an unrelated entity.");
var laterEdit = app.Load(); laterEdit.Add(new() { Name = "Later", Path = "later.exe" }); app.Save(laterEdit);
Reject<StorageConflictException>(() => app.Save(art), "Artwork snapshot adopted another writer's revision.");

var related = app.Load();
string config = Path.Combine(root, "Data", "users", "alice", "emulators.json");
StateStorage.WriteAllText(config, "[]");
long oldConfigurationRevision = StateStorage.GetRevision(config);
StateStorage.WriteAllText(config, "[{\"Id\":\"emu\",\"Name\":\"New configuration\"}]");
long beforeRelated = StateStorage.GetRevision(app.GamesPath);
Reject<StorageConflictException>(() => app.SaveRelated(related, config, "[]", oldConfigurationRevision),
    "A stale related configuration was accepted.");
Check(StateStorage.GetRevision(app.GamesPath) == beforeRelated, "Related configuration conflict changed the library.");
Check(StateStorage.ReadAllText(config).Contains("New configuration"), "Configuration conflict lost acknowledged data.");
Check(StateStorage.CheckIntegrity() == "ok", "Consumer operations violated SQLite integrity.");
var catalog = app.Catalog();
catalog.SteamApps.Add(new() { Name = "Only Alice's PC", Path = "D:/alice/game.exe" });
catalog.SteamFingerprint.Add("fingerprint");
catalog.AutoAddSuppressions.Add(new() { Key = "suppressed" });
app.SaveCatalog(catalog);
var loadedCatalog = app.Catalog();
Check(loadedCatalog.SteamApps.Single().Path == "D:/alice/game.exe", "Production catalog reader lost executable path.");
Check(loadedCatalog.SteamFingerprint.Contains("fingerprint") && loadedCatalog.AutoAddSuppressions.Single().Key == "suppressed", "Catalog migration lost fingerprints or suppressions.");
var staleCatalog = app.Catalog();
loadedCatalog.SteamApps[0].Name = "Updated"; app.SaveCatalog(loadedCatalog);
Reject<StorageConflictException>(() => app.SaveCatalog(staleCatalog), "Stale scan overwrote a newer catalog.");
app.SelectUser("bob");
Reject<OperationCanceledException>(() => app.SaveCatalog(loadedCatalog), "Alice's delayed catalog wrote into Bob.");
Check(app.Catalog().SteamApps.Count == 0, "Machine catalog leaked between profile scopes.");
app.SelectUser("alice");
app.CheckpointHistory();
Check(app.HistoryCheckpointCurrent(), "A fresh history checkpoint did not match its committed revisions.");
long reconciledHistory = StateStorage.GetRevision(app.HistoryPath);
app.CheckpointHistory();
Check(StateStorage.GetRevision(app.HistoryPath) == reconciledHistory, "Rechecking an unchanged library invalidated the verified profile history.");
app.SaveHistory(app.History());
Check(!app.HistoryCheckpointCurrent(), "An independent history write failed to invalidate reconciliation.");
app.CheckpointHistory();
StateStorage.WriteAllText(Path.Combine(Path.GetDirectoryName(app.GamesPath)!, "local-steam-catalogs.json"), "{}");
Check(!app.HistoryCheckpointCurrent(), "A Steam catalog update failed to invalidate the history checkpoint.");
app.SelectUser("unconfirmed-owner");
app.Save(new() {
    new() { Id = "played", Name = "Shared name", Path = "first.exe", TotalPlaytimeMinutes = 42 },
    new() { Id = "unplayed", Name = "Shared name", Path = "second.exe" }
});
Check(app.Load().Single(g => g.Id == "unplayed").TotalPlaytimeMinutes == 0, "A new homonym must not inherit hours before confirmation.");
app.SelectUser("catalog-owner");
app.Save(new() {
    new() { Id = "local-original", Name = "Same title", Path = "original.exe", IgdbId = 101, TotalPlaytimeMinutes = 70 },
    new() { Id = "local-remake", Name = "Same title", Path = "remake.exe", IgdbId = 202, TotalPlaytimeMinutes = 5 }
});
app.Save(app.Load());
Check(app.History().Count == 2 && app.Load().Single(g => g.IgdbId == 202).TotalPlaytimeMinutes == 5,
    "Same display name must not merge playtime across confirmed catalog IDs.");
var corrected = app.Load();
string originalHistoryId = app.History().Single(h => h.IgdbId == 101).Id;
corrected.Single(g => g.Id == "local-original").IgdbId = 303;
app.Save(corrected);
Check(app.History().Count == 2 && app.History().Single(h => h.IgdbId == 303).TotalPlaytimeMinutes == 70,
    "A corrected catalog identity must retain its own local history.");
app.Save(app.Load());
Check(app.History().Single(h => h.IgdbId == 303).Id == originalHistoryId &&
    app.History().Single(h => h.IgdbId == 202).TotalPlaytimeMinutes == 5,
    "Reconciliation must preserve the corrected history key and the homonym's time.");
var split = app.Load();
split.Single(g => g.Id == "local-original").IgdbId = 404;
split.Add(new() { Id = "other", Name = "Same title", Path = "other.exe", IgdbId = 303 });
app.Save(split);
Check(app.History().Single(h => h.IgdbId == 303).Id == originalHistoryId,
    "A catalog ID still present in the library cannot lose its history to a reassignment.");
app.SelectUser("rom-icons");
app.Save(new() { new() { Name = "ROM", Path = "game.nsp", RomPath = "game.nsp", EmulatorId = "eden",
    Source = "emulator", IconBase64 = "generic", LogoImage = "manual.png", IgdbId = 991, TotalPlaytimeMinutes = 14 } });
var roms = app.Load();
Check(roms.Single().DisplayIcon == "" && app.History().Single().IconBase64 == "",
    "Older shell icons must not reach the Home or history.");
roms.Single().EmulatorIconKey = "verified";
roms.Single().IconBase64 = "game-icon";
app.Save(roms);
app.SelectUser("alice");
app.SelectUser("rom-icons");
Check(app.Load().Single().DisplayIcon == "game-icon" && app.History().Single().IconBase64 == "game-icon",
    "Verified emulator icon survives a profile switch and SQLite reload.");
var withoutIcon = app.Load();
withoutIcon.Single().EmulatorIconKey = null;
withoutIcon.Single().IconBase64 = "";
app.Save(withoutIcon);
Check(app.Load().Single() is { DisplayIcon: "", IgdbId: 991, LogoImage: "manual.png", TotalPlaytimeMinutes: 14 } &&
    app.History().Single().IconBase64 == "", "Removing an unavailable icon preserves art, ID and time.");
Console.WriteLine($"PASS: {checks} checks of production library/history consumers; WPF and network boundaries are stubbed.");

namespace Doorpi
{
    // Only host context and the notification/network boundary are substituted.
    // Persistence consumers and snapshot ownership logic compile directly from production source.
    public partial class MainWindow
    {
        private readonly string dataFolder;
        private string currentUserId = "";
        private string gamesFile = "";
        private readonly object _gamesFileLock = new();
        private readonly object _gameHistoryFileLock = new();
        private static readonly JsonSerializerOptions IndentedJsonOptions = new() { WriteIndented = true };
        public MainWindow(string root) { dataFolder = Path.Combine(root, "Data"); }
        public string GamesPath => gamesFile;
        public string HistoryPath => Path.Combine(dataFolder, "users", currentUserId, "game-history.json");
        public void SelectUser(string id) { currentUserId = id; gamesFile = Path.Combine(dataFolder, "users", id, "games.json"); }
        public AppCacheModel Catalog() => LoadVersionedAppCache(Path.Combine(dataFolder, "users", currentUserId, "appcache.json"), currentUserId);
        public void SaveCatalog(AppCacheModel cache) => SaveVersionedAppCache(cache);
        public List<GameModel> Load() => LoadGames();
        public void Save(List<GameModel> games) => SaveGames(games);
        public void CheckpointHistory() => SaveGames(LoadGames(), recordHistoryCheckpoint: true);
        public bool HistoryCheckpointCurrent()
        {
            string directory = Path.GetDirectoryName(GamesPath)!;
            return JsonSerializer.Deserialize<HistoryReconciliation>(StateStorage.ReadAllText(
                Path.Combine(directory, "game-history-reconciliation.json"))) == CaptureHistoryReconciliation(directory);
        }
        public List<GameHistoryEntry> History() => LoadGameHistory();
        public void SaveHistory(List<GameHistoryEntry> history) => SaveGameHistory(history);
        public void SaveArt(List<GameModel> games, GameModel item) => SaveGameArtwork(games, item);
        public void SaveRelated(List<GameModel> games, string path, string content, long revision)
            => SaveGames(games, new Dictionary<string, string?> { [path] = content }, new Dictionary<string, long> { [path] = revision });
        private static bool IsRemoteArtworkUrl(string value) => Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https";
        private void ScheduleProfileSync(string profileId) { }
        private static Dictionary<int, Steam.SteamGameData>? ReadProfileCatalogs(string directory) => null;
    }
}
