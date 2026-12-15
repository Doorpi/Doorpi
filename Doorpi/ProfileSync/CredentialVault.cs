using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Doorpi.ProfileSync;

public static class CredentialProviders
{
    public const string RetroAchievements = "retroachievements";
    public const string Steam = "steam";
    public const string DoorpiSocial = "doorpi-social";
}

public sealed class CredentialEntryV1
{
    public string Provider { get; set; } = "";
    public string AccountId { get; set; } = "";
    public string Kind { get; set; } = "";
    public string Secret { get; set; } = "";
    public string ApiBase { get; set; } = "";
    public string Label { get; set; } = "";
    public bool Deleted { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
    public string DeviceId { get; set; } = "";

    public string Key => CredentialVaultV1.EntryKey(Provider, AccountId, Kind);

    public CredentialEntryV1 Clone() => new()
    {
        Provider = Provider,
        AccountId = AccountId,
        Kind = Kind,
        Secret = Secret,
        ApiBase = ApiBase,
        Label = Label,
        Deleted = Deleted,
        UpdatedAtUtc = UpdatedAtUtc,
        DeviceId = DeviceId
    };

    // Fields that identify what the entry grants. Cosmetic metadata and the
    // version stamp are not part of it.
    public bool PayloadEquals(CredentialEntryV1? other) =>
        other != null &&
        string.Equals(Provider, other.Provider, StringComparison.Ordinal) &&
        string.Equals(AccountId, other.AccountId, StringComparison.Ordinal) &&
        string.Equals(Kind, other.Kind, StringComparison.Ordinal) &&
        string.Equals(Secret, other.Secret, StringComparison.Ordinal) &&
        string.Equals(ApiBase, other.ApiBase, StringComparison.Ordinal) &&
        Deleted == other.Deleted;

    // Total order used when both sides changed. The tombstone wins an exact
    // tie so a credential is never resurrected by a duplicate stamp.
    public int CompareVersion(CredentialEntryV1 other)
    {
        int result = UpdatedAtUtc.ToUniversalTime().CompareTo(other.UpdatedAtUtc.ToUniversalTime());
        if (result != 0) return result;
        result = string.CompareOrdinal(DeviceId, other.DeviceId);
        if (result != 0) return result;
        if (Deleted != other.Deleted) return Deleted ? 1 : -1;
        return string.CompareOrdinal(PayloadKey(), other.PayloadKey());
    }

    private string PayloadKey() => string.Join('\u001f', Provider, AccountId, Kind, ApiBase, Deleted ? "1" : "0", Secret);

    internal void Normalize()
    {
        Provider = (Provider ?? "").Trim().ToLowerInvariant();
        AccountId = (AccountId ?? "").Trim();
        Kind = (Kind ?? "").Trim().ToLowerInvariant();
        Secret = Secret ?? "";
        ApiBase = NormalizeApiBase(ApiBase);
        Label = (Label ?? "").Trim();
        DeviceId = (DeviceId ?? "").Trim();
        UpdatedAtUtc = UpdatedAtUtc.ToUniversalTime();
        if (Deleted) Secret = "";
    }

    internal void Validate()
    {
        if (Provider.Length is 0 or > 32 || !Provider.All(c => char.IsAsciiLetterOrDigit(c) || c == '-'))
            throw new InvalidDataException("Credencial com provedor inválido.");
        if (AccountId.Length is 0 or > 128 || AccountId.Any(char.IsControl))
            throw new InvalidDataException("Credencial com identificação de conta inválida.");
        if (Kind.Length is 0 or > 32 || !Kind.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
            throw new InvalidDataException("Credencial com tipo inválido.");
        if (Secret.Length > CredentialVaultV1.MaxSecretLength || Secret.IndexOf('\0') >= 0)
            throw new InvalidDataException("Credencial com segredo inválido.");
        if (!Deleted && Secret.Length == 0)
            throw new InvalidDataException("Credencial ativa sem segredo.");
        if (ApiBase.Length > 512 || ApiBase.Any(char.IsControl))
            throw new InvalidDataException("Credencial com endereço de API inválido.");
        if (ApiBase.Length > 0)
        {
            if (!Uri.TryCreate(ApiBase, UriKind.Absolute, out Uri? api) ||
                (api.Scheme != Uri.UriSchemeHttps && api.Scheme != Uri.UriSchemeHttp))
                throw new InvalidDataException("Credencial com endereço de API inválido.");
        }
        if (Label.Length > 256 || Label.Any(char.IsControl))
            throw new InvalidDataException("Credencial com nome inválido.");
        if (DeviceId.Length > 128 || DeviceId.Any(char.IsControl))
            throw new InvalidDataException("Credencial com identificação de dispositivo inválida.");
        if (UpdatedAtUtc.Year is < 2000 or > 2100)
            throw new InvalidDataException("Credencial com data inválida.");
    }

    internal static string NormalizeApiBase(string? value)
    {
        string text = (value ?? "").Trim();
        if (text.Length == 0) return "";
        if (!Uri.TryCreate(text, UriKind.Absolute, out Uri? uri) ||
            (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
            return text;
        return uri.AbsoluteUri;
    }
}

public sealed class CredentialVaultV1
{
    public const int CurrentSchemaVersion = 1;
    public const int MaxEntries = 256;
    public const int MaxSecretLength = 16 * 1024;
    private const char KeySeparator = '\u001f';

    private static readonly JsonSerializerOptions StorageOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    private static readonly JsonSerializerOptions CanonicalOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false
    };

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;
    public List<CredentialEntryV1> Entries { get; set; } = new();

    public static string EntryKey(string provider, string accountId, string kind) =>
        (provider ?? "").Trim().ToLowerInvariant() + KeySeparator +
        (accountId ?? "").Trim() + KeySeparator + (kind ?? "").Trim().ToLowerInvariant();

    public static CredentialVaultV1 Empty() => new();

    public CredentialEntryV1? Find(string provider, string accountId, string kind) =>
        Entries.FirstOrDefault(entry => string.Equals(entry.Key, EntryKey(provider, accountId, kind), StringComparison.Ordinal));

    public IEnumerable<CredentialEntryV1> Live(string provider) =>
        Entries.Where(entry => !entry.Deleted && string.Equals(entry.Provider, provider, StringComparison.Ordinal));

    public CredentialVaultV1 Clone()
    {
        var clone = new CredentialVaultV1 { SchemaVersion = SchemaVersion };
        foreach (CredentialEntryV1 entry in Entries) clone.Entries.Add(entry.Clone());
        return clone;
    }

    public CredentialVaultV1 Normalize()
    {
        SchemaVersion = SchemaVersion == 0 ? CurrentSchemaVersion : SchemaVersion;
        Entries ??= new List<CredentialEntryV1>();
        foreach (CredentialEntryV1 entry in Entries) entry.Normalize();
        return this;
    }

    public CredentialVaultV1 Validate()
    {
        if (SchemaVersion != CurrentSchemaVersion)
            throw new InvalidDataException(SchemaVersion > CurrentSchemaVersion
                ? "O cofre de credenciais usa um formato mais novo do que este Doorpi. Atualize o aplicativo."
                : "O cofre de credenciais usa um formato desconhecido.");
        if (Entries == null || Entries.Count > MaxEntries)
            throw new InvalidDataException("O cofre de credenciais excede o limite permitido.");
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (CredentialEntryV1 entry in Entries)
        {
            if (entry == null) throw new InvalidDataException("O cofre de credenciais contém uma entrada vazia.");
            entry.Validate();
            if (!keys.Add(entry.Key))
                throw new InvalidDataException("O cofre de credenciais contém entradas duplicadas.");
        }
        return this;
    }

    public string Serialize()
    {
        Normalize().Validate();
        return JsonSerializer.Serialize(this, StorageOptions);
    }

    public static CredentialVaultV1 Deserialize(string json)
    {
        if (string.IsNullOrWhiteSpace(json) || json.IndexOf('\0') >= 0)
            throw new InvalidDataException("O cofre de credenciais está vazio ou truncado.");
        CredentialVaultV1 vault;
        try
        {
            vault = JsonSerializer.Deserialize<CredentialVaultV1>(json, StorageOptions)
                ?? throw new InvalidDataException("O cofre de credenciais não tem conteúdo válido.");
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("O cofre de credenciais está corrompido.", ex);
        }
        return vault.Normalize().Validate();
    }

    public static CredentialVaultV1? DeserializeOptional(string? json) =>
        string.IsNullOrWhiteSpace(json) ? null : Deserialize(json);

    public string CanonicalJson()
    {
        Normalize().Validate();
        var content = new
        {
            schemaVersion = SchemaVersion,
            entries = Entries
                .OrderBy(entry => entry.Key, StringComparer.Ordinal)
                .Select(entry => new
                {
                    provider = entry.Provider,
                    accountId = entry.AccountId,
                    kind = entry.Kind,
                    secret = entry.Secret,
                    apiBase = entry.ApiBase,
                    label = entry.Label,
                    deleted = entry.Deleted,
                    updatedAtUtc = entry.UpdatedAtUtc.ToString("O", CultureInfo.InvariantCulture),
                    deviceId = entry.DeviceId
                })
        };
        return JsonSerializer.Serialize(content, CanonicalOptions);
    }

    public string ContentHash() =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(CanonicalJson()))).ToLowerInvariant();
}

public sealed class CredentialSyncState
{
    public int SchemaVersion { get; set; } = 1;
    public string ProfileId { get; set; } = "";
    public string RemoteRevision { get; set; } = "";
    public string LastMergedHash { get; set; } = "";
    public string LastSourceStamp { get; set; } = "";
    public DateTimeOffset? LastSyncedAtUtc { get; set; }
}

public sealed class CredentialSyncResult
{
    public SyncStatus Status { get; init; }
    public string Message { get; init; } = "";
    public CredentialVaultV1 Merged { get; init; } = CredentialVaultV1.Empty();
    public CredentialVaultV1 ConflictLosers { get; init; } = CredentialVaultV1.Empty();
    public IReadOnlyList<string> ConflictKeys { get; init; } = Array.Empty<string>();
    public bool LocalNeedsUpdate { get; init; }
    public bool RemoteNeedsUpdate { get; init; }
    public string RemoteRevision { get; init; } = "";
}

public sealed class CredentialRemoteChangedException : InvalidOperationException
{
    public CredentialRemoteChangedException(string message) : base(message) { }
}

public sealed record CredentialRemoteSnapshot(CredentialVaultV1 Vault, string Revision, bool ForceWrite = false);

public sealed class CredentialSyncLoopResult
{
    public required CredentialMergeResult Merge { get; init; }
    public string Revision { get; init; } = "";
    public bool Uploaded { get; init; }
    public int Attempts { get; init; }
}

// Read-merge-write loop shared by the Drive transport and the tests. A write
// rejected because another machine wrote first is never forced: the document
// is read again and the merge runs on top of the newer content.
public static class CredentialVaultSyncLoop
{
    public static async Task<CredentialSyncLoopResult> RunAsync(
        CredentialVaultV1 local,
        CredentialVaultV1? baseline,
        Func<CancellationToken, Task<CredentialRemoteSnapshot>> readRemote,
        Func<CredentialVaultV1, string, CancellationToken, Task<string>> writeRemote,
        int maxAttempts = 3,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(local);
        ArgumentNullException.ThrowIfNull(readRemote);
        ArgumentNullException.ThrowIfNull(writeRemote);
        if (maxAttempts < 1) throw new ArgumentOutOfRangeException(nameof(maxAttempts));

        for (int attempt = 0; attempt < maxAttempts; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            CredentialRemoteSnapshot remote;
            try
            {
                remote = await readRemote(cancellationToken).ConfigureAwait(false)
                    ?? throw new InvalidDataException("O cofre remoto de credenciais não foi lido.");
            }
            catch (CredentialRemoteChangedException)
            {
                continue;
            }
            CredentialMergeResult merge = baseline == null
                ? CredentialVaultMerge.MergeLegacy(local, remote.Vault)
                : CredentialVaultMerge.MergeThreeWay(baseline, local, remote.Vault);
            string revision = remote.Revision ?? "";
            bool uploaded = false;
            if (merge.RemoteNeedsUpdate || remote.ForceWrite)
            {
                try
                {
                    revision = await writeRemote(merge.Merged, revision, cancellationToken).ConfigureAwait(false)
                        ?? throw new InvalidDataException("O Drive não confirmou o cofre de credenciais.");
                    uploaded = true;
                }
                catch (CredentialRemoteChangedException)
                {
                    continue;
                }
            }
            return new CredentialSyncLoopResult
            {
                Merge = merge,
                Revision = revision,
                Uploaded = uploaded,
                Attempts = attempt + 1
            };
        }

        throw new InvalidOperationException(
            "O cofre de credenciais mudou durante a sincronização. Tente novamente.");
    }
}

public sealed class CredentialMergeResult
{
    public required CredentialVaultV1 Merged { get; init; }
    public CredentialVaultV1 ConflictLosers { get; init; } = CredentialVaultV1.Empty();
    public IReadOnlyList<string> ConflictKeys { get; init; } = Array.Empty<string>();
    public bool LocalNeedsUpdate { get; init; }
    public bool RemoteNeedsUpdate { get; init; }
}

public static class CredentialVaultMerge
{
    public static CredentialMergeResult MergeThreeWay(
        CredentialVaultV1? baseline,
        CredentialVaultV1 local,
        CredentialVaultV1 remote)
    {
        ArgumentNullException.ThrowIfNull(local);
        ArgumentNullException.ThrowIfNull(remote);
        baseline = (baseline ?? CredentialVaultV1.Empty()).Clone().Normalize().Validate();
        local = local.Clone().Normalize().Validate();
        remote = remote.Clone().Normalize().Validate();

        Dictionary<string, CredentialEntryV1> baseEntries = ToDictionary(baseline);
        Dictionary<string, CredentialEntryV1> localEntries = ToDictionary(local);
        Dictionary<string, CredentialEntryV1> remoteEntries = ToDictionary(remote);
        var merged = CredentialVaultV1.Empty();
        var losers = CredentialVaultV1.Empty();
        var conflicts = new List<string>();

        foreach (string key in baseEntries.Keys
                     .Union(localEntries.Keys, StringComparer.Ordinal)
                     .Union(remoteEntries.Keys, StringComparer.Ordinal)
                     .OrderBy(value => value, StringComparer.Ordinal))
        {
            baseEntries.TryGetValue(key, out CredentialEntryV1? ancestor);
            localEntries.TryGetValue(key, out CredentialEntryV1? left);
            remoteEntries.TryGetValue(key, out CredentialEntryV1? right);
            CredentialEntryV1? chosen = Choose(ancestor, left, right, key, conflicts, out CredentialEntryV1? loser);
            if (chosen != null) merged.Entries.Add(chosen);
            if (loser != null) losers.Entries.Add(loser);
        }

        merged.Normalize().Validate();
        losers.Normalize().Validate();
        return new CredentialMergeResult
        {
            Merged = merged,
            ConflictLosers = losers,
            ConflictKeys = conflicts,
            LocalNeedsUpdate = !string.Equals(merged.ContentHash(), local.ContentHash(), StringComparison.Ordinal),
            RemoteNeedsUpdate = !string.Equals(merged.ContentHash(), remote.ContentHash(), StringComparison.Ordinal)
        };
    }

