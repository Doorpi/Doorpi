using System.IO;
using System.Text.Json;

namespace Doorpi;

// Read-only inventory owned by Epic Games Launcher v2.
internal static class EpicInstallations
{
    internal static string Inventory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "com.epicgames.eglv2", "installations.jsonl");

    internal sealed record Game(string Name, string Executable, string LaunchUrl, string Artifact);

    internal static List<Game> Read(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var reader = new StreamReader(stream);
        using var header = JsonDocument.Parse(reader.ReadLine() ?? throw new InvalidDataException("Inventário Epic vazio."));
        if (header.RootElement.GetProperty("version").GetInt32() != 1)
            throw new InvalidDataException("Versão desconhecida do inventário Epic.");
        // entries counts the snapshot. The launcher then appends installation state changes.
        int snapshotEntries = header.RootElement.GetProperty("entries").GetInt32();
        if (snapshotEntries < 0) throw new InvalidDataException("Contagem inválida no inventário Epic.");
        int count = 0;
        var games = new Dictionary<string, Game>(StringComparer.OrdinalIgnoreCase);
        while (reader.ReadLine() is string line)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            using var doc = JsonDocument.Parse(line);
            var item = doc.RootElement;
            count++;
            string installId = Field(item, "installationId");
            if (string.IsNullOrWhiteSpace(installId)) throw new InvalidDataException("Registro Epic sem identificação.");
            if (item.TryGetProperty("deleted", out var deleted) && deleted.GetBoolean())
            {
                games.Remove(installId);
                continue;
            }
            if (!item.TryGetProperty("complete", out var complete) ||
                complete.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                throw new InvalidDataException("Registro Epic sem estado de instalação.");
            // Keep an existing installation while an update is pending. Only a deletion removes it.
            if (!complete.GetBoolean() ||
                !string.Equals(Field(item, "platform"), "Windows", StringComparison.OrdinalIgnoreCase)) continue;
            string dir = Field(item, "dir");
            string artifact = Field(item, "artifactId");
            string ns = Field(item, "namespace");
            string id = Field(item, "itemId");
            if (!Path.IsPathFullyQualified(dir) || new[] { ns, id, artifact }.Any(string.IsNullOrWhiteSpace))
                throw new InvalidDataException("Instalação Epic sem caminho ou identidade.");
            string url = "com.epicgames.launcher://apps/" + Uri.EscapeDataString($"{ns}:{id}:{artifact}") + "?action=launch&silent=true";
            string relative = Field(item, "launchExecutable");
            string exe = "";
            if (relative.Length > 0 && !Path.IsPathRooted(relative))
            {
                string candidate = Path.GetFullPath(Path.Combine(dir, relative));
                if (candidate.StartsWith(Path.TrimEndingDirectorySeparator(Path.GetFullPath(dir)) + Path.DirectorySeparatorChar,
                        StringComparison.OrdinalIgnoreCase) && File.Exists(candidate)) exe = candidate;
            }
            string title = Field(item, "displayName");
            if (title.Length == 0 && Guid.TryParseExact(installId, "N", out _))
            {
                string oldItem = Path.Combine(Path.GetDirectoryName(path)!, "import-scan", "v1-items", installId + ".item");
                try
                {
                    using var metadata = JsonDocument.Parse(File.ReadAllText(oldItem));
                    var old = metadata.RootElement;
                    if (Field(old, "CatalogNamespace") == ns && Field(old, "CatalogItemId") == id && Field(old, "AppName") == artifact)
                        title = Field(old, "DisplayName");
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { }
            }
            if (title.Length == 0)
            {
                title = Path.GetFileName(Path.TrimEndingDirectorySeparator(dir));
                string exeName = Path.GetFileNameWithoutExtension(exe);
                if (exeName.Length > 0 && string.Equals(exeName.Replace(" ", ""), title.Replace(" ", ""), StringComparison.OrdinalIgnoreCase))
                    title = exeName;
            }
            games[installId] = new Game(title.Length > 0 ? title : artifact, exe, url, artifact);
        }
        if (count < snapshotEntries) throw new InvalidDataException("Contagem incompleta no inventário Epic.");
        return games.Values.DistinctBy(game => game.LaunchUrl, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static string Field(JsonElement item, string key) =>
        item.ValueKind == JsonValueKind.Object && item.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? "" : "";
}
