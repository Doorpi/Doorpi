using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Doorpi.Storage;

namespace Doorpi;

internal sealed record PlaytimeRepairItem(string EntryId, string Name, long BeforeMinutes, long AfterMinutes, string Reason);

internal sealed record PlaytimeRepairOutcome(bool AlreadyCompleted, IReadOnlyList<PlaytimeRepairItem> Repaired);

internal static class PlaytimeCorruptionRepair
{
    public const int CurrentRepairVersion = 1;
    private const string MarkerFileName = "playtime-repair-v1.json";

    private sealed class RepairMarkerDocument
    {
        public int Version { get; set; } = CurrentRepairVersion;
        public bool LocalCompleted { get; set; }
        public string LastRemoteHashChecked { get; set; } = "";
        public DateTime CompletedUtc { get; set; }
        public List<PlaytimeRepairItem> RepairedGames { get; set; } = new();
    }

    internal sealed record HistoricalObservation(
        int SteamAppId,
        long IgdbId,
        string LocalIdentity,
        string NormalizedName,
        long Minutes,
        DateTime LastPlayed);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    public static PlaytimeRepairOutcome RepairProfileOnce(
        string dataFolder,
        string profileId,
        Func<bool>? isCurrentSession = null)
    {
        if (string.IsNullOrWhiteSpace(dataFolder) || string.IsNullOrWhiteSpace(profileId))
            return new(true, Array.Empty<PlaytimeRepairItem>());

        bool Current() => isCurrentSession?.Invoke() ?? true;
        if (!Current()) throw new OperationCanceledException();

        string profileDirectory = Path.Combine(dataFolder, "users", profileId);
        string markerPath = Path.Combine(profileDirectory, MarkerFileName);
        string gamesPath = Path.Combine(profileDirectory, "games.json");
        string historyPath = Path.Combine(profileDirectory, "game-history.json");
        string userPath = Path.Combine(profileDirectory, "user.json");

        RepairMarkerDocument? existingMarker = ReadMarkerOrThrow(markerPath);
        if (existingMarker is { Version: >= CurrentRepairVersion, LocalCompleted: true })
            return new(true, Array.Empty<PlaytimeRepairItem>());

        var snapshot = StateStorage.ReadSnapshot(new[] { markerPath, gamesPath, historyPath, userPath });
        if (!Current()) throw new OperationCanceledException();

        List<GameModel>? games = snapshot.Documents[gamesPath] is string gamesJson
            ? JsonSerializer.Deserialize<List<GameModel>>(gamesJson)
              ?? throw new InvalidDataException("Coleção de biblioteca inválida durante reparo de horas.")
            : null;
        List<GameHistoryEntry>? history = snapshot.Documents[historyPath] is string historyJson
            ? JsonSerializer.Deserialize<List<GameHistoryEntry>>(historyJson)
              ?? throw new InvalidDataException("Coleção de histórico inválida durante reparo de horas.")
            : null;

        DateTime? profileCreated = TryReadProfileCreatedDate(snapshot.Documents[userPath]);
        List<HistoricalObservation> observations = CollectHistoricalObservations(dataFolder, profileDirectory, profileId);
        Dictionary<int, (long Minutes, DateTime? LastPlayed)> steamGames = ReadOfficialSteamGames(profileDirectory);

        var repaired = InspectAndRepairCore(
            games ?? new List<GameModel>(),
            history ?? new List<GameHistoryEntry>(),
            observations,
            steamGames,
            profileCreated,
            out bool gamesChanged,
            out bool historyChanged);

        if (!Current()) throw new OperationCanceledException();

        var marker = existingMarker ?? new RepairMarkerDocument();
        marker.Version = CurrentRepairVersion;
        marker.LocalCompleted = true;
        marker.CompletedUtc = DateTime.UtcNow;
        if (repaired.Count > 0)
            marker.RepairedGames.AddRange(repaired);

        var writes = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
        {
            [markerPath] = JsonSerializer.Serialize(marker, JsonOptions)
        };

        if ((gamesChanged && games != null) || (historyChanged && history != null))
        {
            string stamp = $"{DateTime.UtcNow:yyyyMMddTHHmmssfffZ}-before-playtime-repair-{Guid.NewGuid().ToString("N")[..6]}";
            string backupDir = Path.Combine(profileDirectory, "sync-backups", stamp);
            if (snapshot.Documents[historyPath] is string originalHistory)
                writes[Path.Combine(backupDir, "game-history.json")] = originalHistory;
            if (snapshot.Documents[gamesPath] is string originalGames)
                writes[Path.Combine(backupDir, "games.json")] = originalGames;

            if (historyChanged && history != null)
            {
                EnsureExplicitHistoryIds(history);
                var orderedHistory = history
                    .Where(entry => !string.IsNullOrWhiteSpace(entry.Name) && entry.TotalPlaytimeMinutes >= 1)
                    .OrderByDescending(entry => entry.LastPlayed)
                    .ThenBy(entry => entry.Name, StringComparer.CurrentCultureIgnoreCase)
                    .ToList();
                writes[historyPath] = JsonSerializer.Serialize(orderedHistory, JsonOptions);
            }

            if (gamesChanged && games != null)
            {
                EnsureExplicitGameIds(games);
                writes[gamesPath] = JsonSerializer.Serialize(games, JsonOptions);
            }
        }

        var expectedRevisions = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase)
        {
            [markerPath] = snapshot.Revisions[markerPath],
            [gamesPath] = snapshot.Revisions[gamesPath],
            [historyPath] = snapshot.Revisions[historyPath]
        };