    public static CredentialMergeResult MergeLegacy(CredentialVaultV1 local, CredentialVaultV1 remote) =>
        MergeThreeWay(null, local, remote);

    // Reconciles a freshly observed local entry with the stored one. An
    // unchanged payload keeps its original version so repeated syncs are
    // stable; a changed payload receives a new version.
    public static CredentialEntryV1 Observe(
        CredentialEntryV1? stored,
        CredentialEntryV1 observed,
        DateTimeOffset now,
        string deviceId)
    {
        ArgumentNullException.ThrowIfNull(observed);
        observed.Normalize();
        if (stored != null)
        {
            stored.Normalize();
            if (stored.PayloadEquals(observed))
            {
                CredentialEntryV1 unchanged = stored.Clone();
                if (observed.Label.Length > 0) unchanged.Label = observed.Label;
                return unchanged;
            }
        }
        observed.UpdatedAtUtc = now.ToUniversalTime();
        observed.DeviceId = (deviceId ?? "").Trim();
        observed.Deleted = false;
        return observed;
    }

    public static CredentialEntryV1? Tombstone(
        CredentialEntryV1? stored,
        DateTimeOffset now,
        string deviceId)
    {
        if (stored == null || stored.Deleted) return stored;
        var tombstone = stored.Clone();
        tombstone.Deleted = true;
        tombstone.Secret = "";
        tombstone.ApiBase = "";
        tombstone.UpdatedAtUtc = now.ToUniversalTime();
        tombstone.DeviceId = (deviceId ?? "").Trim();
        return tombstone;
    }

