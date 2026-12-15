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
Check(app.History().Count == 2 &&
    app.History().Single(h => h.IgdbId == 101) is { TotalPlaytimeMinutes: 70, LibraryGameKey: "" } &&
    app.Load().Single(g => g.Id == "local-original").TotalPlaytimeMinutes == 0,
    "Changing a confirmed IGDB identity must preserve the old record and start from zero.");
app.Save(app.Load());
Check(app.History().Single(h => h.IgdbId == 101).Id == originalHistoryId &&
    app.History().Single(h => h.IgdbId == 202).TotalPlaytimeMinutes == 5 &&
    app.History().All(h => h.IgdbId != 303),
    "A changed IGDB identity cannot inherit the previous record without new playtime.");
var changedIdentity = app.Load();
changedIdentity.Single(g => g.Id == "local-original").TotalPlaytimeMinutes = 7;
changedIdentity.Single(g => g.Id == "local-original").LastPlayed = new DateTime(2025, 12, 6, 12, 0, 0);
app.Save(changedIdentity);
Check(app.History().Single(h => h.IgdbId == 303).TotalPlaytimeMinutes == 7 &&
    app.History().Single(h => h.IgdbId == 101).TotalPlaytimeMinutes == 70,
    "The new IGDB identity must have its own record.");
var split = app.Load();
split.Single(g => g.Id == "local-original").IgdbId = 404;
split.Add(new() { Id = "other", Name = "Same title", Path = "other.exe", IgdbId = 303 });
app.Save(split);
Check(app.History().Single(h => h.IgdbId == 303).LibraryGameKey == "other" &&
    app.History().Single(h => h.IgdbId == 101).Id == originalHistoryId &&
    app.Load().Single(g => g.Id == "local-original").TotalPlaytimeMinutes == 0,
    "Reassigning a catalog ID cannot transfer its record to another local item.");

// Regressão do Supermarket Simulator: o histórico legado tem SteamAppId, mas o
// item local perdeu LocalSteamAppId. Reconciliar apenas pelo ID local criava uma
// entrada nova a cada gravação e o sync somava todas elas.
app.SelectUser("legacy-steam-history");
app.SaveHistory(new()
{
    new() { Id = "legacy-steam-entry", Name = "Supermarket Simulator", SteamAppId = 2670630,
        TotalPlaytimeMinutes = 492, LastPlayed = new DateTime(2025, 12, 4, 18, 0, 0) }
});
app.Save(new()
{
    new() { Id = "entity-library", Name = "Supermarket Simulator", Path = "supermarket.exe",
        TotalPlaytimeMinutes = 492, LastPlayed = new DateTime(2025, 12, 4, 18, 0, 0) }
});
Check(app.History().Count == 1 && app.History().Single().LibraryGameKey == "entity-library",
    "A legacy Steam history entry lost its library key and was duplicated on save.");
Check(app.History().Single().TotalPlaytimeMinutes == 492,
    "A legacy Steam history entry changed playtime during reconciliation.");
app.Save(app.Load());
app.Save(app.Load());
Check(app.History().Count == 1 && app.History().Single().TotalPlaytimeMinutes == 492,
    "Repeated library saves inflated or duplicated legacy Steam playtime.");

app.SelectUser("deleted-steam-name");
app.SaveHistory(new()
{
    new() { Id = "deleted-steam-entry", Name = "Marvel Rivals", SteamAppId = 111,
        LibraryGameKey = "deleted-item", TotalPlaytimeMinutes = 10000 }
});
app.Save(new() { new() { Id = "new-homonym", Name = "Marvel Rivals", Path = "zelda.exe" } });
Check(app.Load().Single().TotalPlaytimeMinutes == 0 &&
    app.History().Single() is { LibraryGameKey: "deleted-item", SteamAppId: 111, TotalPlaytimeMinutes: 10000 },
    "A new homonym inherited a deleted game's confirmed Steam history.");

