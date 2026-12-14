using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Doorpi.Social;

// Presentation metadata only. Neither a SteamGridDB result nor an IGDB search
// authorizes attaching achievements or playtime to a Social game.
internal sealed record RetroArtworkMatch(string Title, int ConsoleId, long IgdbId, string Image,
    bool SteamGridEnabled, DateTimeOffset RetryAfter)
{
    // RetroAchievements IDs: https://github.com/RetroAchievements/rcheevos/blob/master/include/rc_consoles.h
    // Use the platform's full IGDB name, never a substring (e.g. PlayStation vs PlayStation 2).
    private static readonly Dictionary<int, string[]> Platforms = new()
    {
        [1] = ["Sega Mega Drive/Genesis", "Sega Genesis", "Mega Drive"],
        [2] = ["Nintendo 64"], [3] = ["Super Nintendo Entertainment System", "Super Famicom"],
        [4] = ["Game Boy"], [5] = ["Game Boy Advance"], [6] = ["Game Boy Color"],
        [7] = ["Nintendo Entertainment System", "Family Computer"],
        [8] = ["TurboGrafx-16/PC Engine", "PC Engine"], [9] = ["Sega CD", "Mega-CD"],
        [10] = ["Sega 32X"], [11] = ["Sega Master System/Mark III", "Sega Master System"],
        [12] = ["PlayStation"], [13] = ["Atari Lynx"], [14] = ["Neo Geo Pocket", "Neo Geo Pocket Color"],
        [15] = ["Sega Game Gear"], [16] = ["Nintendo GameCube"], [17] = ["Atari Jaguar"],
        [18] = ["Nintendo DS"], [19] = ["Wii"], [20] = ["Wii U"], [21] = ["PlayStation 2"],
        [22] = ["Xbox"], [23] = ["Odyssey 2 / Videopac G7000"], [24] = ["Pokémon mini"],
        [25] = ["Atari 2600"], [26] = ["DOS"], [27] = ["Arcade"], [28] = ["Virtual Boy"],
        [29] = ["MSX", "MSX2"], [30] = ["Commodore C64/128/MAX"], [31] = ["Sinclair ZX81"],
        [33] = ["SG-1000"], [34] = ["Commodore VIC-20"], [35] = ["Amiga"],
        [36] = ["Atari ST/STE"], [37] = ["Amstrad CPC"], [38] = ["Apple II"],
        [39] = ["Sega Saturn"], [40] = ["Dreamcast"], [41] = ["PlayStation Portable"],
        [42] = ["Philips CD-i"], [43] = ["3DO Interactive Multiplayer"], [44] = ["ColecoVision"],
        [45] = ["Intellivision"], [46] = ["Vectrex"], [47] = ["PC-8800 Series"],
        [48] = ["PC-9800 Series"], [49] = ["PC-FX"], [50] = ["Atari 5200"], [51] = ["Atari 7800"],
        [52] = ["Sharp X68000"], [53] = ["WonderSwan", "WonderSwan Color"],
        [55] = ["Super Cassette Vision"], [56] = ["Neo Geo CD"], [57] = ["Fairchild Channel F"],
        [58] = ["FM Towns"], [59] = ["ZX Spectrum"], [60] = ["Game & Watch"],
        [61] = ["N-Gage"], [62] = ["Nintendo 3DS"], [63] = ["Watara Supervision"],
        [64] = ["Sharp X1"], [68] = ["Sega Pico"], [69] = ["Mega Duck/Cougar Boy"],
        [70] = ["Zeebo"], [71] = ["Arduboy"], [73] = ["Arcadia 2001"],
        [76] = ["PC Engine CD-ROM²", "TurboGrafx-CD"], [77] = ["Atari Jaguar CD"],
        [78] = ["Nintendo DSi"], [81] = ["Family Computer Disk System"], [82] = ["PlayStation 3"]
    };

    private static string TitleKey(string name)
    {
        var folded = Regex.Replace(name.Normalize(NormalizationForm.FormD), @"\p{Mn}|[™®]", "");
        return Regex.Replace(folded.Replace('’', '\''), @"[\s:–—-]+", " ").Trim().ToUpperInvariant();
    }

    internal static IgdbGame? Resolve(RetroGame game, IEnumerable<IgdbGame> candidates)
    {
        if (!Platforms.TryGetValue(game.ConsoleId, out var platforms)) return null;
        var title = TitleKey(game.Title);
        if (title.Length == 0) return null;
        var exact = candidates.Where(c => c.Id > 0 && TitleKey(c.Name) == title &&
            c.Platforms?.Intersect(platforms, StringComparer.OrdinalIgnoreCase).Any() == true)
            .DistinctBy(c => c.Id).Take(2).ToArray();
        return exact.Length == 1 ? exact[0] : null;
    }

    internal static int SteamGridId(string response, string title, int year)
    {
        using var json = JsonDocument.Parse(response);
        var root = json.RootElement;
        if (!root.TryGetProperty("success", out var success) || success.ValueKind != JsonValueKind.True ||
            !root.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array) return 0;
        int result = 0;
        var key = TitleKey(title);
        foreach (var row in data.EnumerateArray())
        {
            if (!row.TryGetProperty("name", out var name) || name.GetString() is not string candidate ||
                TitleKey(candidate) != key || !row.TryGetProperty("id", out var id) ||
                !id.TryGetInt32(out var value) || value <= 0) continue;
            if (year > 0 && row.TryGetProperty("release_date", out var date) &&
                date.ValueKind == JsonValueKind.Number && date.TryGetInt64(out var unix) &&
                unix is > 0 and <= 253402300799 && DateTimeOffset.FromUnixTimeSeconds(unix).Year != year) continue;
            if (result != 0 && result != value) return 0;
            result = value;
        }
        return result;
    }

    internal static bool IsGrid(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == "https" &&
        uri.IsDefaultPort && uri.UserInfo.Length == 0 && uri.Host.EndsWith(".steamgriddb.com", StringComparison.OrdinalIgnoreCase);

    internal bool ValidFor(RetroGame game) =>
        game.ConsoleId == ConsoleId && game.Title == Title && IgdbId >= 0 &&
        (Image == "" || IsGrid(Image) || Image?.StartsWith("https://images.igdb.com/igdb/image/upload/", StringComparison.Ordinal) == true);

    internal static RetroArtworkMatch Create(RetroGame game, IgdbGame? igdb, bool steamGridEnabled,
        string? gridImage, DateTimeOffset now, RetroArtworkMatch? previous, bool catalogFailed, bool gridFailed)
    {
        var image = steamGridEnabled && IsGrid(gridImage) ? gridImage! :
            IgdbBackground.Image(igdb?.Cover, "cover_big") ??
            IgdbBackground.Image(igdb?.Landscapes.FirstOrDefault(), "screenshot_big") ?? "";
        long id = igdb?.Id ?? 0;
        if (previous?.ValidFor(game) == true)
        {
            if (catalogFailed) id = previous.IgdbId;
            if (catalogFailed && image == "" && !IsGrid(previous.Image) ||
                steamGridEnabled && gridFailed && IsGrid(previous.Image) && id == previous.IgdbId)
                image = previous.Image;
        }
        var expiry = catalogFailed || gridFailed ? now.AddMinutes(10) :
            image.Length == 0 || id == 0 ? now.AddHours(12) : now.AddDays(14);
        return new(game.Title, game.ConsoleId, id, image, steamGridEnabled, expiry);
    }
}
