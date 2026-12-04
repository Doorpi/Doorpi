using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Doorpi.Storage;

namespace Doorpi;

internal sealed record IntroChoice(string Id, string? File, string? Name, long Revision, string? SoundFile = null, string? SoundName = null);

internal sealed class IntroPreferenceStore(string dataFolder, string packageFolder)
{
    private string PreferencePath => Path.GetFullPath(Path.Combine(dataFolder, "intros", "active.json"));
    internal string VideoFolder => Path.Combine(dataFolder, "intros", "videos");
    internal string SoundFolder => Path.Combine(dataFolder, "sounds", "achievements");
    internal static bool IsSoundFile(string file) =>
        Regex.IsMatch(file, @"\A[a-f0-9]{32}\.(mp3|wav|m4a|aac|wma)\z", RegexOptions.CultureInvariant);
    internal const string DefaultId = "assinatura";

    internal static bool IsVideoFile(string file) =>
        Regex.IsMatch(file, @"\A[a-f0-9]{32}\.(mp4|webm)\z", RegexOptions.CultureInvariant);

    internal IntroChoice Read()
    {
        string path = PreferencePath;
        var snapshot = StateStorage.ReadSnapshot(new[] { path });
        string? text = snapshot.Documents[path];
        // Read-only bootstrap for installations that used the old package selector.
        // Preserve its source. Subsequent choices live exclusively in SQLite.
        if (text == null)
        {
            var legacy = Path.Combine(packageFolder, "active.json");
            var contract = System.IO.File.Exists(legacy) ? legacy : Path.Combine(packageFolder, "active-intro.json");
            if (System.IO.File.Exists(contract)) text = System.IO.File.ReadAllText(contract);
        }
        var data = text == null ? new JsonObject() : JsonNode.Parse(text)?.AsObject()
            ?? throw new InvalidDataException("Preferência de introdução inválida.");
        string? file = data["file"]?.GetValue<string>();
        string? name = data["name"]?.GetValue<string>();
        string? id = data["id"]?.GetValue<string>();
        if (data["enabled"]?.GetValue<bool>() == false) id = "none";
        if (id == null && data["manifest"] is { } manifest)
        {
            var match = Regex.Match(manifest.GetValue<string>(), @"^(?:https://app\.local/intros/)?([\w-]+)/manifest\.json$");
            if (!match.Success) throw new InvalidDataException("Manifesto de introdução inválido.");
            id = match.Groups[1].Value;
        }
        if ((file != null && !IsVideoFile(file)) || (id == "custom" && file == null) ||
            (id != null && !Regex.IsMatch(id, @"\A[\w-]+\z")))
            throw new InvalidDataException("Preferência de introdução inválida.");
        string? sound = data["achievementSound"]?.GetValue<string>();
        if (sound != null && !IsSoundFile(sound)) throw new InvalidDataException("Som de conquista inválido.");
        id = id switch { "assinatura-estendida" => "doorpi-neon", "aguas" or "video-test" => DefaultId, _ => id };
        return new(id ?? DefaultId, file, name, snapshot.Revisions[path], sound, data["achievementSoundName"]?.GetValue<string>());
    }

    internal void Save(IntroChoice choice)
    {
        if (choice.Id == "custom" && (choice.File == null || !IsVideoFile(choice.File) ||
            !System.IO.File.Exists(Path.Combine(VideoFolder, choice.File))))
            throw new InvalidDataException("Importe um vídeo para usar esta opção.");
        if (choice.Id is not ("custom" or "none") && (choice.Id is not (DefaultId or "doorpi-neon") ||
            !System.IO.File.Exists(Path.Combine(packageFolder, choice.Id, "manifest.json"))))
            throw new InvalidDataException("A introdução escolhida está indisponível.");
        if (choice.SoundFile != null && !IsSoundFile(choice.SoundFile)) throw new InvalidDataException("Som de conquista inválido.");
        string json = JsonSerializer.Serialize(new { id = choice.Id, file = choice.File, name = choice.Name,
            achievementSound = choice.SoundFile, achievementSoundName = choice.SoundName });
        StateStorage.WriteBatchIfRevision(new Dictionary<string, string?> { [PreferencePath] = json },
            new Dictionary<string, long> { [PreferencePath] = choice.Revision });
    }
}