app.SelectUser("legacy-steam-confirmed");
app.SaveHistory(new()
{
    new() { Id = "confirmed-entry", Name = "Supermarket Simulator", SteamAppId = 2670630,
        IgdbId = 274920, TotalPlaytimeMinutes = 492, LastPlayed = new DateTime(2025, 12, 4, 18, 0, 0) }
});
app.Save(new()
{
    new() { Id = "confirmed-library", Name = "Supermarket Simulator", IgdbId = 274920, Path = "supermarket.exe",
        TotalPlaytimeMinutes = 492, LastPlayed = new DateTime(2025, 12, 4, 18, 0, 0) }
});
Check(app.History().Count == 1 && app.History().Single().LibraryGameKey == "confirmed-library" &&
    app.History().Single().TotalPlaytimeMinutes == 492,
    "An IGDB-confirmed game did not reuse its legacy Steam history entry.");
Check(app.Load().Single().LocalSteamAppId == 2670630,
    "A legacy Steam identity in history was not restored to the local item.");
app.Save(app.Load());
Check(app.History().Count == 1 && app.History().Single().TotalPlaytimeMinutes == 492,
    "An IGDB-confirmed game duplicated its history after a second save.");

app.SelectUser("rename-confirmed");
app.SaveHistory(new()
{
    new() { Id = "rename-entry", Name = "Supermarket Simulator", SteamAppId = 2670630,
        IgdbId = 274920, LibraryGameKey = "rename-library", TotalPlaytimeMinutes = 492,
        LastPlayed = new DateTime(2025, 12, 4, 18, 0, 0) }
});
app.Save(new()
{
    new() { Id = "rename-library", Name = "Supermarket Simulator", IgdbId = 274920, Path = "supermarket.exe",
        TotalPlaytimeMinutes = 492, LastPlayed = new DateTime(2025, 12, 4, 18, 0, 0) }
});
var renameGame = app.Load().Single();
renameGame.Name = "Supermarket Simulator Renamed";
app.Rename(renameGame, "Supermarket Simulator");
app.Save([renameGame]);
Check(app.History().Count == 1 && app.History().Single() is
    { Name: "Supermarket Simulator Renamed", TotalPlaytimeMinutes: 492, SteamAppId: 2670630,
      IgdbId: 274920, LibraryGameKey: "rename-library" },
    "Renaming an IGDB-confirmed game split or erased its legacy Steam history.");
app.Save([renameGame]);
Check(app.History().Count == 1 && app.History().Single().TotalPlaytimeMinutes == 492,
    "A renamed game duplicated its history after a second save.");

app.SelectUser("identity-change-igdb");
app.SaveHistory(new()
{
    new() { Id = "identity-old", Name = "Marvel Rivals", IgdbId = 111, LibraryGameKey = "identity-item",
        TotalPlaytimeMinutes = 10000, LastPlayed = new DateTime(2025, 12, 4, 18, 0, 0) }
});
app.Save(new()
{
    new() { Id = "identity-item", Name = "Marvel Rivals", IgdbId = 111, Path = "marvel.exe",
        TotalPlaytimeMinutes = 10000, LastPlayed = new DateTime(2025, 12, 4, 18, 0, 0) }
});
var identity = app.Load().Single();
identity.IgdbId = 222;
identity.Name = "Zelda";
app.Save([identity]);
Check(app.Load().Single().TotalPlaytimeMinutes == 0,
    "A changed IGDB identity inherited the previous game's playtime.");
Check(app.History().Single() is { IgdbId: 111, TotalPlaytimeMinutes: 10000, LibraryGameKey: "" },
    "The old IGDB record was rewritten or lost when the identity changed.");
identity = app.Load().Single();
identity.TotalPlaytimeMinutes = 5;
identity.LastPlayed = new DateTime(2025, 12, 6, 12, 0, 0);
app.Save([identity]);
Check(app.History().Count == 2 &&
    app.History().Single(h => h.IgdbId == 222).TotalPlaytimeMinutes == 5 &&
    app.History().Single(h => h.IgdbId == 111).TotalPlaytimeMinutes == 10000,
    "The new IGDB identity did not start its own record.");
identity = app.Load().Single();
identity.IgdbId = 111;
app.Save([identity]);
Check(app.Load().Single().TotalPlaytimeMinutes == 10000 &&
    app.History().Single(h => h.IgdbId == 111).LibraryGameKey == "identity-item" &&
    app.History().Single(h => h.IgdbId == 222).TotalPlaytimeMinutes == 5,
    "Switching back did not restore each IGDB record independently.");

