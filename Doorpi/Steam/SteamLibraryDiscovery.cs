using System.IO;
using System.Text.RegularExpressions;

namespace Doorpi.Steam;

internal sealed class SteamLibraryDiscovery
{
    private readonly Dictionary<int, string> _candidates = new();
    private readonly Dictionary<int, (string Player, string Schema)> _stats = new();
    private readonly string _account;
    private SteamLibraryDiscovery(string account) { _account = account; }
    internal IReadOnlyDictionary<int, string> Candidates => _candidates;

    internal static SteamLibraryDiscovery Discover(string steamRoot, IEnumerable<string> libraries, string account,
        IEnumerable<GameHistoryEntry> history, IEnumerable<GameModel> library)
    {
        if (!SteamLinkClient.ValidSteamId(account)) throw new InvalidDataException("SteamID inválido.");
        var result = new SteamLibraryDiscovery(account);
        foreach (var entry in history.Where(h => h.SteamAppId > 0))
            result._candidates.TryAdd(entry.SteamAppId, entry.Name);
        foreach (var game in library)
        {
            int app = SteamHistoryImport.LibraryAppId(game);
            if (app > 0) result._candidates.TryAdd(app, game.Name);
        }
        foreach (string path in libraries.Where(Path.IsPathFullyQualified))
        {
            foreach (string file in Files(Path.Combine(path, "steamapps"), "appmanifest_*.acf"))
            {
                try
                {
                    if (!int.TryParse(Path.GetFileNameWithoutExtension(file)[12..], out int app) || app <= 0 ||
                        new FileInfo(file).Length > 1024 * 1024) continue;
                    var content = File.ReadAllText(file);
                    string Field(string field) => Regex.Match(content, "\"" + field + "\"\\s+\"([^\"\\r\\n]{1,1024})\"",
                        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant).Groups[1].Value;
                    if (Field("appid") != app.ToString() || Field("name") is not { Length: > 0 } title) continue;
                    result._candidates[app] = title;
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
        }

        if (!Path.IsPathFullyQualified(steamRoot)) return result;
        string stats = Path.Combine(steamRoot, "appcache", "stats");
        string prefix = "UserGameStats_" + (uint)ulong.Parse(account) + "_";
        foreach (string file in Files(stats, prefix + "*.bin"))
        {
            string basename = Path.GetFileNameWithoutExtension(file);
            if (!basename.StartsWith(prefix, StringComparison.Ordinal) ||
                !int.TryParse(basename[prefix.Length..], out int app) || app <= 0 ||
                basename != prefix + app) continue;
            string schema = Path.Combine(stats, "UserGameStatsSchema_" + app + ".bin");
            if (!File.Exists(schema)) continue;
            result._stats[app] = (file, schema);
            result._candidates.TryAdd(app, "Steam " + app);
        }
        return result;
    }

    private static IEnumerable<string> Files(string directory, string pattern)
    {
        try { return Directory.GetFiles(directory, pattern); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return []; }
    }

    // A local bit alone cannot establish a game's identity, catalog or completion.
    // Accept only IDs already in the same account's confirmed Steam catalog.
    internal Dictionary<string,long> ReadCachedUnlocks(SteamProfileData profile)
    {
        var ledger = new Dictionary<string,long>(StringComparer.Ordinal);
        if (profile.SteamId != _account) throw new InvalidDataException("A conta Steam mudou durante a importação.");
        foreach (var game in profile.Games)
        {
            if (!_stats.TryGetValue(game.AppId, out var sources) || game.AchievementsCheckedUtc == null ||
                game.Achievements.Count == 0) continue;
            try
            {
                var known = game.Achievements.ToDictionary(a => a.ApiName, StringComparer.Ordinal);
                foreach (var entry in SteamCachedAchievements.ReadUnlocked(sources.Player, sources.Schema, game.AppId))
                {
                    if (!known.TryGetValue(entry.ApiName, out var achievement) || achievement.Unlocked ||
                        entry.UnlockTimeUnix <= 0 || entry.UnlockTimeUnix > DateTimeOffset.UtcNow.ToUnixTimeSeconds()) continue;
                    ledger[game.AppId + "/" + entry.ApiName] = entry.UnlockTimeUnix;
                }
            }
            catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException) { }
        }
        return ledger;
    }
}
