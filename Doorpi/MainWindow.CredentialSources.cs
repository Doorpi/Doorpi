using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Doorpi.ProfileSync;
using Doorpi.Social;
using Doorpi.Steam;
using Doorpi.Storage;

namespace Doorpi;

public partial class MainWindow
{
    private const string RetroCredentialKind = "api-key";
    private const string SteamSessionKind = "session";
    private const string SteamPersonalKind = "personal";
    private const string SocialSessionKind = "session";

    private static readonly JsonSerializerOptions CredentialJson = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private CredentialVaultV1 BuildLocalCredentialVault(string owner, CredentialVaultV1 stored,
        CredentialVaultV1? baseline, DateTimeOffset now, string deviceId)
    {
        CredentialVaultV1 vault = stored.Clone();
        ReconcileRetroCredential(owner, vault, baseline, now, deviceId);
        ReconcileSteamCredentials(owner, vault, baseline, now, deviceId);
        ReconcileSocialCredential(owner, vault, baseline, now, deviceId);
        return vault.Normalize().Validate();
    }

    private static bool InBaseline(CredentialVaultV1? baseline, CredentialEntryV1 entry) =>
        baseline?.Entries.Any(candidate =>
            string.Equals(candidate.Key, entry.Key, StringComparison.Ordinal) && !candidate.Deleted) == true;

    // Absence only becomes a removal when this machine already knew the
    // credential: it was in the last merge base or was observed here. A failed
    // apply or an unreadable file must never look like a deliberate unlink.
    private static bool ShouldTombstone(CredentialVaultV1? baseline, CredentialEntryV1 entry, string deviceId) =>
        InBaseline(baseline, entry) ||
        (entry.DeviceId.Length > 0 && string.Equals(entry.DeviceId, deviceId, StringComparison.Ordinal));

    private static void UpsertObserved(CredentialVaultV1 vault, CredentialEntryV1? stored,
        CredentialEntryV1 observed, DateTimeOffset now, string deviceId)
    {
        CredentialEntryV1 reconciled = CredentialVaultMerge.Observe(stored, observed, now, deviceId);
        vault.Entries.RemoveAll(entry => string.Equals(entry.Key, reconciled.Key, StringComparison.Ordinal));
        vault.Entries.Add(reconciled);
    }

    private static void UpsertTombstone(CredentialVaultV1 vault, CredentialEntryV1 stored,
        DateTimeOffset now, string deviceId)
    {
        CredentialEntryV1? tombstone = CredentialVaultMerge.Tombstone(stored, now, deviceId);
        if (tombstone == null) return;
        vault.Entries.RemoveAll(entry => string.Equals(entry.Key, tombstone.Key, StringComparison.Ordinal));
        vault.Entries.Add(tombstone);
    }

