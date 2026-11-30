using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Doorpi.Storage;

public sealed class ExternalSaveChangeException() : IOException("Os arquivos ativos diferem do último backup do titular.");

// A snapshot is immutable. Only a verified copy can become the current version in SQLite.
public sealed class ProfileGameSaves
{
    public sealed record Snapshot(string Version, Dictionary<string, string> Files, DateTimeOffset? SavedAt = null);
    public sealed class Conflict(string profile,string version,Dictionary<string,string> files,DateTimeOffset? savedAt)
        : IOException("O save atual difere dos backups conhecidos.")
    {
        public string Profile => profile;
        public string Version => version;
        public Dictionary<string,string> Files => files;
        public DateTimeOffset? SavedAt => savedAt;
    }
    public sealed record Pending(string Guest, string Ticket, string Phase);
    public sealed record Game(string Owner, string Folder, Dictionary<string, Snapshot> Copies, Pending? Session, string GuestExe = "", string Store = "", string RouteSignature = "", string? Resident = null, string? Name = null, string? Target = null, List<string>? Aliases = null, HashSet<string>? RefreshProfiles = null);
    private readonly string data;
    private readonly string catalog;
    private readonly string vault;
    public ProfileGameSaves(string dataDirectory)
    {
        data = Path.GetFullPath(dataDirectory);
        catalog = Path.Combine(data, "game-save-profiles.json");
        vault = Path.Combine(data, "save-backups");
        if (!StateStorage.HandlesPath(catalog)) throw new InvalidOperationException("Banco de saves indisponível.");
    }