app.SelectUser("identity-change-steam");
app.SaveHistory(new()
{
    new() { Id = "steam-old", Name = "Marvel Rivals", SteamAppId = 111, LibraryGameKey = "steam-item",
        TotalPlaytimeMinutes = 10000, LastPlayed = new DateTime(2025, 12, 4, 18, 0, 0) }
});
app.Save(new()
{
    new() { Id = "steam-item", Name = "Marvel Rivals", LocalSteamAppId = 111, Path = "marvel.exe",
        TotalPlaytimeMinutes = 10000, LastPlayed = new DateTime(2025, 12, 4, 18, 0, 0) }
});
var steamIdentity = app.Load().Single();
steamIdentity.LocalSteamAppId = 222;
steamIdentity.Name = "Zelda";
app.Save([steamIdentity]);
Check(app.Load().Single().TotalPlaytimeMinutes == 0,
    "A changed Steam identity inherited the previous game's playtime.");
Check(app.History().Single() is { SteamAppId: 111, TotalPlaytimeMinutes: 10000, LibraryGameKey: "" },
    "The old Steam record was rewritten or lost when the identity changed.");
steamIdentity = app.Load().Single();
steamIdentity.TotalPlaytimeMinutes = 5;
steamIdentity.LastPlayed = new DateTime(2025, 12, 6, 12, 0, 0);
app.Save([steamIdentity]);
Check(app.History().Count == 2 &&
    app.History().Single(h => h.SteamAppId == 222).TotalPlaytimeMinutes == 5 &&
    app.History().Single(h => h.SteamAppId == 111).TotalPlaytimeMinutes == 10000,
    "The new Steam identity did not start its own record.");
steamIdentity = app.Load().Single();
steamIdentity.LocalSteamAppId = 111;
app.Save([steamIdentity]);
Check(app.Load().Single().TotalPlaytimeMinutes == 10000 &&
    app.History().Single(h => h.SteamAppId == 111).LibraryGameKey == "steam-item" &&
    app.History().Single(h => h.SteamAppId == 222).TotalPlaytimeMinutes == 5,
    "Switching back did not restore each Steam record independently.");

app.SelectUser("dual-identity-merge");
app.SaveHistory(new()
{
    new() { Id = "dual-steam", Name = "Supermarket Simulator", SteamAppId = 2670630,
        LibraryGameKey = "dual-item", TotalPlaytimeMinutes = 492,
        LastPlayed = new DateTime(2025, 12, 4, 18, 0, 0) },
    new() { Id = "dual-igdb", Name = "Supermarket Simulator", IgdbId = 274920,
        LibraryGameKey = "dual-item", TotalPlaytimeMinutes = 300,
        LastPlayed = new DateTime(2025, 12, 4, 18, 0, 0) }
});
app.Save(new()
{
    new() { Id = "dual-item", Name = "Supermarket Simulator", IgdbId = 274920,
        Path = "supermarket.exe", TotalPlaytimeMinutes = 492,
        LastPlayed = new DateTime(2025, 12, 4, 18, 0, 0) }
});
Check(app.History().Count == 1 &&
    app.History().Single() is { SteamAppId: 2670630, IgdbId: 274920, TotalPlaytimeMinutes: 492,
        LibraryGameKey: "dual-item" },
    "Compatible Steam and IGDB records were not unified into one identity.");
Check(app.Load().Single() is { LocalSteamAppId: 2670630, IgdbId: 274920, TotalPlaytimeMinutes: 492 },
    "A unified identity did not restore both IDs to the local item.");

app.SelectUser("identity-steam-to-igdb");
app.SaveHistory(new()
{
    new() { Id = "s2i-old", Name = "Marvel Rivals", SteamAppId = 111, LibraryGameKey = "s2i-item",
        TotalPlaytimeMinutes = 10000, LastPlayed = new DateTime(2025, 12, 4, 18, 0, 0) }
});
app.Save(new()
{
    new() { Id = "s2i-item", Name = "Marvel Rivals", LocalSteamAppId = 111, Path = "marvel.exe",
        TotalPlaytimeMinutes = 10000, LastPlayed = new DateTime(2025, 12, 4, 18, 0, 0) }
});
var steamToIgdb = app.Load().Single();
steamToIgdb.LocalSteamAppId = 0;
steamToIgdb.IgdbId = 222;
steamToIgdb.Name = "Zelda";
app.Save([steamToIgdb]);
Check(app.Load().Single().TotalPlaytimeMinutes == 0,
    "Changing Steam to IGDB inherited the previous game's playtime.");