    private static string UnprotectRetroCredential(string owner, string accountId, string protectedKey)
    {
        byte[] bytes;
        try
        {
            bytes = ProtectedData.Unprotect(Convert.FromBase64String(protectedKey),
                RetroEntropy(owner, accountId), DataProtectionScope.CurrentUser);
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException)
        {
            throw new InvalidDataException(
                "A chave RetroAchievements local não pode ser lida por este usuário do Windows.", ex);
        }
        try { return Encoding.UTF8.GetString(bytes); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    private void ReconcileRetroCredential(string owner, CredentialVaultV1 vault, CredentialVaultV1? baseline,
        DateTimeOffset now, string deviceId)
    {
        const string provider = CredentialProviders.RetroAchievements;
        string path = RetroLocalPath(owner);
        RetroLocalLink? link = null;
        if (StateStorage.Exists(path))
        {
            try { link = JsonSerializer.Deserialize<RetroLocalLink>(StateStorage.ReadAllText(path)); }
            catch (JsonException ex)
            {
                throw new InvalidDataException("O vínculo RetroAchievements local está corrompido.", ex);
            }
            if (link?.Collection?.Connection == null || string.IsNullOrWhiteSpace(link.ProtectedKey) ||
                string.IsNullOrWhiteSpace(link.Collection.Connection.Id))
                throw new InvalidDataException("O vínculo RetroAchievements local está incompleto.");
        }

        string currentId = link?.Collection.Connection.Id ?? "";
        if (link != null)
        {
            string secret = UnprotectRetroCredential(owner, currentId, link.ProtectedKey);
            UpsertObserved(vault, vault.Find(provider, currentId, RetroCredentialKind), new CredentialEntryV1
            {
                Provider = provider,
                AccountId = currentId,
                Kind = RetroCredentialKind,
                Secret = secret,
                Label = link.Collection.Connection.DisplayName
            }, now, deviceId);
        }

        foreach (CredentialEntryV1 entry in vault.Entries
                     .Where(entry => entry.Provider == provider && entry.Kind == RetroCredentialKind &&
                                     !entry.Deleted && entry.AccountId != currentId)
                     .ToList())
        {
            if (ShouldTombstone(baseline, entry, deviceId)) UpsertTombstone(vault, entry, now, deviceId);
        }
    }

    private void ReconcileSteamCredentials(string owner, CredentialVaultV1 vault, CredentialVaultV1? baseline,
        DateTimeOffset now, string deviceId)
    {
        const string provider = CredentialProviders.Steam;
        string directory = CredentialUserDirectory(owner);
        var observed = new HashSet<string>(StringComparer.Ordinal);
        bool expiredMarker = SteamProfileStore.HasExpiredSessionMarker(directory);

        SteamSession? session = null;
        if (SteamProfileStore.HasSession(directory))
            session = SteamProfileStore.ReadSession(directory);
        if (session != null && SteamLinkClient.ValidToken(session.Token))
        {
            var entry = new CredentialEntryV1
            {
                Provider = provider,
                AccountId = session.SteamId,
                Kind = SteamSessionKind,
                Secret = session.Token,
                Label = session.SteamId
            };
            UpsertObserved(vault, vault.Find(provider, session.SteamId, SteamSessionKind), entry, now, deviceId);
            observed.Add(entry.Key);
        }

        if (StateStorage.Exists(SteamProfileStore.PersonalPath(directory)))
        {
            SteamPersonalAccess personal = SteamPersonalAccess.Read(directory);
            string accountId = session?.SteamId ?? SteamProfileStore.PersonalAccount(directory);
            if (!SteamLinkClient.ValidSteamId(accountId))
                throw new InvalidDataException("A chave pessoal Steam local não tem uma conta identificável.");
            var entry = new CredentialEntryV1
            {
                Provider = provider,
                AccountId = accountId,
                Kind = SteamPersonalKind,
                Secret = personal.ExportSecret(),
                Label = accountId
            };
            UpsertObserved(vault, vault.Find(provider, accountId, SteamPersonalKind), entry, now, deviceId);
            observed.Add(entry.Key);
        }

        foreach (CredentialEntryV1 entry in vault.Entries
                     .Where(entry => entry.Provider == provider && !entry.Deleted && !observed.Contains(entry.Key))
                     .ToList())
        {
            // Automatic browser-token expiry writes "null" to steam-session.json.
            // Never mistake an expired token for an explicit unlink by the user.
            if (expiredMarker && entry.Kind == SteamSessionKind) continue;
            if (ShouldTombstone(baseline, entry, deviceId)) UpsertTombstone(vault, entry, now, deviceId);
        }
    }

    private void ReconcileSocialCredential(string owner, CredentialVaultV1 vault, CredentialVaultV1? baseline,
        DateTimeOffset now, string deviceId)
    {
        // Release builds keep the vault entries untouched: the service being
        // unavailable on this machine is not a removal.
        if (!SocialEnabled) return;
        const string provider = CredentialProviders.DoorpiSocial;
        Uri? api = ResolveSocialApiBase();
        if (api == null) return;
        string path = SocialStatePath(owner);

        SocialState? state = null;
        if (StateStorage.Exists(path))
        {
            SocialEnvelope envelope;
            try { envelope = JsonSerializer.Deserialize<SocialEnvelope>(StateStorage.ReadAllText(path))
                    ?? throw new InvalidDataException("Sessão Social ilegível."); }
            catch (JsonException ex) { throw new InvalidDataException("Sessão Social ilegível.", ex); }
            if (envelope.Api != api.AbsoluteUri) return;
            state = ReadSocialState(path, api);
            if (state == null) throw new InvalidDataException("Sessão Social incompleta.");
        }

        if (state != null && !string.IsNullOrWhiteSpace(state.ConnectionId))
        {
            UpsertObserved(vault, vault.Find(provider, state.ConnectionId, SocialSessionKind), new CredentialEntryV1
            {
                Provider = provider,
                AccountId = state.ConnectionId,
                Kind = SocialSessionKind,
                Secret = JsonSerializer.Serialize(state.Session),
                ApiBase = api.AbsoluteUri,
                Label = state.Session.Name
            }, now, deviceId);
            return;
        }

        foreach (CredentialEntryV1 entry in vault.Entries
                     .Where(entry => entry.Provider == provider && entry.Kind == SocialSessionKind &&
                                     !entry.Deleted && ShouldTombstone(baseline, entry, deviceId))
                     .ToList())
            UpsertTombstone(vault, entry, now, deviceId);
    }

    private void ApplyCredentialVault(string owner, long generation, CredentialVaultV1 vault,
        CredentialVaultV1? baseline, List<string> failures)
    {
        if (!IsCurrentCredentialSession(owner, generation)) return;
        ApplyRetroCredentials(owner, generation, vault, failures);
        if (!IsCurrentCredentialSession(owner, generation)) return;
        ApplySteamCredentials(owner, generation, vault, baseline, failures);
        if (!IsCurrentCredentialSession(owner, generation)) return;
        ApplySocialCredential(owner, generation, vault, failures);
    }

    private RetroLocalLink? ReadRetroLinkDocument(string path)
    {
        if (!StateStorage.Exists(path)) return null;
        try
        {
            RetroLocalLink? link = JsonSerializer.Deserialize<RetroLocalLink>(StateStorage.ReadAllText(path));
            if (link?.Collection?.Connection == null || string.IsNullOrWhiteSpace(link.ProtectedKey) ||
                string.IsNullOrWhiteSpace(link.Collection.Connection.Id))
                throw new InvalidDataException("Vínculo local ilegível.");
            link.Collection.Validate();
            return link;
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("O vínculo RetroAchievements local está corrompido.", ex);
        }
    }

    private void ApplyRetroCredentials(string owner, long generation, CredentialVaultV1 vault, List<string> failures)
    {
        const string provider = CredentialProviders.RetroAchievements;
        string path = RetroLocalPath(owner);
        try
        {
            long revision = StateStorage.GetRevision(path);
            RetroLocalLink? current = ReadRetroLinkDocument(path);
            bool removed = false;

            foreach (CredentialEntryV1 tombstone in vault.Entries.Where(entry =>
                         entry.Provider == provider && entry.Kind == RetroCredentialKind && entry.Deleted &&
                         current != null && current.Collection.Connection.Id == entry.AccountId).ToList())
            {
                if (!IsCurrentCredentialSession(owner, generation)) return;
                StateStorage.WriteBatchIfRevision(
                    new Dictionary<string, string?> { [path] = null, [path + ".bak"] = null },
                    new Dictionary<string, long> { [path] = revision });
                removed = true;
                current = null;
                revision = StateStorage.GetRevision(path);
            }

            CredentialEntryV1? live = vault.Entries
                .Where(entry => entry.Provider == provider && entry.Kind == RetroCredentialKind && !entry.Deleted)
                .OrderByDescending(entry => entry.UpdatedAtUtc)
                .ThenByDescending(entry => entry.DeviceId, StringComparer.Ordinal)
                .FirstOrDefault();
            if (live == null)
            {
                if (removed)
                {
                    _ = Dispatcher.InvokeAsync(() =>
                    {
                        if (!IsCurrentCredentialSession(owner, generation)) return;
                        ResetRetroSession();
                        PostProfileSyncMessage(new { type = "doorpiTrophiesChanged", profileId = owner });
                    });
                }
                return;
            }
            if (current != null && current.Collection.Connection.Id != live.AccountId)
            {
                failures.Add("RetroAchievements: outra conta já está vinculada neste perfil");
                return;
            }

            if (current != null && current.Collection.Connection.Id == live.AccountId)
            {
                bool sameKey = false;
                try
                {
                    sameKey = string.Equals(
                        UnprotectRetroCredential(owner, live.AccountId, current.ProtectedKey),
                        live.Secret, StringComparison.Ordinal);
                }
                catch (InvalidDataException) { }
                if (sameKey) return;
            }
            if (!IsCurrentCredentialSession(owner, generation)) return;
            string protectedKey = ProtectRetroKey(owner, live.AccountId, live.Secret);
            RetroCollection collection = current?.Collection ?? new RetroCollection(
                new RetroAccount(live.AccountId,
                    string.IsNullOrWhiteSpace(live.Label) ? live.AccountId : live.Label, null, null), true,
                Array.Empty<RetroGame>());
            var link = new RetroLocalLink(protectedKey, collection);
            StateStorage.WriteBatchIfRevision(
                new Dictionary<string, string?> { [path] = JsonSerializer.Serialize(link), [path + ".bak"] = null },
                new Dictionary<string, long> { [path] = revision });

            // ResetRetroSession increments _retroSchedule, so it must execute before
            // ScheduleRetroRefresh(sync: true) on the UI dispatcher. Passing sync: true
            // is required when retro-local.json exists so the collection is fetched.
            _ = Dispatcher.InvokeAsync(() =>
            {
                if (!IsCurrentCredentialSession(owner, generation)) return;
                ResetRetroSession();
                PostProfileSyncMessage(new { type = "doorpiTrophiesChanged", profileId = owner });
                ScheduleRetroRefresh(owner, generation, sync: true);
            });
        }
        catch (StorageConflictException)
        {
            failures.Add("RetroAchievements: o vínculo local mudou durante a aplicação");
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException or CryptographicException)
        {
            failures.Add("RetroAchievements: " + ex.GetType().Name);
        }
    }

    private void ApplySteamCredentials(string owner, long generation, CredentialVaultV1 vault,
        CredentialVaultV1? baseline, List<string> failures)
    {
        const string provider = CredentialProviders.Steam;
        string directory = CredentialUserDirectory(owner);
        var groups = vault.Entries
            .Where(entry => entry.Provider == provider)
            .GroupBy(entry => entry.AccountId, StringComparer.Ordinal)
            .OrderBy(group => group.All(entry => entry.Deleted) ? 0 : 1)
            .ToList();
        // A Doorpi profile owns one Steam account. When several machines
        // contributed different accounts, only the local one (or the newest
        // one on a fresh machine) may write; the others stay in the vault.
        string? preferredAccount = groups
            .Where(group => group.Any(entry => !entry.Deleted))
            .OrderByDescending(group => group.Max(entry => entry.UpdatedAtUtc))
            .ThenByDescending(group => group.Key, StringComparer.Ordinal)
            .FirstOrDefault()?.Key;

        foreach (var group in groups)
        {
            if (!IsCurrentCredentialSession(owner, generation)) return;
            try
            {
                string steamId = group.Key;
                if (!SteamLinkClient.ValidSteamId(steamId))
                {
                    failures.Add("Steam: conta sincronizada inválida");
                    continue;
                }
                CredentialEntryV1? sessionEntry = group
                    .Where(entry => entry.Kind == SteamSessionKind)
                    .OrderByDescending(entry => entry.UpdatedAtUtc).ThenByDescending(entry => entry.DeviceId, StringComparer.Ordinal)
                    .FirstOrDefault();
                CredentialEntryV1? personalEntry = group
                    .Where(entry => entry.Kind == SteamPersonalKind)
                    .OrderByDescending(entry => entry.UpdatedAtUtc).ThenByDescending(entry => entry.DeviceId, StringComparer.Ordinal)
                    .FirstOrDefault();
                string? sessionToken = sessionEntry is { Deleted: false } ? sessionEntry.Secret : null;
                string? personalKey = personalEntry is { Deleted: false } ? personalEntry.Secret : null;

                bool expiredMarker = SteamProfileStore.HasExpiredSessionMarker(directory);
                if (expiredMarker && sessionToken != null)
                {
                    string? baseToken = baseline?.Find(provider, steamId, SteamSessionKind) is { Deleted: false } baseSession
                        ? baseSession.Secret
                        : null;
                    if (baseToken != null && string.Equals(baseToken, sessionToken, StringComparison.Ordinal))
                    {
                        // Do not reactivate a browser session token that already expired locally;
                        // only adopt a newer token published by another machine.
                        sessionToken = null;
                    }
                }

                bool removePersonal = personalEntry?.Deleted == true;
                bool wantsSession = sessionToken != null || personalKey != null;
                bool removeSession = !wantsSession && sessionEntry?.Deleted == true;
                if (!wantsSession && !removeSession && !removePersonal) continue;

                SteamSession? existingSession = SteamProfileStore.HasSession(directory)
                    ? SteamProfileStore.ReadSession(directory)
                    : null;
                string existingPersonal = StateStorage.Exists(SteamProfileStore.PersonalPath(directory))
                    ? SteamPersonalAccess.Read(directory).ExportSecret()
                    : "";
                string localAccount = existingSession?.SteamId ?? "";
                if (localAccount.Length > 0 && localAccount != steamId && wantsSession)
                {
                    failures.Add("Steam: outra conta já está vinculada neste perfil");
                    continue;
                }
                if (wantsSession && localAccount.Length == 0 && preferredAccount != null &&
                    group.Key != preferredAccount)
                    continue;

                bool desiredPersonal = personalKey != null &&
                    (sessionToken == null || existingSession == null || existingPersonal.Length == 0 || (existingSession.Personal ?? true));

                bool sessionChange = wantsSession
                    ? existingSession == null ||
                      !string.Equals(existingSession.Token, sessionToken ?? "", StringComparison.Ordinal) ||
                      existingSession.Personal != desiredPersonal
                    : removeSession && (existingSession != null || expiredMarker);
                bool personalChange = personalKey != null
                    ? !string.Equals(existingPersonal, personalKey, StringComparison.Ordinal)
                    : removePersonal && existingPersonal.Length > 0;
                if (!sessionChange && !personalChange) continue;

                if (!IsCurrentCredentialSession(owner, generation)) return;
                IReadOnlyDictionary<string, long> revisions = StateStorage.ReadRevisions(new[]
                {
                    SteamProfileStore.SessionPath(directory),
                    SteamProfileStore.PersonalPath(directory),
                    Path.Combine(directory, "steam-connection.json")
                });
                SteamProfileStore.ApplySynced(directory, steamId, sessionToken, personalKey,
                    removeSession, removePersonal, revisions, desiredPersonal);

                bool activated = wantsSession;
                bool disconnected = removeSession && !wantsSession;
                _ = Dispatcher.InvokeAsync(() =>
                {
                    if (!IsCurrentCredentialSession(owner, generation)) return;
                    if (disconnected) ResetSteamProfileSession();
                    PostProfileSyncMessage(new { type = "doorpiTrophiesChanged", profileId = owner });
                    if (activated && _interactiveUserSessionStarted) ResumePendingSteamImport(owner);
                });
            }
            catch (StorageConflictException)
            {
                failures.Add("Steam: o vínculo local mudou durante a aplicação");
            }
            catch (SteamLinkException ex)
            {
                failures.Add("Steam: " + ex.Code);
            }
            catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException or CryptographicException)
            {
                failures.Add("Steam: " + ex.GetType().Name);
            }
        }
    }

    private void ApplySocialCredential(string owner, long generation, CredentialVaultV1 vault, List<string> failures)
    {
        if (!SocialEnabled) return;
        const string provider = CredentialProviders.DoorpiSocial;
        Uri? api = ResolveSocialApiBase();
        if (api == null) return;
        string path = SocialStatePath(owner);

        try
        {
            long revision = StateStorage.GetRevision(path);
            SocialState? current = ReadSocialState(path, api);

            // Process tombstones before live entries so an account replacement on
            // another device unlinks the old session and links the new one in one pass.
            foreach (CredentialEntryV1 tombstone in vault.Entries.Where(entry =>
                         entry.Provider == provider && entry.Kind == SocialSessionKind && entry.Deleted).ToList())
            {
                if (!IsCurrentCredentialSession(owner, generation)) return;
                if (tombstone.ApiBase.Length > 0 &&
                    !string.Equals(tombstone.ApiBase, api.AbsoluteUri, StringComparison.Ordinal))
                    continue;
                if (current == null || current.ConnectionId != tombstone.AccountId) continue;

                string retroCachePath = RetroPath(owner);
                StateStorage.ExecuteTransaction(() =>
                {
                    StateStorage.WriteBatchIfRevision(
                        new Dictionary<string, string?> { [path] = null, [path + ".bak"] = null },
                        new Dictionary<string, long> { [path] = revision });
                    StateStorage.WriteBatch(new Dictionary<string, string?>
                    {
                        [retroCachePath] = null,
                        [retroCachePath + ".bak"] = null
                    });
                });
                _retroCache = null;
                UpdateSyncedSocialConnectionName(owner, generation, "");
                current = null;
                revision = StateStorage.GetRevision(path);
            }

            CredentialEntryV1? live = vault.Entries
                .Where(entry => entry.Provider == provider && entry.Kind == SocialSessionKind && !entry.Deleted)
                .OrderByDescending(entry => entry.UpdatedAtUtc)
                .ThenByDescending(entry => entry.DeviceId, StringComparer.Ordinal)
                .FirstOrDefault();
            if (live == null) return;

            if (live.ApiBase.Length > 0 &&
                !string.Equals(live.ApiBase, api.AbsoluteUri, StringComparison.Ordinal))
            {
                failures.Add("Doorpi Social: endereço da API diferente");
                return;
            }
            if (current != null && current.ConnectionId != live.AccountId)
            {
                failures.Add("Doorpi Social: outra conta já está vinculada neste perfil");
                return;
            }

            SocialSession session = JsonSerializer.Deserialize<SocialSession>(live.Secret, CredentialJson)
                ?? throw new InvalidDataException("Sessão Social sincronizada inválida.");
            if (string.IsNullOrWhiteSpace(session.Access) || string.IsNullOrWhiteSpace(session.Refresh))
                throw new InvalidDataException("Sessão Social sincronizada incompleta.");
            string displayName = string.IsNullOrWhiteSpace(session.Name) ? live.Label : session.Name;
            if (current != null &&
                string.Equals(current.Session.Access, session.Access, StringComparison.Ordinal) &&
                string.Equals(current.Session.Refresh, session.Refresh, StringComparison.Ordinal))
            {
                if (!string.IsNullOrWhiteSpace(displayName))
                    UpdateSyncedSocialConnectionName(owner, generation, displayName);
                return;
            }
            if (!IsCurrentCredentialSession(owner, generation)) return;
            var state = new SocialState(session, live.AccountId, current?.ConnectionId == live.AccountId ? current.Digest : "");
            byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(state);
            byte[] encrypted;
            try
            {
                encrypted = ProtectedData.Protect(bytes, SocialEntropy(path, api),
                    DataProtectionScope.CurrentUser);
            }
            finally { CryptographicOperations.ZeroMemory(bytes); }
            string encoded;
            try
            {
                encoded = JsonSerializer.Serialize(
                    new SocialEnvelope(api.AbsoluteUri, Convert.ToBase64String(encrypted)));
            }
            finally { CryptographicOperations.ZeroMemory(encrypted); }
            StateStorage.WriteBatchIfRevision(
                new Dictionary<string, string?> { [path] = encoded },
                new Dictionary<string, long> { [path] = revision });
            UpdateSyncedSocialConnectionName(owner, generation, displayName);
            ScheduleSocialSync(owner, verifyConnection: true);
        }
        catch (StorageConflictException)
        {
            failures.Add("Doorpi Social: a sessão local mudou durante a aplicação");
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException or CryptographicException or JsonException)
        {
            failures.Add("Doorpi Social: " + ex.GetType().Name);
        }
    }

    private void UpdateSyncedSocialConnectionName(string owner, long generation, string displayName)
    {
        if (!IsCurrentCredentialSession(owner, generation)) return;
        try
        {
            UserProfile? current = FindProfileForSync(owner);
            if (current != null && string.Equals(current.SocialConnectionName ?? "", displayName ?? "", StringComparison.Ordinal))
                return;

            string profilePath = Path.Combine(CredentialUserDirectory(owner), "user.json");
            long revision = StateStorage.GetRevision(profilePath);
            if (_interactiveUserSessionStarted)
            {
                PersistSocialConnection(profilePath, owner, generation, revision, displayName ?? "");
            }
            else
            {
                StateStorage.ExecuteTransaction(() =>
                {
                    if (!IsCurrentCredentialSession(owner, generation)) return;
                    long actual = StateStorage.GetRevision(profilePath);
                    if (actual != revision) throw new StorageConflictException(profilePath, revision, actual);
                    string patch = JsonSerializer.Serialize(new { SocialConnectionName = displayName ?? "" });
                    StateStorage.UpdateCollectionItem(profilePath, owner, patch, revision);
                    StateStorage.UpdateCollectionItem(profilesFile, owner, patch, StateStorage.GetRevision(profilesFile));
                });
            }

            UserProfile? updated = FindProfileForSync(owner);
            if (updated != null)
            {
                _ = Dispatcher.InvokeAsync(() =>
                {
                    if (!IsCurrentCredentialSession(owner, generation) || !_interactiveUserSessionStarted) return;
                    webView?.CoreWebView2?.PostWebMessageAsString(JsonSerializer.Serialize(BuildCurrentUserPayload(updated)));
                    PostProfileSyncMessage(new { type = "doorpiTrophiesChanged", profileId = owner });
                });
            }
        }
        catch (Exception ex) when (ex is StorageConflictException or InvalidOperationException or IOException or UnauthorizedAccessException or KeyNotFoundException)
        {
            // Cosmetic display name sync; the encrypted session itself is authoritative.
        }
    }
}
