using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Doorpi.Storage;

namespace Doorpi.Steam;

public static partial class SteamProfileStore
{
    public static string[] DataNames => ["steam-account.json", "steam-games.json", "steam-achievements.json"];
    private sealed class Account
    {
        public string SteamId { get; set; } = "";
        public string DisplayName { get; set; } = "";
        public string AvatarUrl { get; set; } = "";
    }

    public static SteamProfileData? Read(string directory)
    {
        string[] paths = DataNames.Select(name => Path.Combine(directory, name)).ToArray();
        var snapshot = StateStorage.ReadSnapshot(paths);
        if (snapshot.Documents[paths[0]] is not { } accountJson) return null;
        var account = JsonSerializer.Deserialize<Account>(accountJson) ?? throw new InvalidDataException("Perfil Steam inválido.");
        var games = snapshot.Documents[paths[1]] is { } gameJson ? JsonSerializer.Deserialize<List<SteamGameData>>(gameJson) ?? throw new InvalidDataException("Biblioteca Steam inválida.") : new();
        var achievements = snapshot.Documents[paths[2]] is { } achievementJson ? JsonSerializer.Deserialize<List<SteamAchievementData>>(achievementJson) ?? throw new InvalidDataException("Conquistas Steam inválidas.") : new();
        var byGame = achievements.GroupBy(item => item.AppId).ToDictionary(group => group.Key, group => group.ToList());
        foreach (var game in games) game.Achievements = byGame.GetValueOrDefault(game.AppId) ?? new();
        var result = new SteamProfileData { SteamId = account.SteamId, DisplayName = account.DisplayName, AvatarUrl = account.AvatarUrl, Games = games };
        Validate(result);
        return result;
    }

    public static void Validate(SteamProfileData data)
    {
        if (string.IsNullOrWhiteSpace(data.SteamId) || !SteamLinkClient.ValidSteamId(data.SteamId)) throw new InvalidDataException("Identidade Steam inválida.");
        if (data.DisplayName == null || data.DisplayName.Length > 1024 || data.AvatarUrl == null || data.AvatarUrl.Length > 2048) throw new InvalidDataException("Dados de perfil Steam inválidos.");
        if (data.Games == null || data.Games.Count > 20000 || data.Games.Any(game => game == null) || data.Games.Select(game => game.AppId).Distinct().Count() != data.Games.Count) throw new InvalidDataException("Biblioteca Steam inválida.");
        foreach (var game in data.Games)
        {
            if (game.AppId <= 0 || game.PlaytimeMinutes < 0 || game.PlaytimeMinutes > long.MaxValue / 60 || game.Name == null || game.Name.Length > 1024 || game.Achievements == null || game.Achievements.Count > 20000)
                throw new InvalidDataException("Dados de jogo Steam inválidos.");
            if (game.Achievements.Any(item => item == null) || game.Achievements.Select(item => item.ApiName).Distinct(StringComparer.Ordinal).Count() != game.Achievements.Count) throw new InvalidDataException("Conquistas Steam duplicadas.");
            foreach (var item in game.Achievements)
            {
                if (item.IconUrl != null && !SteamAchievementData.IsSteamImage(item.IconUrl)) throw new InvalidDataException("Endereço de imagem Steam inválido.");
                if (item.IconFile != null && !System.Text.RegularExpressions.Regex.IsMatch(item.IconFile, @"\A[0-9a-fA-F]{40}\.(jpg|png)\z"))
                    throw new InvalidDataException("Identificador de imagem Steam inválido.");
                if (item.GlobalUnlockPercent is { } percent && (!double.IsFinite(percent) || percent < 0 || percent > 100))
                    throw new InvalidDataException("Porcentagem de conquista Steam inválida.");
                if (item.AppId != game.AppId || string.IsNullOrWhiteSpace(item.ApiName) || item.ApiName.Length > 1024 || item.UnlockTimeUnix < 0 || item.Name == null || item.Name.Length > 4096 || item.Description == null || item.Description.Length > 32768)
                    throw new InvalidDataException("Identidade de conquista Steam inválida.");
            }
        }
    }

    public static Dictionary<string, string?> BuildWrites(string directory, SteamProfileData data)
    {
        Validate(data);
        var games = new List<SteamGameData>();
        var achievements = new List<SteamAchievementData>();
        foreach (var source in data.Games.Where(g=>!SteamProfileMerge.IsLegacyPlaceholder(g)))
        {
            games.Add(new() { Id = source.AppId.ToString(), AppId = source.AppId, Name = source.Name, PlaytimeMinutes = source.PlaytimeMinutes, LastPlayedUnix = source.LastPlayedUnix, AchievementsCheckedUtc = source.AchievementsCheckedUtc });
            foreach (var item in source.Achievements)
                achievements.Add(new() { Id = source.AppId + "/" + item.ApiName, AppId = source.AppId, ApiName = item.ApiName, Name = item.Name, Description = item.Description, Unlocked = item.Unlocked, UnlockTimeUnix = item.UnlockTimeUnix, IconFile = item.IconFile, IconUrl = item.IconUrl, GlobalUnlockPercent = item.GlobalUnlockPercent });
        }
        return new()
        {
            [Path.Combine(directory, DataNames[0])] = JsonSerializer.Serialize(new Account { SteamId = data.SteamId, DisplayName = data.DisplayName, AvatarUrl = data.AvatarUrl }),
            [Path.Combine(directory, DataNames[1])] = JsonSerializer.Serialize(games),
            [Path.Combine(directory, DataNames[2])] = JsonSerializer.Serialize(achievements)
        };
    }