Check(app.History().Single() is { SteamAppId: 111, TotalPlaytimeMinutes: 10000, LibraryGameKey: "" },
    "The old Steam record was reattached after changing to IGDB.");
steamToIgdb = app.Load().Single();
steamToIgdb.TotalPlaytimeMinutes = 3;
steamToIgdb.LastPlayed = new DateTime(2025, 12, 7, 12, 0, 0);
app.Save([steamToIgdb]);
Check(app.History().Count == 2 &&
    app.History().Single(h => h.IgdbId == 222).TotalPlaytimeMinutes == 3 &&
    app.History().Single(h => h.SteamAppId == 111).TotalPlaytimeMinutes == 10000,
    "The new IGDB identity received the old Steam hours.");

app.SelectUser("rename-cross-identity");
app.SaveHistory(new()
{
    new() { Id = "cross-marvel", Name = "Marvel Rivals", SteamAppId = 111, LibraryGameKey = "cross-marvel-item",
        TotalPlaytimeMinutes = 10000 },
    new() { Id = "cross-zelda", Name = "Zelda", IgdbId = 222, LibraryGameKey = "cross-zelda-item",
        TotalPlaytimeMinutes = 5 }
});
app.Save(new()
{
    new() { Id = "cross-marvel-item", Name = "Marvel Rivals", LocalSteamAppId = 111, TotalPlaytimeMinutes = 10000 },
    new() { Id = "cross-zelda-item", Name = "Zelda", IgdbId = 222, TotalPlaytimeMinutes = 5 }
});
var crossLibrary = app.Load();
var crossZelda = crossLibrary.Single(game => game.Id == "cross-zelda-item");
crossZelda.Name = "Marvel Rivals";
app.Rename(crossZelda, "Zelda");
app.Save(crossLibrary);
Check(app.History().Single(h => h.SteamAppId == 111).TotalPlaytimeMinutes == 10000 &&
    app.History().Single(h => h.IgdbId == 222) is { TotalPlaytimeMinutes: 5, Name: "Marvel Rivals", LibraryGameKey: "cross-zelda-item" },
    "Renaming a confirmed game absorbed another identity's history.");

app.SelectUser("rename-without-identity");
app.SaveHistory(new()
{
    new() { Id = "orphan-marvel", Name = "Marvel Rivals", SteamAppId = 111, TotalPlaytimeMinutes = 10000 }
});
app.Save(new() { new() { Id = "unknown-item", Name = "Zelda", Path = "zelda.exe", TotalPlaytimeMinutes = 5 } });
var unknown = app.Load().Single();
unknown.Name = "Marvel Rivals";
app.Rename(unknown, "Zelda");
app.Save([unknown]);
Check(app.History().Single(h => h.SteamAppId == 111).TotalPlaytimeMinutes == 10000 &&
    app.Load().Single().TotalPlaytimeMinutes == 5,
    "An unidentified game stole a confirmed game's hours by renaming.");

app.SelectUser("restore-history-identity");
app.SaveHistory(new()
{
    new() { Id = "restore-entry", Name = "Marvel Rivals", IgdbId = 111, LibraryGameKey = "restore-item",
        TotalPlaytimeMinutes = 42 }
});
app.Save(new() { new() { Id = "restore-item", Name = "Marvel Rivals", Path = "marvel.exe" } });
Check(app.Load().Single() is { IgdbId: 111, TotalPlaytimeMinutes: 42 },
    "A confirmed history identity was not restored to the local item.");

