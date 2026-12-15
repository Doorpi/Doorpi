using System.Diagnostics;
using System.IO;
using System.Text.Json;
using Doorpi.ProfileSync;
using Doorpi.Storage;

namespace Doorpi;

public partial class MainWindow
{
    private const string CredentialVaultFileName = "credential-vault.json";
    private const string CredentialBaseFileName = "credential-vault-base.json";
    private const string CredentialStateFileName = "credential-sync-state.json";
    private const string CredentialConflictsFolderName = "credential-conflicts";
    private const int CredentialConflictRetention = 10;

    private readonly object _credentialSyncLock = new();
    private readonly SemaphoreSlim _credentialSyncGate = new(1, 1);
    private CancellationTokenSource? _scheduledCredentialSync;

    private string CredentialUserDirectory(string owner) =>
        Path.Combine(dataFolder, "users", GoogleOAuthClient.SafeProfileId(owner));
    private string CredentialVaultPath(string owner) => Path.Combine(CredentialUserDirectory(owner), CredentialVaultFileName);
    private string CredentialBasePath(string owner) => Path.Combine(CredentialUserDirectory(owner), CredentialBaseFileName);
    private string CredentialStatePath(string owner) => Path.Combine(CredentialUserDirectory(owner), CredentialStateFileName);

    private string[] CredentialSourcePaths(string owner)
    {
        string directory = CredentialUserDirectory(owner);
        return new[]
        {
            RetroLocalPath(owner),
            Doorpi.Steam.SteamProfileStore.SessionPath(directory),
            Doorpi.Steam.SteamProfileStore.PersonalPath(directory),
            Path.Combine(directory, "steam-connection.json"),
            SocialStatePath(owner)
        };
    }

    private string CredentialSourceStamp(string owner) =>
        StateStorage.ReadChangeStamp(CredentialSourcePaths(owner));

    private static CredentialVaultV1 ReadCredentialVaultDocument(string owner, string path, string description)
    {
        Exception? failure = null;
        foreach (string candidate in new[] { path, path + ".bak" })
        {
            if (!StateStorage.Exists(candidate)) continue;
            try
            {
                return CredentialVaultLocalProtection.Unprotect(owner, StateStorage.ReadAllText(candidate));
            }
            catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
            {
                failure = ex;
            }
        }
        if (failure != null)
            throw new InvalidDataException(
                "O " + description + " está corrompido. A sincronização foi interrompida para não perder dados.", failure);
        return CredentialVaultV1.Empty();
    }

    private static CredentialVaultV1? ReadOptionalCredentialVault(string owner, string path, string description)
    {
        if (!StateStorage.Exists(path) && !StateStorage.Exists(path + ".bak")) return null;
        return ReadCredentialVaultDocument(owner, path, description);
    }

    private static CredentialSyncState ReadCredentialSyncState(string path)
    {
        if (!StateStorage.Exists(path)) return new CredentialSyncState();
        try
        {
            return JsonSerializer.Deserialize<CredentialSyncState>(StateStorage.ReadAllText(path))
                   ?? new CredentialSyncState();
        }
        catch (JsonException ex)
        {
            // Derived cache only: the vault and its merge base are authoritative.
            Debug.WriteLine("[CredentialSync] Estado derivado inválido: " + ex.GetType().Name);
            return new CredentialSyncState();
        }
    }

    private bool IsCurrentCredentialSession(string owner, long generation) =>
        _cleanupAndExitStarted == 0 &&
        string.Equals(owner, currentUserId, StringComparison.OrdinalIgnoreCase) &&
        generation == Interlocked.Read(ref _themeProfileGeneration);

    private void CancelScheduledCredentialSync()
    {
        lock (_credentialSyncLock)
        {
            _scheduledCredentialSync?.Cancel();
            _scheduledCredentialSync = null;
        }
    }

