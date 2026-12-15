using Doorpi.Steam;
using Doorpi.Storage;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows.Threading;

namespace Doorpi;
public partial class MainWindow
{
    private void StartSteamCacheMonitor()
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        var processed = new Dictionary<string,DateTime>(StringComparer.OrdinalIgnoreCase);
        string priorIdentity = "";

        bool busy = false;
        string steam = GetSteamInstallPath();
        if (string.IsNullOrEmpty(steam)) steam = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam");
        string root = Path.Combine(steam, "appcache", "stats");
        timer.Tick += async (_, _) =>
        {
            if (busy || !_interactiveUserSessionStarted || string.IsNullOrWhiteSpace(currentUserId)) return;
            busy = true;
            try
            {
                var active = CurrentTrophySession();
                if (active.App <= 0 || !active.Official || !CatalogOwnerMatches || _registeredSteamGames.Count == 0) return;
                string owner = currentUserId;
                long generation = _themeProfileGeneration;
                string directory = Path.Combine(dataFolder, "users", ProfileSync.GoogleOAuthClient.SafeProfileId(owner));
                var session = _localSession;
                if (session == null || !_registeredSteamGames.TryGetValue(active.App, out var selected)) return;
                string identity = owner + "/" + generation + "/" + selected.EvidenceKey;
                if (priorIdentity != identity) { processed.Clear(); priorIdentity = identity; }
                var revisions = StateStorage.ReadRevisions(new[] { "user.json", "games.json", "steam-session.json" }
                    .Select(key => Path.Combine(directory, key)));
                // Steam login is optional. When linked we can select that account's
                // cache. Otherwise only accept fresh unlocks in one active session.
                string account = TryReadSteamSession(directory)?.SteamId ?? "";
                string prefix = ulong.TryParse(account, out var steamId) ? ((uint)steamId).ToString() : "*";
                int app = active.App;
                string? changedFile = null;
                DateTime changedTime = default;
                var observed = await Task.Run(() =>
                {
                    var changes = new Dictionary<string,long>(StringComparer.Ordinal);
                    string schema = Path.Combine(root, $"UserGameStatsSchema_{app}.bin");
                    if (!File.Exists(schema)) return changes;
                    foreach (var file in new DirectoryInfo(root).EnumerateFiles($"UserGameStats_{prefix}_{app}.bin"))
                    {
                        if (processed.GetValueOrDefault(file.Name) == file.LastWriteTimeUtc) continue;
                        if (!uint.TryParse(file.Name.Split('_')[1], out uint player) || player == 0) continue;
                        var time = file.LastWriteTimeUtc;
                        var items = SteamCachedAchievements.ReadUnlocked(file.FullName, schema, app)
                            .Where(item => session.HasSessionTimestamp(item.UnlockTimeUnix)).ToList();
                        if (items.Count == 0) { processed[file.Name] = time; continue; }
                        if (changes.Count > 0) return new Dictionary<string,long>(); // ambiguous Windows session
                        changedFile = file.Name;
                        changedTime = time;
                        foreach (var item in items) changes.TryAdd(item.ApiName, item.UnlockTimeUnix);
                    }
                    return changes;
                });
                if (observed.Count == 0 || !CatalogOwnerMatches || !IsCurrentSession(owner, generation) ||
                    session != _localSession || active != CurrentTrophySession()) return;
                var catalog = ProfileTrophyGames(directory, ReadSteamPresentation(directory, generation))
                    .Find(game => game.AppId == app);
                if (catalog == null) return; // retry when the local catalog is available
                var earned = catalog.Achievements.Where(a => a.Unlocked).Select(a => a.ApiName).ToHashSet(StringComparer.Ordinal);
                var fresh = catalog.Achievements.Where(a => !earned.Contains(a.ApiName) && observed.ContainsKey(a.ApiName))
                    .Select(a => a.ApiName).ToHashSet(StringComparer.Ordinal);
                if (fresh.Count == 0)
                {
                    if (changedFile != null) processed[changedFile] = changedTime;
                    return;
                }
                string ledgerPath = LocalTrophyLedger(directory);
                var expected = new Dictionary<string,long>(revisions) { [ledgerPath] = StateStorage.GetRevision(ledgerPath) };
                var ledger = ReadLocalTrophies(ledgerPath);
                foreach (var key in fresh) ledger.TryAdd(app + "/" + key, observed[key]);
                StateStorage.WriteBatchIfRevision(new Dictionary<string,string?> { [ledgerPath] = JsonSerializer.Serialize(ledger) }, expected);
                if (changedFile != null) processed[changedFile] = changedTime;
                ScheduleProfileSync(owner);
                ScheduleSocialSync(owner);
                PublishTrophyChange(owner);
                if (ReachedFullTrophySet(catalog, earned, fresh, fresh)) ShowLocalPlatinum(selected.Name);
            }
            catch (Exception ex) { Debug.WriteLine("[Steam cache] " + ex.Message); }
            finally { busy = false; }
        };
        timer.Start();
        Closed += (_, _) => timer.Stop();
    }

    private void PublishTrophyChange(string owner)
    {
        PostProfileSyncMessage(new { type = "doorpiTrophiesChanged", profileId = owner });
        ScheduleCredentialSync(owner);
    }
}