app.SelectUser("duplicate-library-rows");
app.Save(new()
{
    new() { Id = "duplicate-a", Name = "Shared Steam title", LocalSteamAppId = 99001,
        TotalPlaytimeMinutes = 100, LastPlayed = new DateTime(2025, 12, 5, 12, 0, 0) },
    new() { Id = "duplicate-b", Name = "Shared Steam title", LocalSteamAppId = 99001,
        TotalPlaytimeMinutes = 100, LastPlayed = new DateTime(2025, 12, 5, 12, 0, 0) }
});
Check(app.History().Single().TotalPlaytimeMinutes == 100,
    "Duplicate library rows of the same game were summed into playtime.");
app.SelectUser("changed-command");
app.Save([new() { Id="game-slot", Path="old.exe", IgdbId=888, Name="Local", TotalPlaytimeMinutes=600000, LastPlayed=new DateTime(2025,10,8) }]);
var changedCommand = app.Load().Single();
changedCommand.LaunchCommand = "other.exe";
changedCommand.Name = "New";
app.Save([changedCommand]);
Check(app.Load().Single() is { TotalPlaytimeMinutes:0, IgdbId:0, StatisticsKey.Length:>0 } &&
    app.History().Single() is { TotalPlaytimeMinutes:600000, IgdbId:888, LibraryGameKey:"" }, "Changing executable must detach the old record");
var cleanSlot = app.Load().Single();
cleanSlot.TotalPlaytimeMinutes=12;
app.Save([cleanSlot]);
app.Save(app.Load());
Check(app.History().Count==2 && app.History().Single(h=>h.LibraryGameKey=="game-slot").TotalPlaytimeMinutes==12,
    "A later save brought back the previous executable's hours");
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

// Regressão das +200h (Spider-Man): o bug de soma em duplicatas multiplicou 6h
// (360 min) para 204h (12240 min) sem avançar o LastPlayed. O reparo único usa
// snapshots salvos, dados oficiais da Steam ou limites físicos do perfil, cria
// backup transacional no SQLite e não se repete nos boots seguintes.
string dataRoot = Path.Combine(root, "Data");
app.SelectUser("spider-man-repair");
var spiderStamp = new DateTime(2026, 12, 10, 21, 15, 0, DateTimeKind.Local);
string spiderDir = Path.Combine(dataRoot, "users", "spider-man-repair");
StateStorage.WriteAllText(
    Path.Combine(spiderDir, "sync-backups", "20261211T010000000Z-before-cloud-apply-abc123", "game-history.json"),
    JsonSerializer.Serialize(new[]
    {
        new GameHistoryEntry { Id = "spidey-old", Name = "Marvel's Spider-Man Remastered", IgdbId = 19565,
            TotalPlaytimeMinutes = 360, LastSessionMinutes = 45, LastPlayed = spiderStamp }
    }));
app.SaveHistory(new()
{
    new() { Id = "spidey-corrupt", Name = "Marvel's Spider-Man Remastered", IgdbId = 19565, LibraryGameKey = "spidey-lib",
        TotalPlaytimeMinutes = 12240, LastSessionMinutes = 45, FirstPlayed = spiderStamp.AddDays(-30), LastPlayed = spiderStamp },
    new() { Id = "legit-200h", Name = "Elden Ring", IgdbId = 119133, LibraryGameKey = "elden-lib",
        TotalPlaytimeMinutes = 12600, LastSessionMinutes = 120, FirstPlayed = spiderStamp.AddDays(-90), LastPlayed = spiderStamp }
});
app.Save(new()
{
    new() { Id = "spidey-lib", Name = "Marvel's Spider-Man Remastered", Path = "Spider-Man.exe", IgdbId = 19565,
        TotalPlaytimeMinutes = 12240, LastSessionMinutes = 45, LastPlayed = spiderStamp },
    new() { Id = "elden-lib", Name = "Elden Ring", Path = "eldenring.exe", IgdbId = 119133,
        TotalPlaytimeMinutes = 12600, LastSessionMinutes = 120, LastPlayed = spiderStamp }
});
var repair1 = PlaytimeCorruptionRepair.RepairProfileOnce(dataRoot, "spider-man-repair");
Check(!repair1.AlreadyCompleted && repair1.Repaired.Count == 1 &&
    repair1.Repaired[0] is { BeforeMinutes: 12240, AfterMinutes: 360 },
    "Snapshot-proven 204h corruption was not restored to 6h.");
