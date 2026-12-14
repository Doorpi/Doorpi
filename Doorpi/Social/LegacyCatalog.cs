using System.Text.Json;
using System.IO;
using Doorpi.Storage;

namespace Doorpi.Social;

internal static class LegacyCatalog
{
    internal static bool Unidentified(GameModel game) => game.IgdbId <= 0 && SocialSnapshot.SteamId(game) <= 0;

    // A previous cover lookup can set CatalogLookupHandled without identifying the game.
    internal static bool NeedsImportCheck(GameModel game) =>
        !game.CatalogReviewDeferred && game.Id.Length > 0 && Unidentified(game);

    internal static async Task<IgdbGame?> IdentifyAsync(string directory, GameModel game, string platform,
        Func<string, Task<List<IgdbGame>>> search, Func<bool> current)
    {
        if (!current() || SocialSnapshot.SteamId(game) > 0 || game.CatalogReviewDeferred) return null;
        var stamp = GameExecutable.Stamp(game);
        var candidates = await search(game.CatalogTitle).ConfigureAwait(false);
        if (!current()) throw new OperationCanceledException();
        var match = IgdbRanking.Match(candidates, game.CatalogTitle, platform, game.IgdbId);
        if (match == null || game.IgdbId > 0) return match;
        Confirm(directory, [(game, stamp, match.Id)], current);
        game.IgdbId = match.Id;
        game.IgdbExecutableStamp = stamp;
        game.CatalogLookupHandled = true;
        return match;
    }

    internal static string FileName(GameModel game) => game.HistoryEntryId.Length > 0 ? "game-history.json" : "games.json";

    internal static string EntityId(GameModel game) => game.HistoryEntryId.Length > 0 ? game.HistoryEntryId : game.Id;

    internal static void Confirm(string directory, (GameModel Game, string Stamp, long Id)[] choices, Func<bool> current)
    {
        StateStorage.ExecuteTransaction(() =>
        {
            if (!current()) throw new OperationCanceledException();
            foreach (var group in choices.GroupBy(choice => FileName(choice.Game)))
            {
                string path = Path.Combine(directory, group.Key);
                var snapshot = StateStorage.ReadEntitySnapshot(path);
                var entities = snapshot.Entities.ToDictionary(e => e.Id);
                long revision = snapshot.Revision;
                foreach (var (original, stamp, id) in group)
                {
                    string key = EntityId(original);
                    if (!entities.Remove(key, out var entity)) throw new InvalidOperationException();
                    var saved = Read(entity.Payload, original);
                    if (id < 0 || saved == null || saved.Id != original.Id || saved.Name != original.Name || saved.IgdbId != 0 || original.IgdbId != 0 ||
                        saved.CatalogReviewDeferred != original.CatalogReviewDeferred ||
                        saved.EvidenceKey != original.EvidenceKey || !saved.TargetIsCurrent || saved.TargetFingerprint() != original.TargetFingerprint() ||
                        saved.CatalogTitle != original.CatalogTitle || SocialSnapshot.SteamId(saved) > 0 ||
                        stamp != GameExecutable.Stamp(saved) || saved.EmulatorId != original.EmulatorId ||
                        saved.RomPath != original.RomPath || !string.Equals(GameExecutable.Target(saved),GameExecutable.Target(original),StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException();
                    string patch = original.HistoryEntryId.Length == 0
                        ? JsonSerializer.Serialize(new { IgdbId = id, IgdbExecutableStamp = stamp, CatalogLookupHandled = true, CatalogReviewDeferred = id == 0 })
                        : JsonSerializer.Serialize(new { IgdbId = id, CatalogLookupHandled = true, CatalogReviewDeferred = id == 0 });
                    StateStorage.UpdateCollectionItem(path,key,patch,revision);
                    revision = StateStorage.GetRevision(path);
                }
            }
            var library = choices.Where(c => c.Game.HistoryEntryId.Length == 0).ToDictionary(c => c.Game.Id);
            if (library.Count > 0)
            {
                string path = Path.Combine(directory,"game-history.json");
                var snapshot = StateStorage.ReadEntitySnapshot(path);
                long revision = snapshot.Revision;
                foreach (var entity in snapshot.Entities)
                {
                    var history = JsonSerializer.Deserialize<GameHistoryEntry>(entity.Payload);
                    if (history == null || history.SteamAppId > 0 || !library.TryGetValue(history.LibraryGameKey,out var choice)) continue;
                    if (history.IgdbId > 0 && history.IgdbId != choice.Id ||
                        history.StatisticsKey.Length > 0 && history.StatisticsKey != choice.Game.EvidenceKey) throw new InvalidOperationException();
                    StateStorage.UpdateCollectionItem(path,entity.Id,JsonSerializer.Serialize(new { IgdbId = choice.Id,
                        CatalogLookupHandled = true, CatalogReviewDeferred = choice.Id == 0 }),revision);
                    revision = StateStorage.GetRevision(path);
                }
            }
            if (!current()) throw new OperationCanceledException();
        });
    }

    internal static GameModel? Read(string payload, GameModel original)
    {
        if (original.HistoryEntryId.Length == 0) return JsonSerializer.Deserialize<GameModel>(payload);
        var h = JsonSerializer.Deserialize<GameHistoryEntry>(payload);
        return h == null ? null : new GameModel { Id = h.LibraryGameKey.Length > 0 ? h.LibraryGameKey : h.Id,
            StatisticsKey = h.StatisticsKey, OriginalCatalogTitle = h.OriginalCatalogTitle,
            HistoryEntryId = h.Id, Name = h.Name, Source = h.Source, IgdbId = h.IgdbId, LocalSteamAppId = h.SteamAppId,
            CatalogLookupHandled = h.CatalogLookupHandled, CatalogReviewDeferred = h.CatalogReviewDeferred };
    }
}