    internal static bool ArchiveUnverifiedCacheRows(string directory)
    {
        bool repaired=false;
        StateStorage.ExecuteTransaction(() =>
        {
            var profile=Read(directory);
            if(profile==null) return;
            var invalid=profile.Games.Where(SteamProfileMerge.IsLegacyPlaceholder).ToList();
            if(invalid.Count==0)return;
            string archive=Path.Combine(directory,"steam-cache-recovery.json");
            var rows=StateStorage.Exists(archive) ? JsonSerializer.Deserialize<Dictionary<string,SteamGameData>>(StateStorage.ReadAllText(archive)) ?? throw new InvalidDataException() : new();
            foreach(var game in invalid)
            {
                rows.TryAdd(profile.SteamId+"/"+game.AppId,game);
                profile.Games.Remove(game);
            }
            var writes=BuildWrites(directory,profile);
            var batch=new Dictionary<string,string?>(writes){[archive]=JsonSerializer.Serialize(rows)};
            StateStorage.WriteBatch(batch);
            repaired=true;
        });
        return repaired;
    }

    internal static string SessionPath(string directory) => Path.Combine(directory, "steam-session.json");
    internal static bool HasExpiredSessionMarker(string directory) =>
        StateStorage.Exists(SessionPath(directory)) && StateStorage.ReadAllText(SessionPath(directory)) == "null";
    internal static bool HasSession(string directory) => StateStorage.Exists(SessionPath(directory))
        ? StateStorage.ReadAllText(SessionPath(directory)) != "null" : LegacySession(directory) != null;

    private static byte[] Entropy(string directory) => Encoding.UTF8.GetBytes(
        "Doorpi.Steam.Session.v1|" + Path.GetFullPath(directory).ToUpperInvariant());

