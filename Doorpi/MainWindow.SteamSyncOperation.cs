using System.IO;
using System.Text.Json;
using Doorpi.Storage;
using Doorpi.Steam;
namespace Doorpi;
public partial class MainWindow
{
    private sealed class SteamSyncOperation
    {
        public bool Pending { get; set; }
        public string Account { get; set; } = "";
        public string Message { get; set; } = "";
        public string Error { get; set; } = "";
        public string Phase { get; set; } = "";
        public int Current { get; set; }
        public int Total { get; set; }
        public int Percent { get; set; }
        public bool FirstSync { get; set; }
        public DateTimeOffset UpdatedUtc { get; set; }
        public DateTimeOffset? RetryAt { get; set; }
        public bool Personal { get; set; }
    }
    private sealed class SteamRefreshQueue
    {
        public string Account { get; set; } = "";
        public DateTimeOffset LastDiscovery { get; set; }
        public DateTimeOffset LastFull { get; set; }

    }

    private readonly System.Windows.Threading.DispatcherTimer _steamRefreshTimer = new();
    private bool _steamRefreshRunning;
    private void ScheduleSteamRefresh(TimeSpan delay)
    {
        _steamRefreshTimer.Stop();
        _steamRefreshTimer.Tick -= OnSteamRefreshTick;
        _steamRefreshTimer.Tick += OnSteamRefreshTick;
        _steamRefreshTimer.Interval = delay < TimeSpan.FromSeconds(1) ? TimeSpan.FromSeconds(1) : delay;
        _steamRefreshTimer.Start();
    }
    private static SteamRefreshQueue ReadRefreshQueue(string path, string account)
    {
        var queue = StateStorage.Exists(path)
            ? JsonSerializer.Deserialize<SteamRefreshQueue>(StateStorage.ReadAllText(path)) ?? throw new InvalidDataException("Fila Steam inválida.")
            : new SteamRefreshQueue();
        return queue.Account == account ? queue : new SteamRefreshQueue { Account = account, LastFull = DateTimeOffset.UtcNow };
    }
    private async void OnSteamRefreshTick(object? sender, EventArgs args)
        => await ProcessSteamRefreshAsync();

    private async Task ProcessSteamRefreshAsync()
    {
        _steamRefreshTimer.Stop();
        if (_steamRefreshRunning) { ScheduleSteamRefresh(TimeSpan.FromSeconds(15)); return; }
        string owner = currentUserId;
        if (string.IsNullOrWhiteSpace(owner)) return;
        _steamRefreshRunning = true;
        try
        {
            string directory = Path.Combine(dataFolder, "users", ProfileSync.GoogleOAuthClient.SafeProfileId(owner));
            var connection = TryReadSteamSession(directory);
            string? account = connection?.SteamId;
            bool personal = connection?.Personal == true;
            var interval = TimeSpan.FromHours(personal ? 2 : 6);
            if (string.IsNullOrEmpty(account)) return;
            long sessionRevision = StateStorage.GetRevision(SteamProfileStore.SessionPath(directory));
            var pending = ReadSteamOperation(directory);
            if (pending?.Account == account && pending.Personal == personal && pending.Error == "personalKey") return;
            if (pending?.Account == account && pending.Personal == personal && pending.RetryAt is { } retryAt && retryAt > DateTimeOffset.UtcNow)
            {
                ScheduleSteamRefresh(retryAt - DateTimeOffset.UtcNow);
                return;
            }
            if (IsGameplayBackgroundMode || _gameIsRunningAndDoorpiHidden || _gameIsMinimized || _steamImportGate.CurrentCount == 0)
            { ScheduleSteamRefresh(TimeSpan.FromSeconds(30)); return; }
            string path = Path.Combine(directory, "steam-refresh-queue.json");
            long revision = StateStorage.GetRevision(path);
            long generation = _themeProfileGeneration;
            var queue = ReadRefreshQueue(path, account);
            var now = DateTimeOffset.UtcNow;
            bool full = pending?.Pending == true && pending.Account == account || now - queue.LastFull >= TimeSpan.FromDays(7);
            if (!full && now - queue.LastDiscovery < interval)
            {
                ScheduleSteamRefresh(queue.LastDiscovery + interval - now);
                return;
            }
            bool success = false;
            using var request = JsonDocument.Parse(JsonSerializer.Serialize(new { account }));
            await TryHandleSteamProfileMessageAsync("steamImport", request.RootElement, ok => success = ok, !full);
            if (!IsCurrentSession(owner, generation) || StateStorage.GetRevision(SteamProfileStore.SessionPath(directory)) != sessionRevision) { ScheduleSteamRefresh(TimeSpan.FromSeconds(10)); return; }
            if (!success) { ScheduleSteamRefresh(TimeSpan.FromMinutes(10)); return; }
            queue.LastDiscovery = now;
            if (full) queue.LastFull = now;
            StateStorage.WriteBatchIfRevision(new Dictionary<string,string?> { [path] = JsonSerializer.Serialize(queue) },
                new Dictionary<string,long> { [path] = revision, [SteamProfileStore.SessionPath(directory)] = sessionRevision });
            ScheduleSteamRefresh(TimeSpan.FromSeconds(3));
        }
        catch (StorageConflictException) { ScheduleSteamRefresh(TimeSpan.FromSeconds(1)); }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine("[Steam] Refresh deferred: " + ex.GetType().Name);
            ScheduleSteamRefresh(TimeSpan.FromMinutes(10));
        }
        finally { _steamRefreshRunning = false; }
    }
    private static SteamSyncOperation? ReadSteamOperation(string directory)
    {
        string path = Path.Combine(directory, "steam-sync-operation.json");
        if (!SteamProfileStore.HasSession(directory) || !StateStorage.Exists(path)) return null;
        return JsonSerializer.Deserialize<SteamSyncOperation>(StateStorage.ReadAllText(path)) ??
            throw new InvalidDataException("Sincronização Steam ilegível.");
    }

    private void NotifySteamOperation(string owner, string message, bool pending)
        => PostProfileSyncMessage(new { type = "doorpiNotification", id = "steam-import-" + owner, category = "profile-sync", profileId = owner, title = pending ? "Sincronizando Steam" : "Sincronização Steam", message, persistent = true });
    private void ResumePendingSteamImport(string owner)
    {
        if (!string.IsNullOrWhiteSpace(owner) && currentUserId == owner) ScheduleSteamRefresh(TimeSpan.FromSeconds(10));
    }
}
