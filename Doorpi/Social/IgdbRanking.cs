using System.Text;
using System.Text.RegularExpressions;

namespace Doorpi.Social;

internal sealed record IgdbGame(long Id, string Name, string? Cover, string[] Landscapes, int Year = 0, string[]? Platforms = null)
{
    // Optional on older catalog responses. Landscapes retains the manual gallery order.
    public IgdbBackground? Background { get; init; }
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
            return score;
        }
        return candidates.DistinctBy(g => g.Id).OrderByDescending(Score).ThenBy(g => g.Id);
    }
}
