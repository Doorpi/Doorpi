using System.Text;
using System.Text.RegularExpressions;

namespace Doorpi.Social;

internal sealed record IgdbGame(long Id, string Name, string? Cover, string[] Landscapes, int Year = 0, string[]? Platforms = null)
{
    // Optional on older catalog responses. Landscapes retains the manual gallery order.
    public IgdbBackground? Background { get; init; }
    // Popularidade ajuda a desempatar jogos e expansões de mesmo nome.
    public int RatingCount { get; init; }
    public string Label => Year > 0 ? $"{Name} ({Year})" : Name;
}

internal static class IgdbRanking
{
    private static string Normalize(string text)
    {
        // ROM filenames frequently omit accents and apostrophes. Keep word boundaries, editions and numbers.
        var folded = Regex.Replace(text.ToLowerInvariant().Normalize(NormalizationForm.FormD), @"\p{Mn}|['’]", "");
        return Regex.Replace(folded, @"[^\p{L}\p{N}]+", " ").Trim();
    }

    internal static IgdbGame? Match(IEnumerable<IgdbGame> candidates, string title, string platform, long confirmedId = 0)
    {
        if (confirmedId > 0) return candidates.FirstOrDefault(game => game.Id == confirmedId);
        var suffix = Regex.Match(title.Trim(), @"\s*\((\d{4})\)$");
        int.TryParse(suffix.Groups[1].Value, out int year);
        string name = suffix.Success ? title.Trim()[..suffix.Index] : title;
        var exact = candidates.Where(game => game.Id > 0).ToArray();
        return exact.FirstOrDefault(game => Unambiguous(game, exact, [name], platform, year));
    }

    internal static bool Unambiguous(IgdbGame choice, IEnumerable<IgdbGame> candidates, IEnumerable<string> titles, string platform, int year)
    {
        bool Compatible(IgdbGame game) => (year == 0 || game.Year == 0 || game.Year == year) &&
            (platform.Length == 0 || game.Platforms is not { Length: > 0 } || game.Platforms.Contains(platform,StringComparer.OrdinalIgnoreCase));
        string name = Normalize(choice.Name);
        return name.Length > 0 && titles.Any(t => Normalize(t) == name) && Compatible(choice) &&
            !candidates.Any(g => g.Id != choice.Id && titles.Any(t => Normalize(t) == Normalize(g.Name)) && Compatible(g));
    }

    // Only the interactive review accepts a missing subtitle. Never use a typed
    // search, a folder name or an editable display name as proof of a sequel.
    private static readonly string[] Numerals = ["", "I", "II", "III", "IV", "V", "VI", "VII", "VIII", "IX", "X", "XI", "XII", "XIII", "XIV", "XV", "XVI"];

    internal static string? AlternateNumber(string title)
    {
        var number = Regex.Match(title, @"(?i)(?<=\s)([ivx]+|[1-9]\d?)(?=\s*(?:$|:|[-–—]))");
        if (!number.Success) return null;
        bool digits = int.TryParse(number.Value, out int n);
        if (!digits) n = Array.IndexOf(Numerals, number.Value.ToUpperInvariant());
        if (n < 2 || n >= Numerals.Length) return null;
        return title[..number.Index] + (digits ? Numerals[n] : n.ToString()) + title[(number.Index + number.Length)..];
    }

    internal static List<IgdbGame> Review(IEnumerable<IgdbGame> candidates, string[] queries, string[] evidence,
        string original, string platform, int year, bool played, bool emulated)
    {
        string requiredPlatform = emulated ? platform : "";
        var suffix = Regex.Match(original.Trim(), @"\s*\((\d{4})\)$");
        int.TryParse(suffix.Groups[1].Value, out int release);
        string title = suffix.Success ? original.Trim()[..suffix.Index] : original;
        var names = new HashSet<string> { Normalize(title) };
        if (AlternateNumber(title) is { } alternate) names.Add(Normalize(alternate));
        int Tier(IgdbGame game)
        {
            if (names.Contains(Normalize(game.Name))) return 2;
            var parts = Regex.Split(game.Name, @"\s*[:：]\s*|\s+[-–—]\s+");
            if (parts.Length != 2 || !names.Contains(Normalize(parts[0])) ||
                !Regex.IsMatch(Normalize(parts[0]), @"\S+\s+(?:[ivx]+|\d+)$") ||
                game.Name.Contains('+')) return 0;
            return 1;
        }
        bool Eligible(IgdbGame game)
        {
            if (!played) return true;
            if (release > 0 && game.Year > 0 && game.Year != release) return false;
            if (requiredPlatform.Length > 0 && game.Platforms is { Length: > 0 } &&
                !game.Platforms.Contains(requiredPlatform, StringComparer.OrdinalIgnoreCase)) return false;
            return Tier(game) > 0 || Unambiguous(game, [game], evidence, requiredPlatform, 0);
        }
        var ordered = Order(candidates.Where(Eligible), queries, platform, year);
        if (!played) return ordered.Take(12).ToList();
        // Legacy responses lack platform and rating metadata. Use richer artwork
        // only to order equally plausible results, never to authorize a link.
        return ordered.OrderByDescending(Tier)
            .ThenByDescending(g => g.RatingCount > 0 || g.Landscapes.Length > 0)
            .Take(12).ToList();
    }

    // Escape hatch for an explicit typed search: the stored display name may be
    // wrong (e.g. a launcher name), so the strict history guard can hide the one
    // game the user is asking for. Platform is only a ranking hint here: catalog
    // metadata is not reliable enough to hide a result the user asked for.
    internal static List<IgdbGame> ReviewFallback(IEnumerable<IgdbGame> candidates, string[] queries,
        string platform, int year) =>
        Order(candidates, queries, platform, year).Take(12).ToList();

    internal static IEnumerable<IgdbGame> Order(IEnumerable<IgdbGame> candidates, IEnumerable<string> titles, string platform, int year)
    {
        var names = titles.Select(Normalize).Where(n => n.Length > 0).Distinct().ToArray();
        double Score(IgdbGame g)
        {
            string name = Normalize(g.Name);
            var words = name.Split(' ').ToHashSet();
            double score = names.Select(hint => hint == name ? 1d : words.Intersect(hint.Split(' ')).Count() /
                (double)words.Union(hint.Split(' ')).Count()).DefaultIfEmpty().Max();
            if (year > 0 && g.Year > 0) score += year == g.Year ? .16 : -.16;
            if (platform.Length > 0 && g.Platforms?.Length > 0)
                score += g.Platforms.Any(p => p.Equals(platform,StringComparison.OrdinalIgnoreCase)) ? .2 : -.2;
            // Popularidade separa o jogo principal de uma versão mobile ou de
            // um pacote de mesmo prefixo. O peso é pequeno para não vencer o
            // ano ou a plataforma quando eles identificam a edição certa.
            if (g.RatingCount > 0) score += Math.Log(g.RatingCount + 1) * .05;
            return score;
        }
        return candidates.DistinctBy(g => g.Id).OrderByDescending(Score)
            .ThenByDescending(g => g.RatingCount).ThenBy(g => g.Id);
    }
}