        StateStorage.ExecuteTransaction(() =>
        {
            if (!Current()) throw new OperationCanceledException();
            StateStorage.WriteBatchIfRevision(writes, expectedRevisions);
        });

        return new(false, repaired);
    }

    public static IReadOnlyList<PlaytimeRepairItem> RepairIncomingCloudHistoryOnce(
        string dataFolder,
        string profileId,
        string remoteContentHash,
        List<GameHistoryEntry> appliedHistory,
        DateTime? profileCreated,
        Dictionary<string, string?> pendingWrites,
        Dictionary<string, long> expectedRevisions)
    {
        if (string.IsNullOrWhiteSpace(dataFolder) ||
            string.IsNullOrWhiteSpace(profileId) ||
            appliedHistory.Count == 0)
            return Array.Empty<PlaytimeRepairItem>();

        string profileDirectory = Path.Combine(dataFolder, "users", profileId);
        string markerPath = Path.Combine(profileDirectory, MarkerFileName);
        expectedRevisions[markerPath] = StateStorage.GetRevision(markerPath);
        RepairMarkerDocument? existing = ReadMarkerOrThrow(markerPath);
        if (existing != null &&
            !string.IsNullOrWhiteSpace(remoteContentHash) &&
            string.Equals(existing.LastRemoteHashChecked, remoteContentHash, StringComparison.Ordinal))
        {
            return Array.Empty<PlaytimeRepairItem>();
        }

        string gamesPath = Path.Combine(profileDirectory, "games.json");
        List<GameModel> localGames = StateStorage.Exists(gamesPath)
            ? JsonSerializer.Deserialize<List<GameModel>>(StateStorage.ReadAllText(gamesPath)) ?? new List<GameModel>()
            : new List<GameModel>();
        List<HistoricalObservation> observations = CollectHistoricalObservations(dataFolder, profileDirectory, profileId);
        Dictionary<int, (long Minutes, DateTime? LastPlayed)> steamGames = ReadOfficialSteamGames(profileDirectory);

        var repaired = InspectAndRepairCore(
            localGames,
            appliedHistory,
            observations,
            steamGames,
            profileCreated,
            out bool gamesChanged,
            out _);

        if (gamesChanged && localGames.Count > 0)
        {
            EnsureExplicitGameIds(localGames);
            pendingWrites[gamesPath] = JsonSerializer.Serialize(localGames, JsonOptions);
        }

        var marker = existing ?? new RepairMarkerDocument();
        marker.Version = CurrentRepairVersion;
        marker.LocalCompleted = true;
        marker.LastRemoteHashChecked = remoteContentHash ?? "";
        marker.CompletedUtc = DateTime.UtcNow;
        if (repaired.Count > 0)
            marker.RepairedGames.AddRange(repaired);
        pendingWrites[markerPath] = JsonSerializer.Serialize(marker, JsonOptions);
        return repaired;
    }

    public static PlaytimeRepairItem ReducePlaytimeManual(
        string dataFolder,
        string profileId,
        string targetId,
        bool isHistoryEntry,
        long newMinutes,
        Func<bool> isCurrentSession)
    {
        if (newMinutes < 0)
            throw new ArgumentOutOfRangeException(nameof(newMinutes), "O tempo ajustado não pode ser negativo.");
        if (!isCurrentSession())
            throw new OperationCanceledException();

        string profileDirectory = Path.Combine(dataFolder, "users", profileId);
        string gamesPath = Path.Combine(profileDirectory, "games.json");
        string historyPath = Path.Combine(profileDirectory, "game-history.json");
        var snapshot = StateStorage.ReadSnapshot(new[] { gamesPath, historyPath });

        List<GameModel> games = snapshot.Documents[gamesPath] is string gamesJson
            ? JsonSerializer.Deserialize<List<GameModel>>(gamesJson)
              ?? throw new InvalidDataException("Biblioteca inválida.")
            : new List<GameModel>();
        List<GameHistoryEntry> history = snapshot.Documents[historyPath] is string historyJson
            ? JsonSerializer.Deserialize<List<GameHistoryEntry>>(historyJson)
              ?? throw new InvalidDataException("Histórico inválido.")
            : new List<GameHistoryEntry>();

        GameHistoryEntry? targetHistory = null;
        GameModel? targetGame = null;
        if (isHistoryEntry)
        {
            targetHistory = history.FirstOrDefault(h => h.Id == targetId);
            if (targetHistory == null)
                throw new InvalidOperationException("Registro do histórico não encontrado.");
            targetGame = FindMatchingLibraryGame(games, targetHistory);
        }
        else
        {
            targetGame = games.FirstOrDefault(g => g.Id == targetId);
            if (targetGame == null)
                throw new InvalidOperationException("Jogo da biblioteca não encontrado.");
            targetHistory = FindMatchingHistoryEntry(history, targetGame);
        }

        long currentMinutes = Math.Max(targetHistory?.TotalPlaytimeMinutes ?? 0, targetGame?.TotalPlaytimeMinutes ?? 0);
        if (currentMinutes <= 0)
            throw new InvalidOperationException("Este jogo não possui horas registradas para reduzir.");
        if (newMinutes >= currentMinutes)
            throw new InvalidOperationException("Só é permitido reduzir um tempo corrompido para um valor menor que o atual.");

        string itemName = targetHistory?.Name ?? targetGame?.Name ?? "";
        string entryKey = targetHistory?.Id ?? targetGame?.Id ?? targetId;

        if (targetHistory != null)
        {
            if (newMinutes < 1)
            {
                history.RemoveAll(h => ReferenceEquals(h, targetHistory) || (!string.IsNullOrEmpty(targetHistory.Id) && h.Id == targetHistory.Id));
            }
            else
            {
                targetHistory.TotalPlaytimeMinutes = newMinutes;
                if (targetHistory.LastSessionMinutes > newMinutes)
                    targetHistory.LastSessionMinutes = (int)Math.Min(int.MaxValue, newMinutes);
            }
        }

        if (targetGame != null)
        {
            foreach (var match in FindAllMatchingLibraryGames(games, targetGame, targetHistory))
            {
                match.TotalPlaytimeMinutes = newMinutes;
                if (match.LastSessionMinutes > newMinutes)
                    match.LastSessionMinutes = (int)Math.Min(int.MaxValue, newMinutes);
                if (newMinutes == 0)
                    match.LastPlayed = DateTime.MinValue;
            }
        }

        string stamp = $"{DateTime.UtcNow:yyyyMMddTHHmmssfffZ}-before-playtime-adjust-{Guid.NewGuid().ToString("N")[..6]}";
        string backupDir = Path.Combine(profileDirectory, "sync-backups", stamp);
        var writes = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        if (snapshot.Documents[historyPath] is string originalHistory)
            writes[Path.Combine(backupDir, "game-history.json")] = originalHistory;
        if (snapshot.Documents[gamesPath] is string originalGames)
            writes[Path.Combine(backupDir, "games.json")] = originalGames;

        if (snapshot.Documents[historyPath] != null || history.Count > 0)
        {
            EnsureExplicitHistoryIds(history);
            var ordered = history
                .Where(entry => !string.IsNullOrWhiteSpace(entry.Name) && entry.TotalPlaytimeMinutes >= 1)
                .OrderByDescending(entry => entry.LastPlayed)
                .ThenBy(entry => entry.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
            writes[historyPath] = JsonSerializer.Serialize(ordered, JsonOptions);
        }

        if (snapshot.Documents[gamesPath] != null || games.Count > 0)
        {
            EnsureExplicitGameIds(games);
            writes[gamesPath] = JsonSerializer.Serialize(games, JsonOptions);
        }

        var expected = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase)
        {
            [gamesPath] = snapshot.Revisions[gamesPath],
            [historyPath] = snapshot.Revisions[historyPath]
        };

        StateStorage.ExecuteTransaction(() =>
        {
            if (!isCurrentSession()) throw new OperationCanceledException();
            StateStorage.WriteBatchIfRevision(writes, expected);
        });

        return new PlaytimeRepairItem(entryKey, itemName, currentMinutes, newMinutes, "manual-reduction");
    }

    internal static List<PlaytimeRepairItem> InspectAndRepairCore(
        List<GameModel> games,
        List<GameHistoryEntry> history,
        IReadOnlyList<HistoricalObservation> observations,
        IReadOnlyDictionary<int, (long Minutes, DateTime? LastPlayed)> steamGames,
        DateTime? profileCreated,
        out bool gamesChanged,
        out bool historyChanged)
    {
        gamesChanged = false;
        historyChanged = false;
        var repaired = new List<PlaytimeRepairItem>();

        var ambiguousNames = history
            .Select(h => (Name: NormalizeKey(h.Name), Id: IdentityBucket(h)))
            .Concat(games.Select(g => (Name: NormalizeKey(g.Name), Id: IdentityBucket(g))))
            .Where(x => x.Name.Length > 0)
            .GroupBy(x => x.Name, StringComparer.Ordinal)
            .Where(group => group.Select(x => x.Id).Where(id => id.Length > 0).Distinct(StringComparer.Ordinal).Skip(1).Any())
            .Select(group => group.Key)
            .ToHashSet(StringComparer.Ordinal);

        // 1. Collapse duplicate history rows representing the same identity without summing.
        if (history.Count > 1)
        {
            var collapsed = new List<GameHistoryEntry>(history.Count);
            foreach (var group in history.GroupBy(entry => DeduplicationKey(entry, ambiguousNames), StringComparer.Ordinal))
            {
                var items = group.ToList();
                if (items.Count == 1 || group.Key.StartsWith("unique:", StringComparison.Ordinal))
                {
                    collapsed.AddRange(items);
                    continue;
                }

                var primary = items
                    .OrderByDescending(e => !string.IsNullOrWhiteSpace(e.LibraryGameKey))
                    .ThenByDescending(e => e.SteamAppId > 0)
                    .ThenByDescending(e => e.IgdbId > 0)
                    .ThenByDescending(e => e.LastPlayed)
                    .ThenByDescending(e => e.TotalPlaytimeMinutes)
                    .First();

                foreach (var dup in items.Where(e => !ReferenceEquals(e, primary)))
                {
                    primary.TotalPlaytimeMinutes = Math.Max(primary.TotalPlaytimeMinutes, dup.TotalPlaytimeMinutes);
                    if (primary.SteamAppId <= 0 && dup.SteamAppId > 0) primary.SteamAppId = dup.SteamAppId;
                    if (primary.IgdbId <= 0 && dup.IgdbId > 0) primary.IgdbId = dup.IgdbId;
                    if (string.IsNullOrWhiteSpace(primary.LibraryGameKey) && !string.IsNullOrWhiteSpace(dup.LibraryGameKey))
                        primary.LibraryGameKey = dup.LibraryGameKey;
                    if (string.IsNullOrWhiteSpace(primary.StatisticsKey) && !string.IsNullOrWhiteSpace(dup.StatisticsKey))
                        primary.StatisticsKey = dup.StatisticsKey;
                    if (string.IsNullOrWhiteSpace(primary.OriginalCatalogTitle) && !string.IsNullOrWhiteSpace(dup.OriginalCatalogTitle))
                        primary.OriginalCatalogTitle = dup.OriginalCatalogTitle;
                    if (dup.LastPlayed > primary.LastPlayed) primary.LastPlayed = dup.LastPlayed;
                    if (primary.FirstPlayed <= DateTime.MinValue || (dup.FirstPlayed > DateTime.MinValue && dup.FirstPlayed < primary.FirstPlayed))
                        primary.FirstPlayed = dup.FirstPlayed;
                    if (string.IsNullOrWhiteSpace(primary.ShowcaseVerticalImageUrl)) primary.ShowcaseVerticalImageUrl = dup.ShowcaseVerticalImageUrl;
                    if (string.IsNullOrWhiteSpace(primary.ShowcaseVerticalLocalImage)) primary.ShowcaseVerticalLocalImage = dup.ShowcaseVerticalLocalImage;
                    if (string.IsNullOrWhiteSpace(primary.HistoryHorizontalImageUrl)) primary.HistoryHorizontalImageUrl = dup.HistoryHorizontalImageUrl;
                    if (string.IsNullOrWhiteSpace(primary.HistoryHorizontalLocalImage)) primary.HistoryHorizontalLocalImage = dup.HistoryHorizontalLocalImage;
                    if (string.IsNullOrWhiteSpace(primary.ProfileBannerImageUrl)) primary.ProfileBannerImageUrl = dup.ProfileBannerImageUrl;
                    if (string.IsNullOrWhiteSpace(primary.ProfileBannerLocalImage)) primary.ProfileBannerLocalImage = dup.ProfileBannerLocalImage;
                }

                collapsed.Add(primary);
                historyChanged = true;
            }

            if (historyChanged)
            {
                history.Clear();
                history.AddRange(collapsed);
            }
        }

        // 2. Evaluate each history entry against historical snapshots, Steam authority, and physical timeline bounds.
        foreach (GameHistoryEntry entry in history)
        {
            long before = entry.TotalPlaytimeMinutes;
            if (before < 30) continue;

            long target = before;
            string reason = "";
            long steamFloor = entry.SteamAppId > 0 && steamGames.TryGetValue(entry.SteamAppId, out var officialSteam)
                ? Math.Max(0, officialSteam.Minutes)
                : 0;

            var matchingObs = MatchObservations(entry, observations, ambiguousNames);
            if (matchingObs.Count > 0 && entry.LastPlayed > DateTime.MinValue)
            {
                var sameSession = matchingObs
                    .Where(o => o.Minutes >= 1 && o.LastPlayed > DateTime.MinValue && SameSession(o.LastPlayed, entry.LastPlayed))
                    .ToList();
                if (sameSession.Count > 0)
                {
                    long minSame = Math.Max(steamFloor, sameSession.Min(o => o.Minutes));
                    if (minSame >= 1 && before > minSame && (before >= minSame * 2 || before - minSame >= 30))
                    {
                        target = minSame;
                        reason = "snapshot-same-session";
                    }
                }

                if (target == before)
                {
                    DateTime currentUtc = ToUtcDateTime(entry.LastPlayed);
                    foreach (var earlier in matchingObs.Where(o => o.Minutes >= 1 && o.LastPlayed > DateTime.MinValue))
                    {
                        DateTime obsUtc = ToUtcDateTime(earlier.LastPlayed);
                        if (obsUtc >= currentUtc) continue;
                        long wallElapsed = (long)Math.Ceiling((currentUtc - obsUtc).TotalMinutes);
                        if (before > earlier.Minutes + wallElapsed + 15)
                        {
                            long sessionAdd = entry.LastSessionMinutes >= 1 && entry.LastSessionMinutes <= wallElapsed
                                ? entry.LastSessionMinutes
                                : Math.Min(wallElapsed, 120);
                            long candidate = Math.Max(steamFloor, earlier.Minutes + sessionAdd);
                            if (candidate >= 1 && candidate < target)
                            {
                                target = candidate;
                                reason = "snapshot-wallclock-bound";
                            }
                        }
                    }
                }
            }

            if (target == before && entry.SteamAppId > 0 && steamGames.TryGetValue(entry.SteamAppId, out var steamInfo) && steamInfo.Minutes >= 1)
            {
                long postSteamWall = 0;
                if (steamInfo.LastPlayed is { } steamLast && entry.LastPlayed > DateTime.MinValue)
                {
                    DateTime entryUtc = ToUtcDateTime(entry.LastPlayed);
                    DateTime steamUtc = ToUtcDateTime(steamLast);
                    if (entryUtc > steamUtc)
                        postSteamWall = (long)Math.Ceiling((entryUtc - steamUtc).TotalMinutes);
                }

                if (before > steamInfo.Minutes + postSteamWall + 30 && before >= steamInfo.Minutes * 2)
                {
                    long offlineAddition = postSteamWall > 0 && entry.LastSessionMinutes > 0 && entry.LastSessionMinutes <= postSteamWall
                        ? entry.LastSessionMinutes
                        : 0;
                    long candidate = steamInfo.Minutes + offlineAddition;
                    if (candidate >= 1 && candidate < target)
                    {
                        target = candidate;
                        reason = "steam-authority";
                    }
                }
            }

            GameModel? linkedGame = FindMatchingLibraryGame(games, entry);
            if (target == before && entry.SteamAppId <= 0)
            {
                DateTime? earliestAnchor = EarliestCredibleAnchor(profileCreated, entry.FirstPlayed, linkedGame?.DateAdded);
                if (earliestAnchor.HasValue)
                {
                    DateTime anchorUtc = ToUtcDateTime(earliestAnchor.Value);
                    DateTime endUtc = entry.LastPlayed > DateTime.MinValue && ToUtcDateTime(entry.LastPlayed) > anchorUtc
                        ? ToUtcDateTime(entry.LastPlayed)
                        : DateTime.UtcNow;
                    long spanMinutes = Math.Max(0, (long)Math.Ceiling((endUtc - anchorUtc).TotalMinutes));
                    long maxPhysical = spanMinutes + 24 * 60;
                    if (before > maxPhysical)
                    {
                        long fallback = entry.LastSessionMinutes >= 1 && entry.LastSessionMinutes <= maxPhysical
                            ? entry.LastSessionMinutes
                            : Math.Max(60, spanMinutes > 0 ? spanMinutes : 60);
                        if (fallback < target)
                        {
                            target = fallback;
                            reason = "physical-lifetime-bound";
                        }
                    }
                }
            }

            if (target < before && target >= 1)
            {
                entry.TotalPlaytimeMinutes = target;
                if (entry.LastSessionMinutes > target)
                    entry.LastSessionMinutes = (int)Math.Min(int.MaxValue, target);
                historyChanged = true;
                repaired.Add(new PlaytimeRepairItem(entry.Id, entry.Name, before, target, reason));

                foreach (var match in FindAllMatchingLibraryGames(games, linkedGame, entry))
                {
                    if (match.TotalPlaytimeMinutes > target)
                    {
                        match.TotalPlaytimeMinutes = target;
                        if (match.LastSessionMinutes > target)
                            match.LastSessionMinutes = (int)Math.Min(int.MaxValue, target);
                        gamesChanged = true;
                    }
                }
            }
        }

        // 3. Also inspect standalone library entries that might not yet have a history row.
        foreach (GameModel game in games.Where(g => g.TotalPlaytimeMinutes >= 30))
        {
            if (FindMatchingHistoryEntry(history, game) != null) continue;
            int appId = LibrarySteamId(game);
            if (appId > 0 && steamGames.TryGetValue(appId, out var steamInfo) && steamInfo.Minutes >= 1)
            {
                long postSteamWall = 0;
                if (steamInfo.LastPlayed is { } steamLast && game.LastPlayed > DateTime.MinValue)
                {
                    DateTime gameUtc = ToUtcDateTime(game.LastPlayed);
                    DateTime steamUtc = ToUtcDateTime(steamLast);
                    if (gameUtc > steamUtc)
                        postSteamWall = (long)Math.Ceiling((gameUtc - steamUtc).TotalMinutes);
                }

                if (game.TotalPlaytimeMinutes > steamInfo.Minutes + postSteamWall + 30 &&
                    game.TotalPlaytimeMinutes >= steamInfo.Minutes * 2)
                {
                    long before = game.TotalPlaytimeMinutes;
                    long target = steamInfo.Minutes + (postSteamWall > 0 && game.LastSessionMinutes > 0 && game.LastSessionMinutes <= postSteamWall ? game.LastSessionMinutes : 0);
                    game.TotalPlaytimeMinutes = target;
                    if (game.LastSessionMinutes > target)
                        game.LastSessionMinutes = (int)Math.Min(int.MaxValue, target);
                    gamesChanged = true;
                    repaired.Add(new PlaytimeRepairItem(game.Id, game.Name, before, target, "steam-library-authority"));
                }
            }
        }

        return repaired;
    }

    private static RepairMarkerDocument? ReadMarkerOrThrow(string markerPath)
    {
        if (!StateStorage.Exists(markerPath)) return null;
        string json = StateStorage.ReadAllText(markerPath);
        return JsonSerializer.Deserialize<RepairMarkerDocument>(json, JsonOptions)
               ?? throw new InvalidDataException("Marcador de reparo de horas inválido.");
    }

    private static DateTime? TryReadProfileCreatedDate(string? userJson)
    {
        if (string.IsNullOrWhiteSpace(userJson)) return null;
        using var doc = JsonDocument.Parse(userJson);
        foreach (var prop in doc.RootElement.EnumerateObject())
        {
            if (prop.Name.Equals("DateCreated", StringComparison.OrdinalIgnoreCase) &&
                prop.Value.ValueKind == JsonValueKind.String &&
                prop.Value.TryGetDateTime(out DateTime created) &&
                created > new DateTime(2020, 1, 1))
            {
                return created;
            }
        }
        return null;
    }

    private static Dictionary<int, (long Minutes, DateTime? LastPlayed)> ReadOfficialSteamGames(string profileDirectory)
    {
        var result = new Dictionary<int, (long Minutes, DateTime? LastPlayed)>();
        string path = Path.Combine(profileDirectory, "steam-games.json");
        if (!StateStorage.Exists(path)) return result;
        try
        {
            using var doc = JsonDocument.Parse(StateStorage.ReadAllText(path));
            if (doc.RootElement.ValueKind != JsonValueKind.Array) return result;
            foreach (var item in doc.RootElement.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object) continue;
                int appId = GetInt32(item, "AppId");
                long minutes = GetInt64(item, "PlaytimeMinutes");
                long unix = GetInt64(item, "LastPlayedUnix");
                if (appId <= 0 || minutes <= 0) continue;
                DateTime? lastPlayed = unix > 0 && unix <= DateTimeOffset.MaxValue.ToUnixTimeSeconds()
                    ? DateTimeOffset.FromUnixTimeSeconds(unix).LocalDateTime
                    : null;
                if (!result.TryGetValue(appId, out var prev) || minutes > prev.Minutes)
                    result[appId] = (minutes, lastPlayed);
            }
        }
        catch (JsonException) { }
        return result;
    }

    private static List<HistoricalObservation> CollectHistoricalObservations(
        string dataFolder,
        string profileDirectory,
        string profileId)
    {
        var observations = new List<HistoricalObservation>();
        string syncBackups = Path.Combine(profileDirectory, "sync-backups");
        try
        {
            foreach (string docPath in StateStorage.EnumerateDocuments(syncBackups, "*"))
            {
                string folderName = Path.GetFileName(Path.GetDirectoryName(docPath) ?? "") ?? "";
                if (folderName.Contains("before-playtime-repair", StringComparison.OrdinalIgnoreCase) ||
                    folderName.Contains("before-playtime-adjust", StringComparison.OrdinalIgnoreCase))
                    continue;

                string fileName = Path.GetFileName(docPath);
                if (fileName.Equals("game-history.json", StringComparison.OrdinalIgnoreCase))
                    TryCollectHistoryJson(StateStorage.ReadAllText(docPath), observations);
                else if (fileName.Equals("cloud-profile.json", StringComparison.OrdinalIgnoreCase))
                    TryCollectCloudProfileJson(StateStorage.ReadAllText(docPath), observations);
            }
        }
        catch (Exception) { }

        foreach (string candidate in new[]
                 {
                     Path.Combine(profileDirectory, "game-history.json.bak"),
                     Path.Combine(profileDirectory, "profile-sync-base.json"),
                     Path.Combine(profileDirectory, "profile-sync-base.json.bak")
                 })
        {
            try
            {
                if (!StateStorage.Exists(candidate)) continue;
                string content = StateStorage.ReadAllText(candidate);
                if (candidate.Contains("game-history.json", StringComparison.OrdinalIgnoreCase))
                    TryCollectHistoryJson(content, observations);
                else
                    TryCollectCloudProfileJson(content, observations);
            }
            catch (Exception) { }
        }

        try
        {
            if (StateStorage.Exists(Path.Combine(profileDirectory, "games.json.bak")))
                TryCollectGamesJson(StateStorage.ReadAllText(Path.Combine(profileDirectory, "games.json.bak")), observations);
        }
        catch (Exception) { }

        string legacyBackupsRoot = Path.Combine(dataFolder, "storage", "legacy-backups");
        if (Directory.Exists(legacyBackupsRoot))
        {
            try
            {
                foreach (string dir in Directory.EnumerateDirectories(legacyBackupsRoot))
                {
                    string legacyUserDir = Path.Combine(dir, "users", profileId);
                    string legacyHistory = Path.Combine(legacyUserDir, "game-history.json");
                    if (System.IO.File.Exists(legacyHistory))
                        TryCollectHistoryJson(System.IO.File.ReadAllText(legacyHistory), observations);
                    string legacyGames = Path.Combine(legacyUserDir, "games.json");
                    if (System.IO.File.Exists(legacyGames))
                        TryCollectGamesJson(System.IO.File.ReadAllText(legacyGames), observations);
                }
            }
            catch (Exception) { }
        }

        return observations;
    }

    private static void TryCollectHistoryJson(string json, List<HistoricalObservation> target)
    {
        if (string.IsNullOrWhiteSpace(json)) return;
        try
        {
            var entries = JsonSerializer.Deserialize<List<GameHistoryEntry>>(json, JsonOptions);
            if (entries == null) return;
            foreach (var e in entries)
            {
                if (e.TotalPlaytimeMinutes < 1) continue;
                string local = !string.IsNullOrWhiteSpace(e.StatisticsKey) ? e.StatisticsKey : e.LibraryGameKey;
                target.Add(new HistoricalObservation(
                    e.SteamAppId,
                    e.IgdbId,
                    HashLocalKey(local),
                    NormalizeKey(e.Name),
                    e.TotalPlaytimeMinutes,
                    e.LastPlayed));
            }
        }
        catch (JsonException) { }
    }

    private static void TryCollectGamesJson(string json, List<HistoricalObservation> target)
    {
        if (string.IsNullOrWhiteSpace(json)) return;
        try
        {
            var games = JsonSerializer.Deserialize<List<GameModel>>(json, JsonOptions);
            if (games == null) return;
            foreach (var g in games)
            {
                if (g.TotalPlaytimeMinutes < 1) continue;
                string local = !string.IsNullOrWhiteSpace(g.StatisticsKey) ? g.StatisticsKey : g.Id;
                target.Add(new HistoricalObservation(
                    LibrarySteamId(g),
                    g.IgdbId,
                    HashLocalKey(local),
                    NormalizeKey(g.Name),
                    g.TotalPlaytimeMinutes,
                    g.LastPlayed));
            }
        }
        catch (JsonException) { }
    }

    private static void TryCollectCloudProfileJson(string json, List<HistoricalObservation> target)
    {
        if (string.IsNullOrWhiteSpace(json)) return;
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return;
            foreach (var prop in doc.RootElement.EnumerateObject())
            {
                if (!prop.Name.Equals("games", StringComparison.OrdinalIgnoreCase) ||
                    prop.Value.ValueKind != JsonValueKind.Array) continue;
                foreach (var g in prop.Value.EnumerateArray())
                {
                    if (g.ValueKind != JsonValueKind.Object) continue;
                    long seconds = GetInt64(g, "totalPlaytimeSeconds");
                    if (seconds < 60) continue;
                    int steamId = GetInt32(g, "steamAppId");
                    long igdbId = GetInt64(g, "igdbId");
                    string key = GetString(g, "gameKey");
                    string name = GetString(g, "name");
                    DateTime lastPlayed = DateTime.MinValue;
                    foreach (var field in g.EnumerateObject())
                    {
                        if (field.Name.Equals("lastPlayedUtc", StringComparison.OrdinalIgnoreCase) &&
                            field.Value.ValueKind == JsonValueKind.String &&
                            DateTimeOffset.TryParse(field.Value.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var dto))
                        {
                            lastPlayed = dto.LocalDateTime;
                            break;
                        }
                    }

                    string localKey = key.StartsWith("local:", StringComparison.Ordinal) ? key : "";
                    target.Add(new HistoricalObservation(
                        steamId,
                        igdbId,
                        localKey,
                        NormalizeKey(name.Length > 0 ? name : key),
                        seconds / 60,
                        lastPlayed));
                }
            }
        }
        catch (JsonException) { }
    }

    private static List<HistoricalObservation> MatchObservations(
        GameHistoryEntry entry,
        IReadOnlyList<HistoricalObservation> observations,
        HashSet<string> ambiguousNames)
    {
        string entryLocal = HashLocalKey(!string.IsNullOrWhiteSpace(entry.StatisticsKey) ? entry.StatisticsKey : entry.LibraryGameKey);
        string entryName = NormalizeKey(entry.Name);
        var matches = new List<HistoricalObservation>();
        foreach (var obs in observations)
        {
            if (entry.SteamAppId > 0 && obs.SteamAppId > 0 && entry.SteamAppId != obs.SteamAppId) continue;
            if (entry.IgdbId > 0 && obs.IgdbId > 0 && entry.IgdbId != obs.IgdbId) continue;

            if (entry.SteamAppId > 0 && obs.SteamAppId == entry.SteamAppId)
            {
                matches.Add(obs);
                continue;
            }
            if (entry.IgdbId > 0 && obs.IgdbId == entry.IgdbId)
            {
                matches.Add(obs);
                continue;
            }
            if (entryLocal.Length > 0 && obs.LocalIdentity == entryLocal)
            {
                matches.Add(obs);
                continue;
            }
            if (entryName.Length > 0 && !ambiguousNames.Contains(entryName) && obs.NormalizedName == entryName &&
                (obs.SteamAppId == 0 || entry.SteamAppId == obs.SteamAppId) &&
                (obs.IgdbId == 0 || entry.IgdbId == obs.IgdbId))
            {
                matches.Add(obs);
            }
        }
        return matches;
    }

    private static string DeduplicationKey(GameHistoryEntry entry, HashSet<string> ambiguousNames)
    {
        if (entry.SteamAppId > 0) return "steam:" + entry.SteamAppId;
        if (entry.IgdbId > 0) return "igdb:" + entry.IgdbId;
        string local = !string.IsNullOrWhiteSpace(entry.StatisticsKey) ? entry.StatisticsKey : entry.LibraryGameKey;
        if (!string.IsNullOrWhiteSpace(local)) return HashLocalKey(local);
        string norm = NormalizeKey(entry.Name);
        if (norm.Length > 0 && !ambiguousNames.Contains(norm)) return "name:" + norm;
        return "unique:" + (string.IsNullOrWhiteSpace(entry.Id) ? Guid.NewGuid().ToString("N") : entry.Id);
    }

    private static string IdentityBucket(GameHistoryEntry entry)
    {
        if (entry.SteamAppId > 0) return "steam:" + entry.SteamAppId;
        if (entry.IgdbId > 0) return "igdb:" + entry.IgdbId;
        return "";
    }

    private static string IdentityBucket(GameModel game)
    {
        int steam = LibrarySteamId(game);
        if (steam > 0) return "steam:" + steam;
        if (game.IgdbId > 0) return "igdb:" + game.IgdbId;
        return "";
    }

    private static string HashLocalKey(string? local)
    {
        if (string.IsNullOrWhiteSpace(local)) return "";
        if (local.StartsWith("local:", StringComparison.Ordinal) && local.Length == 70) return local;
        return "local:" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(local)));
    }

    internal static string NormalizeKey(string? name)
        => string.IsNullOrWhiteSpace(name)
            ? ""
            : new string(name.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

    private static bool SameSession(DateTime left, DateTime right)
        => Math.Abs((ToUtcDateTime(left) - ToUtcDateTime(right)).TotalMinutes) <= 2.0;

    private static DateTime ToUtcDateTime(DateTime value)
    {
        if (value <= DateTime.MinValue) return DateTime.MinValue;
        return value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(value, DateTimeKind.Local).ToUniversalTime()
        };
    }

    private static DateTime? EarliestCredibleAnchor(DateTime? profileCreated, DateTime firstPlayed, DateTime? dateAdded)
    {
        var threshold = new DateTime(2020, 1, 1);
        var candidates = new List<DateTime>();
        if (profileCreated.HasValue && profileCreated.Value > threshold) candidates.Add(profileCreated.Value);
        if (firstPlayed > threshold) candidates.Add(firstPlayed);
        if (dateAdded.HasValue && dateAdded.Value > threshold) candidates.Add(dateAdded.Value);
        return candidates.Count == 0 ? null : candidates.Min(ToUtcDateTime);
    }

    private static int LibrarySteamId(GameModel game)
    {
        if (game.IsEmulated || !game.TargetIsCurrent) return 0;
        string target = string.IsNullOrWhiteSpace(game.LaunchCommand) ? game.LaunchUrl ?? "" : game.LaunchCommand.Trim();
        var match = Regex.Match(target, @"^steam://(?:run|rungameid)/(\d+)(?:/|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        if (match.Success && int.TryParse(match.Groups[1].Value, out int id))
            return game.LocalSteamAppId > 0 && id != game.LocalSteamAppId ? 0 : id;
        if (game.LocalSteamAppId > 0 && !target.Contains("://", StringComparison.Ordinal)) return game.LocalSteamAppId;
        return string.IsNullOrWhiteSpace(target) && string.Equals(game.Source, "Steam", StringComparison.OrdinalIgnoreCase) &&
               int.TryParse(game.Path, out id) && id > 0 ? id : 0;
    }

    private static GameModel? FindMatchingLibraryGame(List<GameModel> games, GameHistoryEntry entry)
    {
        if (!string.IsNullOrWhiteSpace(entry.LibraryGameKey))
        {
            var byKey = games.FirstOrDefault(g => g.Id == entry.LibraryGameKey);
            if (byKey != null) return byKey;
        }
        if (entry.SteamAppId > 0)
        {
            var bySteam = games.FirstOrDefault(g => LibrarySteamId(g) == entry.SteamAppId);
            if (bySteam != null) return bySteam;
        }
        if (entry.IgdbId > 0)
        {
            var byIgdb = games.FirstOrDefault(g => g.IgdbId == entry.IgdbId);
            if (byIgdb != null) return byIgdb;
        }
        return null;
    }

    private static IEnumerable<GameModel> FindAllMatchingLibraryGames(
        List<GameModel> games,
        GameModel? primary,
        GameHistoryEntry? entry)
    {
        var result = new HashSet<GameModel>();
        if (primary != null) result.Add(primary);
        if (entry != null)
        {
            foreach (var g in games)
            {
                if (!string.IsNullOrWhiteSpace(entry.LibraryGameKey) && g.Id == entry.LibraryGameKey) result.Add(g);
                else if (entry.SteamAppId > 0 && LibrarySteamId(g) == entry.SteamAppId) result.Add(g);
                else if (entry.IgdbId > 0 && g.IgdbId == entry.IgdbId) result.Add(g);
            }
        }
        else if (primary != null)
        {
            int steam = LibrarySteamId(primary);
            foreach (var g in games)
            {
                if (steam > 0 && LibrarySteamId(g) == steam) result.Add(g);
                else if (primary.IgdbId > 0 && g.IgdbId == primary.IgdbId) result.Add(g);
            }
        }
        return result;
    }

    private static GameHistoryEntry? FindMatchingHistoryEntry(List<GameHistoryEntry> history, GameModel game)
    {
        if (!string.IsNullOrWhiteSpace(game.Id))
        {
            var byKey = history.FirstOrDefault(h => h.LibraryGameKey == game.Id);
            if (byKey != null) return byKey;
        }
        int steam = LibrarySteamId(game);
        if (steam > 0)
        {
            var bySteam = history.FirstOrDefault(h => h.SteamAppId == steam);
            if (bySteam != null) return bySteam;
        }
        if (game.IgdbId > 0)
        {
            var byIgdb = history.FirstOrDefault(h => h.IgdbId == game.IgdbId);
            if (byIgdb != null) return byIgdb;
        }
        return null;
    }

    private static void EnsureExplicitHistoryIds(List<GameHistoryEntry> history)
    {
        foreach (var entry in history)
            if (string.IsNullOrWhiteSpace(entry.Id)) entry.Id = Guid.NewGuid().ToString("N");
    }

    private static void EnsureExplicitGameIds(List<GameModel> games)
    {
        foreach (var game in games)
            if (string.IsNullOrWhiteSpace(game.Id)) game.Id = Guid.NewGuid().ToString("N");
    }

    private static int GetInt32(JsonElement obj, string name)
    {
        foreach (var prop in obj.EnumerateObject())
            if (prop.Name.Equals(name, StringComparison.OrdinalIgnoreCase) && prop.Value.ValueKind == JsonValueKind.Number && prop.Value.TryGetInt32(out int v))
                return v;
        return 0;
    }

    private static long GetInt64(JsonElement obj, string name)
    {
        foreach (var prop in obj.EnumerateObject())
            if (prop.Name.Equals(name, StringComparison.OrdinalIgnoreCase) && prop.Value.ValueKind == JsonValueKind.Number && prop.Value.TryGetInt64(out long v))
                return v;
        return 0;
    }

    private static string GetString(JsonElement obj, string name)
    {
        foreach (var prop in obj.EnumerateObject())
            if (prop.Name.Equals(name, StringComparison.OrdinalIgnoreCase) && prop.Value.ValueKind == JsonValueKind.String)
                return prop.Value.GetString() ?? "";
        return "";
    }
}
