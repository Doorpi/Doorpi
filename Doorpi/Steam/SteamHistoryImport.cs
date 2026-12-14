using System.Text.RegularExpressions;

namespace Doorpi.Steam;

public static class SteamHistoryImport
{
    public static int AppIdFromUrl(string url)
    {
        var match = Regex.Match(url ?? "", "\\Asteam://(?:rungameid|run)/(\\d+)(?:/|\\z)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        return match.Success && int.TryParse(match.Groups[1].Value, out int id) ? id : 0;
    }

    // Titles are editable. Do not infer an AppID from a name, path, image or another user's playtime.
    internal static int LibraryAppId(GameModel game)
    {
        if (game.IsEmulated || !game.TargetIsCurrent) return 0;
        var app = AppIdFromUrl(game.LaunchTarget);
        if (app > 0)
            return game.LocalSteamAppId > 0 && app != game.LocalSteamAppId ? 0 : app;
        if (game.LaunchTarget.Contains("://") || game.LocalSteamAppId <= 0) return 0;
        return game.LocalSteamAppId;
    }

    public static void Apply(SteamProfileData imported, List<GameHistoryEntry> history, List<GameModel> library)
    {
        var byApp = history.Where(h => h.SteamAppId > 0).ToLookup(h => h.SteamAppId);
        var linked = history.Where(h => !string.IsNullOrEmpty(h.LibraryGameKey)).ToLookup(h => h.LibraryGameKey);
        var installed = library.ToLookup(LibraryAppId);
        var keys = history.Select(h => h.Id).ToHashSet();
        foreach (var source in imported.Games)
        {
            if (source.AppId <= 0) continue;
            var games = installed[source.AppId].Where(g => string.IsNullOrEmpty(g.Id) ||
                !linked[g.Id].Any(h => h.SteamAppId > 0 && h.SteamAppId != source.AppId ||
                    h.StatisticsKey.Length > 0 && h.StatisticsKey != g.EvidenceKey ||
                    h.IgdbId > 0 && h.IgdbId != g.IgdbId)).ToList();
            var matches = byApp[source.AppId].ToList();
            var target = matches.OrderByDescending(h => !string.IsNullOrEmpty(h.LibraryGameKey))
                .ThenByDescending(h => h.TotalPlaytimeMinutes).FirstOrDefault();
            var minutes = Math.Max(source.PlaytimeMinutes, Math.Max(
                matches.Select(h => h.TotalPlaytimeMinutes).DefaultIfEmpty().Max(),
                games.Select(g => g.TotalPlaytimeMinutes).DefaultIfEmpty().Max()));
            if (target == null)
            {
                if (minutes == 0) continue;
                string key = "steam-" + source.AppId;
                if (!keys.Add(key)) continue;
                target = new GameHistoryEntry { Id = key, Name = source.Name, Source = "Steam", SteamAppId = source.AppId };
                history.Add(target);
            }
            if (games.Count == 1 && target.LibraryGameKey.Length == 0 && games[0].Id.Length > 0 && !linked.Contains(games[0].Id))
            {
                target.LibraryGameKey = games[0].Id;
                if (target.StatisticsKey.Length == 0) target.StatisticsKey = games[0].StatisticsKey;
            }
            SteamHistoryArtwork.FillMissing(target);
            target.TotalPlaytimeMinutes = minutes;
            if (source.LastPlayedUnix > 0 && source.LastPlayedUnix <= DateTimeOffset.MaxValue.ToUnixTimeSeconds())
                target.LastPlayed = new[] { target.LastPlayed, DateTimeOffset.FromUnixTimeSeconds(source.LastPlayedUnix).LocalDateTime }.Max();
            foreach (var game in games) game.TotalPlaytimeMinutes = minutes;
        }
    }
}