    public static string Key(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    private Dictionary<string, Game> Read() => StateStorage.Exists(catalog)
        ? JsonSerializer.Deserialize<Dictionary<string, Game>>(StateStorage.ReadAllText(catalog)) ?? throw new InvalidDataException("Catálogo de saves inválido.")
        : new();
    public Game? Get(string id) => Read().GetValueOrDefault(id);
    public string Resolve(string key) => Read().FirstOrDefault(p => p.Value.Aliases?.Contains(key) == true).Key ?? key;
    public KeyValuePair<string,Game> ByFolder(string folder) => Read().SingleOrDefault(p =>
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)).Equals(p.Value.Folder,StringComparison.OrdinalIgnoreCase));
    public bool HasOtherRegistration(string name,string key) => !string.IsNullOrWhiteSpace(name) &&
        Read().Any(p => p.Key != key && string.Equals(p.Value.Name,name,StringComparison.OrdinalIgnoreCase));
    public void Link(string id,string alias)
    {
        using var writeLock = WriteLock();
        var game = Get(id) ?? throw new IOException("A configuração mudou.");
        if (Get(alias) != null || Resolve(alias) != alias || game.Session != null) throw new IOException("A configuração mudou. Reabra o painel.");
        Save(id,game with { Aliases = [.. game.Aliases ?? [], alias] });
    }
    public void ResetProfile(string id,string user)
    {
        using var writeLock = WriteLock();
        var game = Get(id) ?? throw new IOException("Configuração ausente.");
        if (game.Session != null) throw new IOException("Encerre a sessão antes de limpar o save.");
        var refresh = game.RefreshProfiles ?? new();
        refresh.Add(user);
        Save(id,game with { RefreshProfiles = refresh });
    }
    public string[] Interrupted() => Read().Where(p => p.Value.Session != null).Select(p => p.Key).ToArray();
    private FileStream WriteLock()
    {
        Directory.CreateDirectory(vault);
        return new FileStream(Path.Combine(vault,"catalog.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
    }
    private void Save(string id, Game? game)
    {
        var revision = StateStorage.GetRevision(catalog);
        var games = Read();
        if (game == null) games.Remove(id); else games[id] = game;
        StateStorage.WriteBatchIfRevision(new Dictionary<string,string?> { [catalog] = JsonSerializer.Serialize(games) },
            new Dictionary<string,long> { [catalog] = revision });
    }
    private static bool Within(string path, string root) => path.Equals(root,StringComparison.OrdinalIgnoreCase)
        || path.StartsWith(Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase);
    private static void Real(string path)
    {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("O caminho de save contém um link: " + path);
    }
    public void Configure(string id, string owner, string folder, string executable, string guestExe = "", string store = "", string routeSignature = "", bool importNow = true, string? name = null, string? target = null)
    {
        using var writeLock = WriteLock();
        folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        if (Get(id) != null || !Directory.Exists(folder) || Directory.GetParent(folder) == null) throw new IOException("Configuração ou pasta inválida.");
        for (DirectoryInfo? parent = new(folder); parent != null; parent = parent.Parent) Real(parent.FullName);
        var protectedPaths = Enum.GetValues<Environment.SpecialFolder>().Select(Environment.GetFolderPath)
            .Where(p => !string.IsNullOrWhiteSpace(p)).Append(data).Append(executable).Append(guestExe).Where(p => p.Length > 0);
        if (Within(folder,Environment.GetFolderPath(Environment.SpecialFolder.Windows)) ||
            protectedPaths.Any(p => Within(p,folder)) || Within(folder,data) ||
            Read().Values.Any(g => Within(g.Folder,folder) || Within(folder,g.Folder)))
            throw new IOException("Escolha uma pasta dedicada aos saves deste jogo.");
        var game = new Game(owner, folder, new(), null, guestExe, store, routeSignature, Name:name, Target:target);
        if (importNow) Capture(id, game, owner);
        Save(id, game);
    }
    public void ConfirmRoute(string id, string owner, string signature)
    {
        using var writeLock = WriteLock();
        var game = Get(id) ?? throw new IOException("Configuração ausente.");
        if (game.Owner != owner || game.Session != null) throw new IOException("A revisão exige o titular e uma sessão encerrada.");
        Save(id,game with { RouteSignature = signature });
    }
    public void Disable(string id, string owner)
    {
        using var writeLock = WriteLock();
        var g = Get(id) ?? throw new IOException("Configuração ausente.");
        if (g.Owner != owner || g.Session != null) throw new IOException("Apenas o titular pode desativar após encerrar a sessão.");
        Save(id,null);
    }
    private static Dictionary<string,string> Scan(string root, string? destination = null)
    {
        var files = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        void Walk(string dir)
        {
            Real(dir);
            if (destination != null) Directory.CreateDirectory(Path.Combine(destination,Path.GetRelativePath(root,dir)));
            foreach (var entry in Directory.EnumerateFileSystemEntries(dir))
            {
                Real(entry);
                if (Directory.Exists(entry)) { Walk(entry); continue; }
                string name = Path.GetFileName(entry);
                if (name.Equals("achievements.ini",StringComparison.OrdinalIgnoreCase) ||
                    name.Equals("achievements.json",StringComparison.OrdinalIgnoreCase))
                    throw new IOException("A pasta contém registros de troféus. Selecione a subpasta de progresso.");
                var relative = Path.GetRelativePath(root,entry);
                using var input = File.Open(entry,FileMode.Open,FileAccess.Read,FileShare.Read);
                files.Add(relative,Convert.ToHexString(SHA256.HashData(input)));
                if (destination == null) continue;
                input.Position = 0;
                var copy = Path.Combine(destination,relative);
                using (var output = new FileStream(copy,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                { input.CopyTo(output); output.Flush(true); }
                File.SetLastWriteTimeUtc(copy,File.GetLastWriteTimeUtc(entry));
            }
        }
        for (var ancestor = new DirectoryInfo(root).Parent; ancestor != null; ancestor = ancestor.Parent) Real(ancestor.FullName);
        Walk(root);
        return files;
    }
    private static void Verify(Dictionary<string,string> actual, Dictionary<string,string> expected)
    {
        if (actual.Count != expected.Count || actual.Any(p => expected.GetValueOrDefault(p.Key) != p.Value))
            throw new IOException("O conteúdo dos saves mudou durante a operação.");
    }
    private string Location(string id, string user, string version) => Path.Combine(vault,Key(user),Key(id),Guid.ParseExact(version,"N").ToString("N"));
    private void Capture(string id, Game game, string user)
    {
        string version = Guid.NewGuid().ToString("N");
        if (game.Copies.TryGetValue(user,out var previous))
        {
            var current = Scan(game.Folder);
            if (current.Count == previous.Files.Count && current.All(p => previous.Files.GetValueOrDefault(p.Key) == p.Value))
            {
                Verify(Scan(Location(id,user,previous.Version)),current);
                return;
            }
        }
        string target = Location(id,user,version);
        var hashes = Scan(game.Folder,target);
        Verify(Scan(target),hashes);
        Verify(Scan(game.Folder),hashes);
        var snapshot = new Snapshot(version,hashes,DateTimeOffset.UtcNow);
        string metadata = Path.Combine(Path.GetDirectoryName(target)!,version + ".json");
        if (!StateStorage.HandlesPath(metadata)) throw new InvalidDataException("Metadados de backup fora do SQLite.");
        StateStorage.WriteAllText(metadata,JsonSerializer.Serialize(snapshot));
        game.Copies[user] = snapshot;
    }
    private static string Sibling(Game game,string suffix) => game.Folder + ".doorpi-" + Guid.ParseExact(game.Session!.Ticket,"N").ToString("N") + suffix;
    public void Begin(string id,string user,Conflict? decision = null,bool keepLocal = false)
    {
        using var writeLock = WriteLock();
        var game = Get(id)!;
        if (game.Session is { Phase: "active" } interrupted)
        {
            if (!game.Copies.ContainsKey(interrupted.Guest)) Capture(id,game,interrupted.Guest);
            game = game with { Resident=interrupted.Guest, Session=null };
        }
        if (game.Session != null) throw new IOException("Recupere a sessão anterior antes de jogar.");
        string resident = game.Resident ?? game.Owner;
        if (game.RefreshProfiles?.Remove(resident) == true)
        {
            game.Copies.Remove(resident);
            Capture(id,game,resident);
        }
        if (game.RefreshProfiles?.Remove(user) == true && game.Copies.TryGetValue(user,out var backup))
            game.Copies[user] = backup with { Files = Scan(Location(id,user,backup.Version)) };
        if (game.Copies.Count == 0) Capture(id,game,user);
        var current = Scan(game.Folder);
        if (decision != null) {
            Verify(current,decision.Files);
            if (resident != decision.Profile || game.Copies.GetValueOrDefault(user)?.Version != decision.Version)
                throw new IOException("O perfil mudou enquanto a escolha estava aberta. Inicie novamente.");
        }
        game.Copies.TryGetValue(user,out var target);
        bool matches = target != null && current.Count == target.Files.Count &&
            current.All(p => target.Files.GetValueOrDefault(p.Key) == p.Value);
        if (!matches && game.Copies.TryGetValue(resident,out var last))
        {
            bool Same(Snapshot copy) => current.Count == copy.Files.Count &&
                current.All(p => copy.Files.GetValueOrDefault(p.Key) == p.Value);
            if (!Same(last))
            {
                var known = game.Copies.FirstOrDefault(p => !p.Key.StartsWith("recovery:",StringComparison.Ordinal) && !p.Key.StartsWith("reset:",StringComparison.Ordinal) && Same(p.Value));
                if (known.Value != null) resident = known.Key;
                else
                {
                    if (decision == null || decision.Profile != resident || decision.Version != last.Version)
                        throw new Conflict(resident,last.Version,current,last.SavedAt);
                    if (user != resident) throw new IOException("Abra o jogo no último perfil para resolver a divergência.");
                    Verify(current,decision.Files);
                    Verify(Scan(Location(id,resident,last.Version)),last.Files);
                    if (!keepLocal) resident = "recovery:" + Guid.NewGuid().ToString("N");
                    Capture(id,game,resident);
                    Verify(game.Copies[resident].Files,decision.Files);
                    if (keepLocal) target = game.Copies[user];
                }
                game = game with { Resident=resident };
            }
        }
        var session = new Pending(user,Guid.NewGuid().ToString("N"),"switching");
        if (!matches)
        {
            var previous = game.Copies[resident];
            if (current.Count != previous.Files.Count || current.Any(p => previous.Files.GetValueOrDefault(p.Key) != p.Value))
                throw new IOException($"O conteúdo de {game.Folder} difere da última cópia do perfil que deixou o save nesta pasta. A troca foi interrompida para preservar os arquivos.");
            Verify(Scan(Location(id,resident,previous.Version)),previous.Files);
            game = game with { Session = session };
            Save(id,game);
            string stage = Sibling(game,"-in");
            Directory.CreateDirectory(stage);
            if (target != null)
            {
                Scan(Location(id,user,target.Version),stage);
                Verify(Scan(stage),target.Files);
            }
            string parked = Sibling(game,"-previous");
            Directory.Move(game.Folder,parked);
            Verify(Scan(parked),previous.Files);
            Directory.Move(stage,game.Folder);
        }
        if (!game.Copies.ContainsKey(user)) Capture(id,game,user);
        if (decision != null)
        {
            var selected = game.Copies[user];
            Verify(Scan(game.Folder),selected.Files);
            Verify(Scan(Location(id,user,selected.Version)),selected.Files);
        }
        Save(id,game with { Resident=user, Session=session with { Phase="active" } });
        if (!matches) Directory.Delete(Sibling(game,"-previous"),true);
    }
    // Called only after the associated game process tree has stopped.
    public void Finish(string id)
    {
        using var writeLock = WriteLock();
        var game = Get(id)!;
        var session = game.Session;
        if (session == null) return;
        if (session.Phase == "active")
        {
            Capture(id,game,session.Guest);
            Save(id,game with { Resident=session.Guest, Session=null });
            return;
        }
        if (session.Phase == "switching")
        {
            string previousFolder = Sibling(game,"-previous");
            if (Directory.Exists(previousFolder))
            {
                if (Directory.Exists(game.Folder)) Directory.Move(game.Folder,Sibling(game,"-out"));
                Directory.Move(previousFolder,game.Folder);
            }
            Save(id,game with { Session=null });
            return;
        }
        if (session.Phase == "playing")
        {
            Capture(id,game,session.Guest);
            game = game with { Session = session with { Phase="restoring" } };
            Save(id,game);
        }
        if (session.Guest != game.Owner)
        {
            string owner = Sibling(game,"-owner");
            if (Directory.Exists(owner))
            {
                Verify(Scan(owner),game.Copies[game.Owner].Files);
                if (Directory.Exists(game.Folder)) Directory.Move(game.Folder,Sibling(game,"-out"));
                Directory.Move(owner,game.Folder);
            }
            Verify(Scan(game.Folder),game.Copies[game.Owner].Files);
        }
        Save(id,game with { Session=null });
        // Only discard the parked guest tree once the backup and restoration have committed.
        string parked = Sibling(game,"-out");
        if (Directory.Exists(parked) && game.Copies.TryGetValue(session.Guest,out var copy))
        {
            Verify(Scan(parked),copy.Files);
            Directory.Delete(parked,true);
        }
    }
}
