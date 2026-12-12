using System.Diagnostics;
using System.Text.RegularExpressions;

namespace Doorpi.Social;

internal sealed record IgdbBackground(string ImageId, int Width, int Height)
{
    internal static string? Image(string? id, string size) =>
        id != null && Regex.IsMatch(id, @"\A[a-zA-Z0-9_]{1,64}\z")
            ? $"https://images.igdb.com/igdb/image/upload/t_{size}/{id}.jpg" : null;

    // Only fill an empty background slot. In particular, a ROM preview may already
    // supply the user's selection even though the rest of the artwork is pending.
    internal (string? Preferred, string? Fallback) ForImport(GameModel game)
    {
        if (Width <= Height || Height <= 0 || !string.IsNullOrWhiteSpace(game.HeroImage) ||
            !string.IsNullOrWhiteSpace(game.HeroStaticImage) || !string.IsNullOrWhiteSpace(game.HeroSourceUrl))
            return default;

        var size = Width > 3840 || Height > 2160 ? "1080p_2x"
            : Width <= 1920 && Height <= 1080 ? "1080p" : "original";
        return (Image(ImageId, size), size == "1080p" ? null : Image(ImageId, "1080p"));
    }

    internal static async Task<(string Local, string Source)> DownloadAsync(
        string source, string? fallback, int budgetMs, Func<string, int, Task<string>> download, Func<bool> current)
    {
        if (source.Length == 0 || !current()) return ("", "");
        var start = Stopwatch.GetTimestamp();
        // A single shared deadline, including the optional smaller version.
        int firstMs = fallback == null ? budgetMs : budgetMs * 3 / 5;
        var local = await download(source, firstMs).ConfigureAwait(false);
        if (local.Length > 0 || fallback == null || !current()) return (local, source);

        int remaining = budgetMs - (int)Math.Ceiling(Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        if (remaining <= 0) return ("", "");
        return (await download(fallback, remaining).ConfigureAwait(false), fallback);
    }
}
