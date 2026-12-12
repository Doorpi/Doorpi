using Doorpi;
using Doorpi.Storage;
using System.Text.Json;

internal static class WindowsUpdateChecks
{
    private sealed class Observer : IProgress<WindowsUpdateStatus>
    {
        public List<WindowsUpdateStatus> Events { get; } = [];
        public void Report(WindowsUpdateStatus status) => Events.Add(status);
    }

    internal static async Task Run(string appData, Action<bool, string> assert)
    {
        string path = Path.Combine(appData, "updates", "windows-update-state.json");
        bool reboot = false, offline = false;
        int searches = 0;
        List<WindowsUpdateItem> available = [new() { UpdateId = "KB1" }];
        WindowsUpdateManager Start() => new(path, () => reboot, () =>
        {
            searches++;
            if (offline) throw new IOException("offline");
            return available;
        });
        void Seed(WindowsUpdateStatus status) => StateStorage.WriteAllText(path, JsonSerializer.Serialize(status));

        var manager = Start();
        assert((await manager.GetStatusAsync(false)).Status == "idle" && searches == 0, "First run started a scan.");
        var installed = await manager.DownloadAndInstallAsync((updates, _) =>
        {
            reboot = true;
            return Task.FromResult(new WindowsUpdateInstallResult
            {
                ResultCode = 2, RebootRequired = true,
                Packages = [new() { UpdateId = "KB1", ResultCode = 2, RebootRequired = true }]
            });
        });
        assert(installed.Status == "reboot-required" && installed.PackageProgress.Count == 1, "Missing restart state.");
        int before = searches;
        assert((await Start().GetStatusAsync(false)).RebootRequired && searches == before, "Prematurely cleared restart.");

        reboot = false;
        available = [];
        var observer = new Observer();
        var result = await Start().GetStatusAsync(false, observer);
        assert(observer.Events.Select(s => s.Status).SequenceEqual(["checking", "up-to-date"]),
            "Restart did not trigger an automatic check.");
        assert(observer.Events.All(s => !s.RebootRequired && s.Updates.Count == 0 && s.PackageProgress.Count == 0 &&
            s.PackageResults.Count == 0 && s.OverallPercent == 0), "Old packages leaked after restart.");
        assert(result.Status == "up-to-date" && result.Message == "Windows atualizado." &&
            (await Start().GetStatusAsync(false)).Status == "up-to-date" && searches == before + 1,
            "Successful check was not cached.");
        assert(!File.Exists(path), "Windows Update state escaped SQLite.");

        // Windows can still require a second restart. Do not infer success from the boot alone.
        reboot = true;
        installed.LastCheckedAt = DateTimeOffset.UnixEpoch;
        Seed(installed);
        before = searches;
        result = await Start().GetStatusAsync(false);
        assert(result.Status == "reboot-required" && result.RebootRequired && searches == before + 1,
            "Another required restart was lost.");
        reboot = false;
        available = [new() { UpdateId = "KB2" }];
        installed.RebootRequired = false; // Inconsistent cache from older versions.
        Seed(installed);
        result = await Start().GetStatusAsync(false);
        assert(result.Status == "available" && result.Updates.Single().UpdateId == "KB2", "Lost a pending package.");
        result.LastCheckedAt = DateTimeOffset.UnixEpoch;
        Seed(result);
        offline = true;
        result = await Start().GetStatusAsync(false);
        assert(result.Status == "error" && !result.RebootRequired, "Failed scan reported success.");
        offline = false;
        available = [];
        assert((await Start().GetStatusAsync(false)).Status == "up-to-date", "Automatic retry was lost.");
        before = searches;
        Seed(installed);
        var concurrent = Start();
        await Task.WhenAll(concurrent.GetStatusAsync(false), concurrent.GetStatusAsync(false));
        assert(searches == before + 1, "Concurrent status requests repeated the post-reboot scan.");
        Seed(new() { Status = "downloading" });
        assert((await Start().GetStatusAsync(false)).Status == "up-to-date", "Interrupted installation stayed busy.");
        available = [new() { UpdateId = "KB3" }];
        assert((await Start().GetStatusAsync(true)).Status == "available", "Manual scan skipped.");
        Console.WriteLine("PASS Windows Update restart, pending packages, failed check, recovery and SQLite cache");
    }
}
