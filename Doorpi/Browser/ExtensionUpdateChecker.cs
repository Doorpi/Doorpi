using System.Diagnostics;
using System.Net.Http;
using System.Xml.Linq;

namespace Doorpi;

internal sealed class ExtensionUpdateChecker(HttpClient client, TimeSpan timeout)
{
    private readonly object _sync = new();
    private (string Id, string Version)[] _inventory = [];
    private Task _pending = Task.CompletedTask;
    private volatile Dictionary<string, string> _latest = new();
    internal IReadOnlyDictionary<string, string> Latest => _latest;

    // Login and the browser popup may ask for the same inventory simultaneously.
    internal Task CheckAsync((string Id, string Version)[] inventory, Action notify)
    {
        lock (_sync)
        {
            if (!_pending.IsCompleted && _inventory.SequenceEqual(inventory)) return _pending;
            _inventory = inventory;
            return _pending = Task.Run(async () =>
            {
                var updates = new Dictionary<string, string>();
                await Parallel.ForEachAsync(inventory, new ParallelOptions { MaxDegreeOfParallelism = 3 },
                    async (extension, _) =>
                    {
                        try
                        {
                            using var deadline = new CancellationTokenSource(timeout);
                            string url = $"https://clients2.google.com/service/update2/crx?response=updatecheck&os=win&arch=x64&os_arch=x86_64&nacl_arch=x86-64&prod=chromecrx&prodchannel=&prodversion=999.0.0.0&acceptformat=crx2,crx3&x=id%3D{Uri.EscapeDataString(extension.Id)}%26v%3D{Uri.EscapeDataString(extension.Version)}%26installsource%3Dondemand%26uc";
                            using var request = new HttpRequestMessage(HttpMethod.Get, url);
                            request.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64)");
                            using var response = await client.SendAsync(request, deadline.Token).ConfigureAwait(false);
                            response.EnsureSuccessStatusCode();
                            string xml = await response.Content.ReadAsStringAsync(deadline.Token).ConfigureAwait(false);
                            string? available = XDocument.Parse(xml).Descendants()
                                .FirstOrDefault(x => x.Name.LocalName == "updatecheck")?.Attribute("version")?.Value;
                            if (!string.IsNullOrEmpty(available) && IsNewer(available, extension.Version))
                                lock (updates) updates[extension.Id] = available;
                        }
                        catch (Exception ex)
                        {
                            Debug.WriteLine($"[Extensions] {extension.Id}: {ex.Message}");
                        }
                    }).ConfigureAwait(false);

                lock (_sync)
                {
                    if (!ReferenceEquals(_inventory, inventory)) return;
                    _latest = updates;
                }
                notify();
            });
        }
    }

    private static bool IsNewer(string available, string current)
    {
        var next = available.Split('.').Select(int.Parse).ToArray();
        var installed = current.Split('.').Select(int.Parse).ToArray();
        for (int i = 0; i < Math.Min(next.Length, installed.Length); i++)
            if (next[i] != installed[i]) return next[i] > installed[i];
        return next.Length > installed.Length;
    }
}