    private void ScheduleCredentialSync(string? owner = null, int delayMs = 2500, bool forcePull = false)
    {
        if (LocalTestMode.Enabled) return;
        string rawId = string.IsNullOrWhiteSpace(owner) ? currentUserId : owner;
        string id = NormalizeProfileSyncId(rawId);
        if (string.IsNullOrWhiteSpace(id) || string.Equals(id, "default", StringComparison.OrdinalIgnoreCase)) return;
        if (!string.Equals(id, currentUserId, StringComparison.OrdinalIgnoreCase)) return;

        var cts = new CancellationTokenSource();
        lock (_credentialSyncLock)
        {
            _scheduledCredentialSync?.Cancel();
            _scheduledCredentialSync = cts;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(Math.Max(0, delayMs), cts.Token).ConfigureAwait(false);
                await SyncCredentialVaultAsync(id, forcePull, cts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                Debug.WriteLine("[CredentialSync] Agendamento: " + ex.GetType().Name);
            }
            finally
            {
                lock (_credentialSyncLock)
                {
                    if (ReferenceEquals(_scheduledCredentialSync, cts)) _scheduledCredentialSync = null;
                    cts.Dispose();
                }
            }
        });
    }

    private async Task SyncCredentialVaultAsync(string owner, bool forcePull, CancellationToken token)
    {
        if (LocalTestMode.Enabled) return;
        owner = NormalizeProfileSyncId(owner);
        if (string.IsNullOrWhiteSpace(owner) || string.Equals(owner, "default", StringComparison.OrdinalIgnoreCase)) return;

        long generation = Interlocked.Read(ref _themeProfileGeneration);
        if (!IsCurrentCredentialSession(owner, generation)) return;
        if (IsGameplayBackgroundMode)
        {
            ScheduleCredentialSync(owner, 60000, forcePull);
            return;
        }

        await _credentialSyncGate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            token.ThrowIfCancellationRequested();
            if (!IsCurrentCredentialSession(owner, generation)) return;

            string vaultPath = CredentialVaultPath(owner);
            string basePath = CredentialBasePath(owner);
            string statePath = CredentialStatePath(owner);
            CredentialSyncState state = ReadCredentialSyncState(statePath);
            CredentialVaultV1 stored = ReadCredentialVaultDocument(owner, vaultPath, "cofre de credenciais local");
            CredentialVaultV1? baseline = ReadOptionalCredentialVault(owner, basePath, "base do cofre de credenciais");

            string stamp = CredentialSourceStamp(owner);
            if (!forcePull && baseline != null && state.LastSourceStamp.Length > 0 &&
                string.Equals(state.LastSourceStamp, stamp, StringComparison.Ordinal) &&
                state.LastSyncedAtUtc is { } last &&
                DateTimeOffset.UtcNow - last < TimeSpan.FromMinutes(2))
                return;

            StorageSnapshot sourceBefore = StateStorage.ReadSnapshot(CredentialSourcePaths(owner));
            DateTimeOffset now = DateTimeOffset.UtcNow;
            string deviceId = GetProfileSyncDeviceId();
            CredentialVaultV1 local = BuildLocalCredentialVault(owner, stored, baseline, now, deviceId);

            // Local-first durability: persist observed links, rotations and explicit tombstones
            // protected by DPAPI in SQLite before attempting network I/O or checking Drive auth,
            // so offline timestamps and unlinks survive app exit or temporary disconnection.
            if (!string.Equals(local.ContentHash(), stored.ContentHash(), StringComparison.Ordinal))
            {
                StorageSnapshot sourceCheck = StateStorage.ReadSnapshot(CredentialSourcePaths(owner));
                if (!SameRevisions(sourceBefore, sourceCheck))
                {
                    ScheduleCredentialSync(owner, 800, forcePull);
                    return;
                }
                StateStorage.WriteAllText(vaultPath, CredentialVaultLocalProtection.Protect(owner, local));
                stored = local.Clone();
            }

            if (!await ProfileSyncService.HasStoredAuthorizationAsync(owner).ConfigureAwait(false)) return;

            CredentialSyncResult result = await ProfileSyncService
                .SyncCredentialsAsync(
                    owner,
                    local,
                    baseline,
                    token,
                    knownRemoteRevision: forcePull ? null : state.RemoteRevision)
                .ConfigureAwait(false);
            if (!IsCurrentCredentialSession(owner, generation)) return;
            if (result.Status is SyncStatus.Disconnected or SyncStatus.Offline or
                SyncStatus.AuthenticationRequired or SyncStatus.Failed)
            {
                Debug.WriteLine("[CredentialSync] " + result.Status + ": " + result.Message);
                return;
            }

            StorageSnapshot sourceAfter = StateStorage.ReadSnapshot(CredentialSourcePaths(owner));
            if (!SameRevisions(sourceBefore, sourceAfter))
            {
                // A local link changed while the cloud vault was being read.
                // Never apply an older cloud view over it; merge again.
                ScheduleCredentialSync(owner, 1200, forcePull: true);
                return;
            }

            var failures = new List<string>();
            ApplyCredentialVault(owner, generation, result.Merged, baseline, failures);
            SaveCredentialConflicts(owner, result.ConflictLosers);

            var writes = new Dictionary<string, string?>();
            string mergedHash = result.Merged.ContentHash();
            if (!StateStorage.Exists(vaultPath) ||
                !string.Equals(mergedHash, stored.ContentHash(), StringComparison.Ordinal))
            {
                writes[vaultPath] = CredentialVaultLocalProtection.Protect(owner, result.Merged);
            }
            if (failures.Count == 0)
            {
                if (baseline == null || !string.Equals(mergedHash, baseline.ContentHash(), StringComparison.Ordinal))
                    writes[basePath] = CredentialVaultLocalProtection.Protect(owner, result.Merged);
                state.ProfileId = owner;
                state.RemoteRevision = result.RemoteRevision;
                state.LastMergedHash = mergedHash;
                state.LastSyncedAtUtc = DateTimeOffset.UtcNow;
                state.LastSourceStamp = CredentialSourceStamp(owner);
                writes[statePath] = JsonSerializer.Serialize(state);
            }
            if (writes.Count > 0) StateStorage.WriteBatch(writes);

            if (failures.Count > 0)
            {
                Debug.WriteLine("[CredentialSync] Aplicação parcial preservada para nova tentativa: " +
                                string.Join("; ", failures));
                ScheduleCredentialSync(owner, 30000, forcePull: true);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex)
        {
            Debug.WriteLine("[CredentialSync] " + ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            _credentialSyncGate.Release();
        }
    }

    private static bool SameRevisions(StorageSnapshot before, StorageSnapshot after)
    {
        if (before.Revisions.Count != after.Revisions.Count) return false;
        foreach (var item in before.Revisions)
            if (!after.Revisions.TryGetValue(item.Key, out long revision) || revision != item.Value) return false;
        return true;
    }

    private void SaveCredentialConflicts(string owner, CredentialVaultV1 losers)
    {
        if (losers == null || losers.Entries.Count == 0) return;
        try
        {
            string directory = Path.Combine(CredentialUserDirectory(owner), CredentialConflictsFolderName);
            string suffix = Guid.NewGuid().ToString("N")[..6];
            string path = Path.Combine(directory,
                $"{DateTime.UtcNow:yyyyMMddTHHmmssfffZ}-{suffix}.json");
            StateStorage.WriteAllText(path, CredentialVaultLocalProtection.Protect(owner, losers), keepBackup: false);

            var documents = StateStorage.EnumerateDocuments(directory, "*.json")
                .OrderByDescending(item => item, StringComparer.OrdinalIgnoreCase).ToList();
            foreach (string expired in documents.Skip(CredentialConflictRetention))
            {
                StateStorage.WriteBatch(new Dictionary<string, string?>
                {
                    [expired] = null,
                    [expired + ".bak"] = null
                });
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine("[CredentialSync] Backup de conflito indisponível: " + ex.GetType().Name);
        }
    }
}