    internal static SteamSession? ReadSession(string directory)
    {
        if (!StateStorage.Exists(SessionPath(directory))) return LegacySession(directory);
        if (!HasSession(directory)) return null;
        var envelope = JsonSerializer.Deserialize<string>(StateStorage.ReadAllText(SessionPath(directory)))
            ?? throw new InvalidDataException("Vínculo Steam inválido.");
        var bytes = ProtectedData.Unprotect(Convert.FromBase64String(envelope), Entropy(directory), DataProtectionScope.CurrentUser);
        try
        {
            var session = JsonSerializer.Deserialize<SteamSession>(bytes);
            if (session == null || !SteamLinkClient.ValidSteamId(session.SteamId) ||
                (!SteamLinkClient.ValidToken(session.Token) && !(session.Personal == true && session.Token == "")))
                throw new InvalidDataException("Sessão Steam inválida.");
            session.Personal ??= HasPersonal(directory, session.SteamId);
            return session;
        }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    internal static void SaveSession(string directory, SteamSession session, long sessionRevision, long accountRevision,
        SteamPersonalAccess? personal = null)
    {
        if (!SteamLinkClient.ValidSteamId(session.SteamId) || !SteamLinkClient.ValidToken(session.Token))
            throw new InvalidDataException("Dados de autorização Steam inválidos.");
        var bytes = JsonSerializer.SerializeToUtf8Bytes(session);
        try
        {
            var encrypted = ProtectedData.Protect(bytes, Entropy(directory), DataProtectionScope.CurrentUser);
            string path = SessionPath(directory);
            StateStorage.ExecuteTransaction(() =>
            {
                var current = Read(directory);
                if (current != null && current.SteamId != session.SteamId && current.Games.Count != 0)
                    throw new SteamLinkException("account", "Este perfil já tem dados de outra conta Steam. Entre com a conta original ou crie outro perfil no Doorpi.");
                // Re-authentication of the same account preserves its private import batch.
                var changes = ClearSessionWrites(directory, removeLegacy: false);
                if (StateStorage.Exists(path) && !HasSession(directory) && session.Personal == null)
                {
                    session.Personal = false;
                    var updated = JsonSerializer.SerializeToUtf8Bytes(session);
                    try { encrypted = ProtectedData.Protect(updated, Entropy(directory), DataProtectionScope.CurrentUser); }
                    finally { CryptographicOperations.ZeroMemory(updated); }
                }
                if (current?.SteamId == session.SteamId || ReadSessionAccount(directory) == session.SteamId ||
                    SteamImportWriter.StageAccount(directory) == session.SteamId)
                {
                    changes.Remove(Path.Combine(directory,"steam-import-stage.json"));
                    changes.Remove(Path.Combine(directory,"steam-refresh-queue.json"));
                }
                if (personal != null)
                {
                    changes[PersonalPath(directory)] = personal.Protect(directory);
                    changes[PersonalPath(directory) + ".bak"] = null;
                    changes[ConnectedPath(directory)] = JsonSerializer.Serialize(session.SteamId);
                }
                changes[path] = JsonSerializer.Serialize(Convert.ToBase64String(encrypted));
                // The first full scan is durable even if Windows stops before the first API call.
                changes[Path.Combine(directory, "steam-sync-operation.json")] = JsonSerializer.Serialize(new {
                    Account = session.SteamId, Pending = true, FirstSync = current == null || current.Games.Count == 0,
                    Phase = "starting", Message = "Preparando a importação da Steam…", UpdatedUtc = DateTimeOffset.UtcNow
                });
                StateStorage.WriteBatchIfRevision(changes, new Dictionary<string, long>
                {
                    [path] = sessionRevision, [Path.Combine(directory, DataNames[0])] = accountRevision
                });
            });
        }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    // No legacy key or stale callback may restore a disconnected session.
    private static Dictionary<string, string?> ClearSessionWrites(string directory, bool removeLegacy)
    {
        var changes = new Dictionary<string, string?>();
        foreach (var name in new[] { "steam-session.json", "steam-credentials.json", "steam-connection.json",
            "steam-sync-operation.json", "steam-refresh-queue.json", "steam-import-stage.json" })
        {
            if (!removeLegacy && name is "steam-credentials.json" or "steam-connection.json") continue;
            string path = Path.Combine(directory, name);
            changes[path] = changes[path + ".bak"] = null;
        }
        return changes;
    }

    internal static void Disconnect(string directory, long revision, bool removeLegacy = true)
    {
        var changes = ClearSessionWrites(directory, removeLegacy);
        if (!removeLegacy)
        {
            // Expiry must not reactivate a dormant credential or discard resumable work.
            changes[SessionPath(directory)] = "null";
            changes.Remove(Path.Combine(directory, "steam-import-stage.json"));
        }
        StateStorage.WriteBatchIfRevision(changes, new Dictionary<string, long> { [SessionPath(directory)] = revision });
    }

    internal static string PersonalAccount(string directory)
    {
        string legacy = LegacyAccount(directory);
        if (SteamLinkClient.ValidSteamId(legacy)) return legacy;
        return Read(directory)?.SteamId ?? "";
    }

    // Applies a credential that came from the user's cloud vault. It never
    // touches game data or an import in progress, and it refuses to replace a
    // different account that already owns local history.
    internal static void ApplySynced(string directory, string steamId, string? sessionToken, string? personalKey,
        bool removeSession, bool removePersonal, IReadOnlyDictionary<string, long> expectedRevisions,
        bool? personalMode = null)
    {
        if (!SteamLinkClient.ValidSteamId(steamId))
            throw new InvalidDataException("Conta Steam sincronizada inválida.");
        var current = Read(directory);
        if (current != null && current.SteamId != steamId && current.Games.Count != 0)
            throw new SteamLinkException("account",
                "Este perfil já tem dados de outra conta Steam. Entre com a conta original ou crie outro perfil no Doorpi.");

        var writes = new Dictionary<string, string?>();
        string sessionPath = SessionPath(directory);
        if (removeSession)
        {
            writes[sessionPath] = null;
            writes[sessionPath + ".bak"] = null;
        }
        else if (sessionToken != null || personalKey != null)
        {
            if (sessionToken != null && !SteamLinkClient.ValidToken(sessionToken))
                throw new InvalidDataException("Token Steam sincronizado inválido.");
            bool effectivePersonal = personalKey != null && (sessionToken == null || (personalMode ?? true));
            var session = new SteamSession(steamId, sessionToken ?? "") { Personal = effectivePersonal };
            byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(session);
            try
            {
                writes[sessionPath] = JsonSerializer.Serialize(Convert.ToBase64String(
                    ProtectedData.Protect(bytes, Entropy(directory), DataProtectionScope.CurrentUser)));
                writes[sessionPath + ".bak"] = null;
            }
            finally { CryptographicOperations.ZeroMemory(bytes); }
        }

        if (personalKey != null)
        {
            writes[PersonalPath(directory)] = new SteamPersonalAccess(personalKey).Protect(directory);
            writes[PersonalPath(directory) + ".bak"] = null;
            writes[ConnectedPath(directory)] = JsonSerializer.Serialize(steamId);
        }
        else if (removePersonal)
        {
            writes[PersonalPath(directory)] = null;
            writes[PersonalPath(directory) + ".bak"] = null;
            writes[ConnectedPath(directory)] = null;
        }

        if (writes.Count == 0) return;
        StateStorage.ExecuteTransaction(() => StateStorage.WriteBatchIfRevision(writes, expectedRevisions));
    }
}
