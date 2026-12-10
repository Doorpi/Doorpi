using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Doorpi;

public partial class MainWindow
{
    // Only follow metadata within the HTTPS origin the user registered.
    private static readonly HttpClient siteArtClient = new(new HttpClientHandler
    {
        AllowAutoRedirect = false, UseCookies = false, AutomaticDecompression = DecompressionMethods.All
    }) { MaxResponseContentBufferSize = 1024 * 1024 };

    private static Uri? SiteUri(Uri origin, Uri basis, string? value) =>
        !string.IsNullOrWhiteSpace(value) && Uri.TryCreate(basis, WebUtility.HtmlDecode(value), out var uri) &&
        uri.Scheme == "https" && uri.Authority == origin.Authority && uri.UserInfo.Length == 0 ? uri : null;

    private static async Task<string?> CacheSiteImageAsync(Uri? uri, string folder, string name, CancellationToken token)
    {
        if (uri == null) return null;
        using var response = await siteArtClient.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, token);
        if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > ProfilePhotoMaxBytes) return null;
        await using var stream = await response.Content.ReadAsStreamAsync(token);
        var data = await ReadProfilePhotoBytesAsync(stream, response.Content.Headers.ContentLength, null, token);
        if (!TryGetStaticProfilePhotoMime(data, out string mime)) return null;
        string extension = mime == "image/jpeg" ? ".jpg" : mime == "image/png" ? ".png" : ".webp";
        Directory.CreateDirectory(folder);
        // Content addressing also prevents simultaneous registrations overwriting each other's files.
        var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(data))[..16];
        string file = Path.Combine(folder, name + "_" + hash + extension);
        string temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await File.WriteAllBytesAsync(temp, data, token);
            File.Move(temp, file, true);
        }
        finally { File.Delete(temp); }
        return file;
    }

    private static (int Width, int Height) LargestSiteSize(string? sizes)
    {
        (int Width, int Height) best = default;
        foreach (var size in (sizes ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = size.Split('x', 'X');
            if (parts.Length == 2 && int.TryParse(parts[0], out var w) && int.TryParse(parts[1], out var h)
                && w > best.Width && h > 0) best = (w, h);
        }
        return best;
    }

    private static string? SiteField(JsonElement item, string key) =>
        item.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private async Task<(string? Icon, string? Banner)> WebsiteArtworkAsync(string url, string id)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var page) || page.Scheme != "https" || page.UserInfo.Length != 0) return default;
        string? iconFile = null, bannerFile = null;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var token = timeout.Token;
        try
        {
            string html = await siteArtClient.GetStringAsync(page, token);
            Uri? manifest = null, social = null;
            var icons = new List<(int Width, Uri Uri)>();
            var shots = new List<(Uri Uri, double Distance, int Width)>();
            foreach (Match tag in Regex.Matches(html, @"<(?:link|meta)\b[^>]{1,4096}>", RegexOptions.IgnoreCase))
            {
                var attrs = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
                foreach (Match attr in Regex.Matches(tag.Value, """([\w:-]+)\s*=\s*(?:"([^"]*)"|'([^']*)'|([^\s>]+))"""))
                    attrs[attr.Groups[1].Value] = string.Concat(attr.Groups[2].Value, attr.Groups[3].Value, attr.Groups[4].Value);
                var rel = (attrs.GetValueOrDefault("rel") ?? "").ToLowerInvariant().Split(' ');
                var link = SiteUri(page, page, attrs.GetValueOrDefault("href"));
                if (rel.Contains("manifest")) manifest ??= link;
                if (link != null && (rel.Contains("icon") || rel.Contains("apple-touch-icon"))) icons.Add((LargestSiteSize(attrs.GetValueOrDefault("sizes")).Width, link));
                if ((attrs.GetValueOrDefault("property") ?? attrs.GetValueOrDefault("name")) is "og:image" or "twitter:image")
                    social ??= SiteUri(page, page, attrs.GetValueOrDefault("content"));
            }
            if (manifest != null)
            {
                try
                {
                    using var json = JsonDocument.Parse(await siteArtClient.GetStringAsync(manifest, token));
                    if (json.RootElement.TryGetProperty("icons", out var list) && list.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var item in list.EnumerateArray())
                        {
                            if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty("src", out var src) || src.ValueKind != JsonValueKind.String) continue;
                            var uri = SiteUri(page, manifest, src.GetString());
                            if (uri == null) continue;
                            icons.Add((LargestSiteSize(SiteField(item, "sizes")).Width, uri));
                        }
                    }
                    if (json.RootElement.TryGetProperty("screenshots", out var screenshots) && screenshots.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var item in screenshots.EnumerateArray())
                        {
                            if (item.ValueKind != JsonValueKind.Object || SiteField(item, "form_factor") == "narrow") continue;
                            var uri = SiteUri(page, manifest, SiteField(item, "src"));
                            var (w, h) = LargestSiteSize(SiteField(item, "sizes"));
                            if (uri == null || (w > 0 && w <= h)) continue;
                            double distance = h > 0 ? Math.Abs((double)w / h - 16.0 / 9) :
                                SiteField(item, "form_factor") == "wide" ? 1 : 2;
                            shots.Add((uri, distance, w));
                        }
                    }
                }
                catch (Exception ex) when (ex is JsonException or HttpRequestException or InvalidOperationException) { }
            }
            foreach (var icon in icons.OrderByDescending(x => x.Width).Select(x => x.Uri).Distinct().Take(4))
            {
                try { iconFile = await CacheSiteImageAsync(icon, gridFolder, id, token); }
                catch (Exception ex) when (ex is IOException or HttpRequestException or InvalidDataException) { }
                if (iconFile != null) break;
            }
            foreach (var shot in shots.OrderBy(x => x.Distance).ThenByDescending(x => x.Width)
                .Select(x => x.Uri).Distinct().Take(3).Append(social))
            {
                try { bannerFile = await CacheSiteImageAsync(shot, heroFolder, id, token); }
                catch (Exception ex) when (ex is IOException or HttpRequestException or InvalidDataException) { }
                if (bannerFile != null) break;
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or OperationCanceledException or InvalidDataException) { }
        return (iconFile, bannerFile);
    }
}