Check(app.History().Single(h => h.IgdbId == 19565).TotalPlaytimeMinutes == 360 &&
    app.Load().Single(g => g.Id == "spidey-lib").TotalPlaytimeMinutes == 360,
    "Repaired playtime did not synchronize across history and library.");
Check(app.History().Single(h => h.IgdbId == 119133).TotalPlaytimeMinutes == 12600 &&
    app.Load().Single(g => g.Id == "elden-lib").TotalPlaytimeMinutes == 12600,
    "Legitimate 210h save was altered by the one-time repair.");
Check(StateStorage.EnumerateDocuments(Path.Combine(spiderDir, "sync-backups"), "*")
    .Any(p => p.Contains("before-playtime-repair", StringComparison.OrdinalIgnoreCase)),
    "Playtime repair did not record a transactional rollback snapshot in SQLite.");
var repair2 = PlaytimeCorruptionRepair.RepairProfileOnce(dataRoot, "spider-man-repair");
Check(repair2.AlreadyCompleted && repair2.Repaired.Count == 0,
    "One-time playtime repair must be idempotent on subsequent boots.");

// Reparo manual estritamente redutor (para casos sem backup prévio no disco):
// permite reduzir 210h -> 6h e bloqueia qualquer tentativa de aumentar horas.
bool blockedInflation = false;
try
{
    PlaytimeCorruptionRepair.ReducePlaytimeManual(dataRoot, "spider-man-repair", "spidey-lib", isHistoryEntry: false, newMinutes: 600, () => true);
}
catch (InvalidOperationException) { blockedInflation = true; }
Check(blockedInflation && app.Load().Single(g => g.Id == "spidey-lib").TotalPlaytimeMinutes == 360,
    "Manual playtime repair allowed inflating hours.");
var manualReduction = PlaytimeCorruptionRepair.ReducePlaytimeManual(
    dataRoot, "spider-man-repair", "elden-lib", isHistoryEntry: false, newMinutes: 420, () => true);
Check(manualReduction is { BeforeMinutes: 12600, AfterMinutes: 420 } &&
    app.History().Single(h => h.IgdbId == 119133).TotalPlaytimeMinutes == 420 &&
    app.Load().Single(g => g.Id == "elden-lib").TotalPlaytimeMinutes == 420,
    "Manual reduce-only playtime repair did not update both history and library.");

app.SelectUser("physical-impossibility-repair");
string impossibleDir = Path.Combine(dataRoot, "users", "physical-impossibility-repair");
var createdRecent = DateTime.Now.AddDays(-2);
StateStorage.WriteAllText(Path.Combine(impossibleDir, "user.json"),
    JsonSerializer.Serialize(new { Id = "physical-impossibility-repair", Name = "Brother", DateCreated = createdRecent }));
app.SaveHistory(new()
{
    new() { Id = "impossible-entry", Name = "Spider-Man", TotalPlaytimeMinutes = 12300, LastSessionMinutes = 370,
        FirstPlayed = createdRecent.AddHours(2), LastPlayed = createdRecent.AddHours(30) }
});
var impossibleRepair = PlaytimeCorruptionRepair.RepairProfileOnce(dataRoot, "physical-impossibility-repair");
Check(impossibleRepair.Repaired.Single().AfterMinutes == 370 &&
    app.History().Single().TotalPlaytimeMinutes == 370,
    "Physically impossible 205h non-Steam playtime inside a 2-day profile was not repaired.");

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
        public void Rename(GameModel game, string oldName) => RenameGameHistoryEntry(currentUserId, game, oldName, game.Name);
        public void SaveArt(List<GameModel> games, GameModel item) => SaveGameArtwork(games, item);
        public void SaveRelated(List<GameModel> games, string path, string content, long revision)
            => SaveGames(games, new Dictionary<string, string?> { [path] = content }, new Dictionary<string, long> { [path] = revision });
        private static bool IsRemoteArtworkUrl(string value) => Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https";
        private void ScheduleProfileSync(string profileId) { }
        private static Dictionary<int, Steam.SteamGameData>? ReadProfileCatalogs(string directory) => null;
    }
}