    private static CredentialEntryV1? Choose(
        CredentialEntryV1? ancestor,
        CredentialEntryV1? left,
        CredentialEntryV1? right,
        string key,
        List<string> conflicts,
        out CredentialEntryV1? loser)
    {
        loser = null;
        if (left == null && right == null) return null;
        if (left == null)
        {
            // Absence is not a deletion: deletions are explicit tombstones.
            return right;
        }
        if (right == null) return left;
        if (left.PayloadEquals(right))
            return left.CompareVersion(right) >= 0 ? left : right;
        if (ancestor != null && left.PayloadEquals(ancestor)) return right;
        if (ancestor != null && right.PayloadEquals(ancestor)) return left;

        // Both sides changed. Keep the newest and preserve the other entry in
        // the conflict set instead of discarding it silently.
        bool leftWins = left.CompareVersion(right) >= 0;
        conflicts.Add(key);
        loser = leftWins ? right : left;
        return leftWins ? left : right;
    }

    private static Dictionary<string, CredentialEntryV1> ToDictionary(CredentialVaultV1 vault)
    {
        var result = new Dictionary<string, CredentialEntryV1>(StringComparer.Ordinal);
        foreach (CredentialEntryV1 entry in vault.Entries) result[entry.Key] = entry;
        return result;
    }
}

// Local-at-rest protection for credential vault documents stored in SQLite.
// Cloud documents remain portable inside the user's Google Drive appDataFolder,
// while local copies and conflict backups never keep plaintext secrets in doorpi.db.
public static class CredentialVaultLocalProtection
{
    private sealed class EnvelopeV1
    {
        public int EnvelopeVersion { get; set; } = 1;
        public string Ciphertext { get; set; } = "";
    }

