using System.Net.Http;
using System.Reflection;
using Doorpi.Social;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Doorpi;

public partial class MainWindow
{
    private static string? IgdbImage(string? id, string size) => IgdbBackground.Image(id, size);

    private static readonly Dictionary<Uri,(DateTime Expires, List<IgdbGame> Games)> IgdbCache = new();

    private static async Task<IgdbGame?> MatchIgdbAsync(string title, string platform,
        CancellationToken cancellation = default)
    {
        var candidates = await IgdbGamesAsync(title, cancellation).ConfigureAwait(false);
        return IgdbRanking.Match(candidates, title, platform);
    }

    // A library identity belongs to the profile. No provider preference, image URL or artwork
    // download is required to resolve it or to make it available to Social.
    private async Task<IgdbGame?> IdentifyImportedGameAsync(GameModel game, string catalog, string owner, long generation)
    {
        bool Current() => IsCurrentSession(owner, generation);
        bool missing = LegacyCatalog.NeedsImportCheck(game);
        var directory = System.IO.Path.Combine(dataFolder, "users", owner);
        var match = await LegacyCatalog.IdentifyAsync(directory, game, IgdbPlatform(catalog, game.EmulatorId.Length > 0),
            title => IgdbGamesAsync(title), Current).ConfigureAwait(false);
        if (missing && match != null && Current() && game.TotalPlaytimeMinutes > 0) ScheduleSocialSync(owner);
        return match;
    }

    private static string ArtworkOrigin(string image, string source)
    {
        if (string.IsNullOrWhiteSpace(image)) return "no-art";
        bool local = image.StartsWith("https://data.local/", StringComparison.OrdinalIgnoreCase);
        if (source.StartsWith("https://images.igdb.com/", StringComparison.OrdinalIgnoreCase))
            return local ? "igdb-local" : "igdb";
        if (Uri.TryCreate(source, UriKind.Absolute, out var uri) &&
            uri.Host.EndsWith(".steamgriddb.com", StringComparison.OrdinalIgnoreCase)) return "steamgriddb";
        return local ? "provider-local" : "provider";
    }

    private static async Task<List<IgdbGame>> IgdbGamesAsync(string title, CancellationToken cancellation = default, bool review = false)
    {
        string? endpoint = Environment.GetEnvironmentVariable("DOORPI_ARTWORK_SERVICE_URL") ??
            typeof(MainWindow).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
                .FirstOrDefault(a => a.Key == "ArtworkServiceUrl")?.Value;
#if DEBUG
        if (string.IsNullOrWhiteSpace(endpoint)) endpoint = "http://127.0.0.1:8787";
#endif
        title = Regex.Replace(title.Trim(), @"\s*\(\d{4}\)$", "");
        if (title.Length is 0 or > 160 || !Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) ||
            !(uri.Scheme == "https" || uri.IsLoopback && uri.Scheme == "http")) return new();
        try
        {
            var address = new Uri(uri, "/v1/games?q=" + Uri.EscapeDataString(title));
            lock (IgdbCache)
                if (IgdbCache.TryGetValue(address, out var cached) && cached.Expires > DateTime.UtcNow)
                    return cached.Games;
            for (int attempt = 0; ; attempt++)
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
                timeout.CancelAfter(TimeSpan.FromSeconds(12));
                using var response = await httpClient.GetAsync(address, timeout.Token).ConfigureAwait(false);
                if (review && attempt == 0 && (int)response.StatusCode == 429)
                {
                    var delay = response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(2);
                    if (delay > TimeSpan.Zero && delay <= TimeSpan.FromMinutes(1))
                    {
                        await Task.Delay(delay, cancellation).ConfigureAwait(false);
                        continue;
                    }
                }
                response.EnsureSuccessStatusCode();
                var json = await response.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false);
                var games = JsonSerializer.Deserialize<List<IgdbGame>>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web)) ?? new();
                var matches = games.Where(g => g.Id > 0 && !string.IsNullOrWhiteSpace(g.Name) && g.Landscapes != null)
                    .OrderByDescending(g => g.Name.Equals(title, StringComparison.OrdinalIgnoreCase)).ToList();
                lock (IgdbCache)
                {
                    if (IgdbCache.Count >= 256) IgdbCache.Remove(IgdbCache.MinBy(pair => pair.Value.Expires).Key);
                    IgdbCache[address] = (DateTime.UtcNow.AddMinutes(matches.Count == 0 ? 5 : 60), matches);
                }
                return matches;
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException)
        {
            if (review) throw;
            System.Diagnostics.Debug.WriteLine("[IGDB] " + ex.GetType().Name);
            return new();
        }
    }

    private static IEnumerable<string> IgdbIds(IgdbGame game, string category) => category switch
    {
        "vertical" when game.Cover != null => new[] {game.Cover},
        "horizontal" or "banner" => game.Landscapes,
        _ => Array.Empty<string>()
    };

    private static async Task<List<SteamGridArtworkResult>> IgdbArtworkListAsync(string title, string category)
    {
        if (category == "logo") return new();
        var games = await IgdbGamesAsync(title);
        var exact = games.Where(g => ProfilePhotoGameKey(g.Name) == ProfilePhotoGameKey(title)).ToList();
        return (exact.Count > 0 ? exact : games).SelectMany(g => IgdbIds(g, category)).Distinct().Select(id => new SteamGridArtworkResult
        {
            Url = IgdbImage(id, category == "vertical" ? "original" : "1080p") ?? "",
            Thumb = IgdbImage(id, category == "vertical" ? "cover_big_2x" : "screenshot_big") ?? ""
        }).Where(a => a.Url.Length > 0).ToList();
    }

    private static async Task<List<ProfilePhotoArtworkResult>> IgdbProfileImagesAsync(
        string query, bool suggestions, bool cover, string[] favorites)
    {
        var results = new List<ProfilePhotoArtworkResult>();
        var titles = suggestions ? favorites.Concat(ProfilePhotoSuggestionTitles).Distinct().Take(5) : new[] {query};
        foreach (var title in titles)
        {
            var games = await IgdbGamesAsync(title);
            foreach (var game in games.Take(suggestions ? 1 : 8))
            {
                foreach (var id in IgdbIds(game, cover ? "banner" : "vertical").Take(suggestions ? 1 : 16))
                {
                    var url = IgdbImage(id, cover ? "1080p" : "original");
                    if (url != null) results.Add(new ProfilePhotoArtworkResult { Url = url, Thumb = IgdbImage(id, "screenshot_med")!,
                        Shape = cover ? "hero" : "vertical", GameName = game.Name });
                }
            }
        }
        return results;
    }
}
