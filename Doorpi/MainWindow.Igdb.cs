using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Doorpi;

public partial class MainWindow
{
    private sealed record IgdbGame(int Id, string Name, string? Cover, string[] Landscapes);

    private static string? IgdbImage(string? id, string size) =>
        id != null && Regex.IsMatch(id, @"\A[a-zA-Z0-9_]{1,64}\z")
            ? $"https://images.igdb.com/igdb/image/upload/t_{size}/{id}.jpg" : null;

    private static async Task<List<IgdbGame>> IgdbGamesAsync(string title)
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
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(12));
            var json = await httpClient.GetStringAsync(new Uri(uri, "/v1/games?q=" + Uri.EscapeDataString(title)), timeout.Token);
            var games = JsonSerializer.Deserialize<List<IgdbGame>>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web)) ?? new();
            return games.Where(g => !string.IsNullOrWhiteSpace(g.Name) && g.Landscapes != null)
                .OrderByDescending(g => g.Name.Equals(title, StringComparison.OrdinalIgnoreCase)).ToList();
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or JsonException)
        {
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