    private static byte[] Entropy(string profileId)
    {
        string normalized = (profileId ?? "").Trim();
        if (normalized.Length is 0 or > 128 || normalized.Any(char.IsControl) ||
            normalized.Contains('/') || normalized.Contains('\\') || normalized.Contains("..", StringComparison.Ordinal))
            throw new InvalidDataException("Identificador de perfil inválido para o cofre local.");
        return Encoding.UTF8.GetBytes("Doorpi.CredentialVault.v1|" + normalized.ToLowerInvariant());
    }

    public static string Protect(string profileId, CredentialVaultV1 vault)
    {
        ArgumentNullException.ThrowIfNull(vault);
        byte[] plainBytes = Encoding.UTF8.GetBytes(vault.Serialize());
        try
        {
            byte[] encrypted = ProtectedData.Protect(plainBytes, Entropy(profileId), DataProtectionScope.CurrentUser);
            try
            {
                return JsonSerializer.Serialize(new EnvelopeV1
                {
                    EnvelopeVersion = 1,
                    Ciphertext = Convert.ToBase64String(encrypted)
                });
            }
            finally
            {
                CryptographicOperations.ZeroMemory(encrypted);
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plainBytes);
        }
    }

    public static CredentialVaultV1 Unprotect(string profileId, string storedJson)
    {
        if (string.IsNullOrWhiteSpace(storedJson) || storedJson.IndexOf('\0') >= 0)
            throw new InvalidDataException("O cofre local de credenciais está vazio ou truncado.");

        JsonDocument doc;
        try
        {
            doc = JsonDocument.Parse(storedJson);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("O cofre local de credenciais está corrompido.", ex);
        }

        using (doc)
        {
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("O cofre local de credenciais não tem conteúdo válido.");

            if (doc.RootElement.TryGetProperty("Ciphertext", out JsonElement cipherProp) ||
                doc.RootElement.TryGetProperty("ciphertext", out cipherProp))
            {
                int version = 1;
                if (doc.RootElement.TryGetProperty("EnvelopeVersion", out JsonElement verProp) ||
                    doc.RootElement.TryGetProperty("envelopeVersion", out verProp))
                {
                    if (verProp.ValueKind != JsonValueKind.Number || !verProp.TryGetInt32(out version))
                        throw new InvalidDataException("O cofre local de credenciais usa uma proteção inválida.");
                }
                if (version != 1)
                    throw new InvalidDataException("O cofre local de credenciais usa uma proteção incompatível.");

                string? base64 = cipherProp.ValueKind == JsonValueKind.String ? cipherProp.GetString() : null;
                if (string.IsNullOrWhiteSpace(base64))
                    throw new InvalidDataException("O cofre local de credenciais está incompleto.");

                byte[] decrypted;
                try
                {
                    decrypted = ProtectedData.Unprotect(
                        Convert.FromBase64String(base64),
                        Entropy(profileId),
                        DataProtectionScope.CurrentUser);
                }
                catch (Exception ex) when (ex is CryptographicException or FormatException)
                {
                    throw new InvalidDataException(
                        "O cofre local de credenciais não pode ser lido por este usuário do Windows.", ex);
                }

                try
                {
                    return CredentialVaultV1.Deserialize(Encoding.UTF8.GetString(decrypted));
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(decrypted);
                }
            }
        }

        // Transparently import an unencrypted V1 vault document if present so it
        // is re-protected with DPAPI on the next write without losing entries.
        _ = Entropy(profileId);
        return CredentialVaultV1.Deserialize(storedJson);
    }
}
