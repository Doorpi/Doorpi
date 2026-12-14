using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using Doorpi.Social;
using Doorpi.Storage;

namespace Doorpi;

public partial class MainWindow
{
    private sealed class RetroArtworkSession(string owner, long generation, Dictionary<string, long> revisions,
        bool useGrid, Dictionary<int, RetroArtworkMatch> entries)
    {
        internal string Owner { get; } = owner;
        internal long Generation { get; } = generation;
        internal Dictionary<string, long> Revisions { get; } = revisions;
        internal bool UseGrid { get; } = useGrid;
        internal Dictionary<int, RetroArtworkMatch> Entries { get; set; } = entries;
        internal bool Running { get; set; }
        internal DateTimeOffset NextAttempt { get; set; }
    }

    private RetroArtworkSession? _retroArtwork;

    private IReadOnlyDictionary<int, RetroArtworkMatch> RetroArtwork(string owner, long generation, IReadOnlyList<RetroGame> games)
    {
        if (games.Count == 0 || !IsCurrentSession(owner, generation))
            return new Dictionary<int, RetroArtworkMatch>();
        try
        {
            var directory = Path.Combine(dataFolder, "users", owner);
            var path = Path.Combine(directory, "retro-art.json");
            var revisions = StateStorage.ReadRevisions([path, RetroLocalPath(owner), RetroPath(owner),
                SocialStatePath(owner), Path.Combine(directory, "user.json")]);
            var session = _retroArtwork;
            if (session == null || session.Owner != owner || session.Generation != generation ||
                revisions.Any(r => session.Revisions.GetValueOrDefault(r.Key, -1) != r.Value))
            {
                // A sync may have replaced the source between building the index and reading revisions.
                if (!ReferenceEquals(games, RetroGames())) return new Dictionary<int, RetroArtworkMatch>();
                var stored = StateStorage.Exists(path)
                    ? JsonSerializer.Deserialize<Dictionary<int, RetroArtworkMatch>>(StateStorage.ReadAllText(path))
                        ?? throw new InvalidDataException("Cache de capas RetroAchievements inválido.")
                    : new Dictionary<int, RetroArtworkMatch>();
                if (stored.Any(e => e.Key <= 0 || e.Value == null || string.IsNullOrWhiteSpace(e.Value.Title)
                    || e.Value.ConsoleId <= 0 || e.Value.Image == null || e.Value.IgdbId < 0))
                    throw new InvalidDataException("Entrada de capa RetroAchievements inválida.");
                var entries = games.Where(g => stored.GetValueOrDefault(g.Id)?.ValidFor(g) == true)
                    .ToDictionary(g => g.Id, g => stored[g.Id]);
                session = _retroArtwork = new RetroArtworkSession(owner, generation, new(revisions),
                    !string.IsNullOrWhiteSpace(GetSteamGridApiKey()), entries);
            }

            var now = DateTimeOffset.UtcNow;
            if (!session.Running && now >= session.NextAttempt)
            {
                var pending = games.Where(g => g.Title.Length <= 160 &&
                    (!session.Entries.TryGetValue(g.Id, out var item) || item.SteamGridEnabled != session.UseGrid ||
                     item.RetryAfter <= now)).ToArray();
                if (pending.Length > 0) _ = FillRetroArtworkAsync(session, path, pending);
            }
            return session.Entries;
        }
        catch (Exception e)
        {
            Debug.WriteLine("[RetroAchievements] Cache de capas indisponível: " + e.GetType().Name);
            return new Dictionary<int, RetroArtworkMatch>();
        }
    }

    private async Task FillRetroArtworkAsync(RetroArtworkSession session, string path, RetroGame[] pending)
    {
        session.Running = true;
        bool Current() => ReferenceEquals(_retroArtwork, session) && IsCurrentSession(session.Owner, session.Generation);
        try
        {
            // Keep HTTP and JSON work out of the synchronous profile status response.
            await Task.Yield();
            var entries = new Dictionary<int, RetroArtworkMatch>(session.Entries);
            bool changed = false;
            int failures = 0;
            for (int i = 0; i < pending.Length; i++)
            {
                if (i > 0) await Task.Delay(i % 48 == 0 ? 15000 : 1250);
                if (!Current() || StateStorage.ReadRevisions(session.Revisions.Keys)
                    .Any(r => session.Revisions[r.Key] != r.Value)) return;

                var game = pending[i];
                var previous = entries.GetValueOrDefault(game.Id);
                IgdbGame? igdb = null;
                bool catalogFailed = false;
                try
                {
                    var results = await IgdbGamesAsync(game.Title, review: true);
                    igdb = RetroArtworkMatch.Resolve(game, results);
                }
                catch (Exception e) when (e is OperationCanceledException or HttpRequestException or JsonException)
                {
                    catalogFailed = true;
                }
                if (!Current()) return;

                string? grid = null;
                bool gridFailed = false;
                if (session.UseGrid)
                {
                    try
                    {
                        var response = await SgdbGetStringAsync("https://www.steamgriddb.com/api/v2/search/autocomplete/" +
                            Uri.EscapeDataString(game.Title));
                        if (!Current()) return;
                        int id = RetroArtworkMatch.SteamGridId(response, game.Title, igdb?.Year ?? 0);
                        if (id > 0)
                        {
                            var endpoint = SteamGridArtworkEndpoints(id, "horizontal").First();
                            var images = await FetchSteamGridArtworkEndpointAsync(endpoint, "horizontal");
                            if (!Current()) return;
                            grid = images.Where(a => !a.IsAnimated).Select(a => a.Url).FirstOrDefault(RetroArtworkMatch.IsGrid);
                            gridFailed = grid == null;
                        }
                    }
                    catch (Exception e) when (e is OperationCanceledException or HttpRequestException or JsonException or InvalidOperationException)
                    {
                        gridFailed = true;
                    }
                }
                if (!Current()) return;
                failures = catalogFailed && grid == null ? failures + 1 : 0;
                var item = RetroArtworkMatch.Create(game, igdb, session.UseGrid, grid, DateTimeOffset.UtcNow,
                    previous, catalogFailed, gridFailed);
                entries[game.Id] = item;
                changed |= (previous?.Image ?? "") != item.Image || (previous?.IgdbId ?? 0) != item.IgdbId;
                if (i != 0 && i % 5 != 0 && i != pending.Length - 1 && failures < 3) continue;

                // The transaction checks both source documents, the configuration and this cache.
                StateStorage.WriteBatchIfRevision(new Dictionary<string, string?> { [path] = JsonSerializer.Serialize(entries) },
                    session.Revisions);
                session.Revisions[path]++;
                session.Entries = new(entries);
                if (changed) PublishTrophyChange(session.Owner);
                changed = false;
                if (failures >= 3)
                {
                    session.NextAttempt = DateTimeOffset.UtcNow.AddMinutes(10);
                    break;
                }
            }
        }
        catch (Exception e)
        {
            session.NextAttempt = DateTimeOffset.UtcNow.AddMinutes(10);
            Debug.WriteLine("[RetroAchievements] Falha ao obter capas: " + e.GetType().Name);
        }
        finally { session.Running = false; }
    }
}
