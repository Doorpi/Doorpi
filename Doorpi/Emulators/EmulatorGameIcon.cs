using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Doorpi.Emulators;

// Only local, title-specific sources. Never ask the shell for the ROM's file association.
internal static class EmulatorGameIcon
{
    private const int MaxBytes = 4 * 1024 * 1024;

    internal static bool Refresh(GameModel game, string catalog, string executable, string titleId, string roaming,
        Func<string, string[], byte[]?> readIso)
    {
        if (!game.IsEmulated) return false;
        string? key = null;
        string icon = "";
        try
        {
            foreach (var path in Candidates(catalog, game.RomPath, executable, titleId, roaming))
            {
                var file = new FileInfo(path);
                if (!file.Exists || file.Length == 0) continue;
                var stamp = $"{catalog}|{file.FullName}|{file.Length}|{file.LastWriteTimeUtc.Ticks}";
                var candidate = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(stamp)))[..24];
                if (game.EmulatorIconKey == candidate && game.IconBase64.Length > 0) return false;
                try
                {
                    var bytes = Read(file, catalog, readIso);
                    if (bytes == null || bytes.Length is 0 or > MaxBytes) continue;
                    icon = Thumbnail(bytes);
                    if (icon.Length == 0) continue;
                    key = candidate;
                    break;
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException
                    or NotSupportedException or FormatException or ArgumentException or InvalidOperationException
                    or System.Runtime.InteropServices.COMException or OverflowException)
                {
                    // A corrupt or incomplete optional icon must not interrupt the library scan.
                }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
        if (game.EmulatorIconKey == key && game.IconBase64 == icon) return false;
        game.EmulatorIconKey = key;
        game.IconBase64 = icon;
        return true;
    }

    private static IEnumerable<string> Candidates(string catalog, string rom, string executable, string id, string roaming)
    {
        if (catalog is "eden" or "yuzu" or "lichii" or "ryujinx")
        {
            if (id.Length != 16 || !id.All(Uri.IsHexDigit)) yield break;
            id = id.ToUpperInvariant();
            var roots = new List<string>();
            if (Path.GetDirectoryName(executable) is { Length: > 0 } dir)
                roots.Add(Path.Combine(dir, catalog == "ryujinx" ? "portable" : "user"));
            if (roaming.Length > 0) roots.Add(Path.Combine(roaming, catalog));
            foreach (var root in roots.Where(Directory.Exists))
            {
                if (catalog == "ryujinx")
                {
                    string gui = Path.Combine(root, "games", id.ToLowerInvariant(), "gui");
                    yield return Path.Combine(gui, "icon.png");
                    yield return Path.Combine(gui, "icon.jpg");
                    continue;
                }
                foreach (var folder in new[] { Path.Combine(root, "icons"), Path.Combine(root, "config", "icons") })
                {
                    if (!Directory.Exists(folder)) continue;
                    yield return Path.Combine(folder, $"{catalog}-{id}.ico");
                    if (catalog != "yuzu") yield return Path.Combine(folder, $"yuzu-{id}.ico");
                    yield return Path.Combine(folder, id + ".ico");
                    yield return Path.Combine(folder, id + ".png");
                }
                yield return Path.Combine(root, "cache", "game_list", id + ".icon.png");
                yield return Path.Combine(root, "cache", "game_list", id + ".icon.jpg");
            }
            yield break;
        }
        var extension = Path.GetExtension(rom).ToLowerInvariant();
        if (catalog == "ppsspp" && extension is ".iso" or ".pbp" ||
            catalog == "rpcs3" && extension == ".iso" ||
            catalog == "vita3k" && extension is ".vpk" or ".zip")
        {
            yield return rom;
            yield break;
        }
        if (catalog is not ("rpcs3" or "shadps4" or "vita3k")) yield break;
        var parent = Directory.GetParent(rom);
        for (int i = 0; parent != null && i < 4; i++, parent = parent.Parent)
        {
            string metadata = catalog == "rpcs3" ? parent.FullName : Path.Combine(parent.FullName, "sce_sys");
            if (!File.Exists(Path.Combine(metadata, "param.sfo"))) continue;
            yield return Path.Combine(metadata, "icon0.png");
            yield break;
        }
    }

    private static byte[]? Read(FileInfo file, string catalog, Func<string, string[], byte[]?> readIso)
    {
        switch (file.Extension.ToLowerInvariant())
        {
            case ".iso":
                return readIso(file.FullName, [catalog == "rpcs3" ? "PS3_GAME" : "PSP_GAME", "ICON0.PNG"]);
            case ".pbp":
                using (var stream = file.OpenRead())
                {
                    Span<byte> header = stackalloc byte[20];
                    stream.ReadExactly(header);
                    if (!header[..4].SequenceEqual("\0PBP"u8)) return null;
                    int start = BinaryPrimitives.ReadInt32LittleEndian(header[12..]);
                    int end = BinaryPrimitives.ReadInt32LittleEndian(header[16..]);
                    if (start < 40 || end <= start || end - start > MaxBytes || end > stream.Length) return null;
                    stream.Position = start;
                    return ReadBytes(stream, end - start);
                }
            case ".vpk":
            case ".zip":
                using (var archive = ZipFile.OpenRead(file.FullName))
                {
                    var entry = archive.Entries.FirstOrDefault(e =>
                        e.FullName.Equals("sce_sys/icon0.png", StringComparison.OrdinalIgnoreCase));
                    if (entry == null || entry.Length is <= 0 or > MaxBytes) return null;
                    using var stream = entry.Open();
                    return ReadBytes(stream, (int)entry.Length);
                }
            default:
                if (file.Length > MaxBytes) return null;
                using (var stream = file.OpenRead()) return ReadBytes(stream, (int)file.Length);
        }
    }

    private static byte[] ReadBytes(Stream stream, int size)
    {
        var bytes = new byte[size];
        stream.ReadExactly(bytes);
        return bytes;
    }

    private static string Thumbnail(byte[] bytes)
    {
        using var input = new MemoryStream(bytes, writable: false);
        var decoder = BitmapDecoder.Create(input, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnDemand);
        if (decoder is not (PngBitmapDecoder or JpegBitmapDecoder or IconBitmapDecoder)) return "";
        BitmapSource? image = decoder.Frames.Where(f => f.PixelWidth is >= 16 and <= 2048 && f.PixelHeight is >= 16 and <= 2048)
            .OrderByDescending(f => f.PixelWidth).FirstOrDefault();
        if (image == null) return "";
        double scale = 96d / Math.Max(image.PixelWidth, image.PixelHeight);
        if (scale < 1) image = new TransformedBitmap(image, new ScaleTransform(scale, scale));
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var png = new MemoryStream();
        encoder.Save(png);
        return Convert.ToBase64String(png.ToArray());
    }
}
