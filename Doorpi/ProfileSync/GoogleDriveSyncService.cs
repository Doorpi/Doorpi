using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using Google;
using Google.Apis.Auth.OAuth2.Responses;

namespace Doorpi.ProfileSync;

public sealed class GoogleDriveSyncService
{
    public const string RemoteProfileFileName = "doorpi-profile.json";
    public const string RemoteProfilePhotoFileName = "doorpi-profile-photo.jpg";
    public const string RemoteProfileCoverFileName = "doorpi-profile-cover.jpg";
    public const string RemoteCredentialFileName = "doorpi-credentials.json";
    private const int MaxCredentialFileBytes = 1_500_000;

    private readonly string _dataFolder;
    private readonly string _applicationName;
    private readonly GoogleOAuthClient _oauth;
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _profileGates = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _credentialGates = new(StringComparer.OrdinalIgnoreCase);

    public GoogleDriveSyncService(
        string credentialsPath,
        string dataFolder,
        string applicationName = "Doorpi")
    {
        _dataFolder = Path.GetFullPath(dataFolder ?? throw new ArgumentNullException(nameof(dataFolder)));
        _applicationName = string.IsNullOrWhiteSpace(applicationName) ? "Doorpi" : applicationName;
        _oauth = new GoogleOAuthClient(
            credentialsPath,
            Path.Combine(_dataFolder, "GoogleTokens"));
    }

    public async Task<ProfileSyncResult> ConnectAsync(
        string profileId,
        Action? onAuthorizationCompleted = null,
        CancellationToken cancellationToken = default)
    {
        SemaphoreSlim gate = Gate(profileId);
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            using GoogleOAuthSession session = await _oauth.ConnectAsync(
                    profileId,
                    onAuthorizationCompleted,
                    cancellationToken)
                .ConfigureAwait(false);
            using var drive = new GoogleDriveAppDataClient(session, _applicationName);
            RemoteAppDataFile? remote = await drive.FindFileAsync(RemoteProfileFileName, cancellationToken)
                .ConfigureAwait(false);

            ProfileSyncLocalStore store = Store(profileId);
            ProfileSyncState state = await store.LoadStateAsync(cancellationToken).ConfigureAwait(false);
            state.ProfileId = profileId;
            state.IsConnected = true;
            state.RemoteProfileFileId = remote?.Id ?? "";
            state.RemoteProfileRevision = remote?.Revision ?? "";
            await store.SaveStateAsync(state, cancellationToken).ConfigureAwait(false);

            return new ProfileSyncResult
            {
                Status = SyncStatus.Synced,
                Action = remote == null ? ProfileSyncAction.RemoteMissing : ProfileSyncAction.None,
                Message = remote == null
                    ? "Conta Google conectada; nenhum perfil Doorpi foi encontrado."
                    : "Google Drive conectado."
            };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return Failure(ex);
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task<ProfileConnectionStatus> GetConnectionStatusAsync(
        string profileId,
        CancellationToken cancellationToken = default)
    {
        SemaphoreSlim gate = Gate(profileId);
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            bool hasToken = await _oauth.HasStoredAuthorizationAsync(profileId).ConfigureAwait(false);
            if (!hasToken)
            {
                return new ProfileConnectionStatus
                {
                    Status = SyncStatus.Disconnected,
                    HasStoredAuthorization = false,
                    Message = "Perfil não conectado ao Google Drive."
                };
            }

            using GoogleOAuthSession? session = await _oauth.LoadExistingAsync(
                profileId,
                refreshIfExpired: true,
                cancellationToken).ConfigureAwait(false);
            if (session == null)
            {
                return new ProfileConnectionStatus
                {
                    Status = SyncStatus.Disconnected,
                    HasStoredAuthorization = false,
                    Message = "Perfil não conectado ao Google Drive."
                };
            }

            using var drive = new GoogleDriveAppDataClient(session, _applicationName);
            await drive.FindFileAsync(RemoteProfileFileName, cancellationToken).ConfigureAwait(false);
            return new ProfileConnectionStatus
            {
                Status = SyncStatus.Synced,
                HasStoredAuthorization = true,
                Message = "Google Drive conectado."
            };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            SyncStatus status = Classify(ex);
            return new ProfileConnectionStatus
            {
                Status = status,
                HasStoredAuthorization = await SafeHasTokenAsync(profileId).ConfigureAwait(false),
                Message = FailureMessage(ex, status)
            };
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task<ProfileSyncResult> DisconnectAsync(
        string profileId,
        bool deleteCloudData,
        CancellationToken cancellationToken = default)
    {
        SemaphoreSlim gate = Gate(profileId);
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (deleteCloudData)
            {
                using GoogleOAuthSession? session = await _oauth.LoadExistingAsync(
                    profileId,
                    refreshIfExpired: true,
                    cancellationToken).ConfigureAwait(false);
                if (session == null)
                    return DisconnectedResult();

                using var drive = new GoogleDriveAppDataClient(session, _applicationName);
                await drive.DeleteFileAsync(RemoteProfileFileName, cancellationToken).ConfigureAwait(false);
                await drive.DeleteFileAsync(RemoteProfilePhotoFileName, cancellationToken).ConfigureAwait(false);
                await drive.DeleteFileAsync(RemoteProfileCoverFileName, cancellationToken).ConfigureAwait(false);
                // Never leave the credential vault behind when cloud data is deleted.
                await drive.DeleteFileAsync(RemoteCredentialFileName, cancellationToken).ConfigureAwait(false);
            }

            await _oauth.DisconnectAsync(profileId, revoke: true, cancellationToken).ConfigureAwait(false);
            ProfileSyncLocalStore store = Store(profileId);
            await store.SaveStateAsync(new ProfileSyncState { ProfileId = profileId }, cancellationToken)
                .ConfigureAwait(false);
            await store.ClearPendingRemoteAsync(cancellationToken).ConfigureAwait(false);
            await store.ClearBaseSnapshotAsync(cancellationToken).ConfigureAwait(false);
            return DisconnectedResult();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return Failure(ex);
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task TransferConnectionAsync(
        string sourceProfileId,
        string targetProfileId,
        CancellationToken cancellationToken = default)
    {
        if (string.Equals(sourceProfileId, targetProfileId, StringComparison.OrdinalIgnoreCase)) return;

        await _oauth.TransferAuthorizationAsync(sourceProfileId, targetProfileId).ConfigureAwait(false);
        ProfileSyncLocalStore source = Store(sourceProfileId);
        ProfileSyncLocalStore target = Store(targetProfileId);
        ProfileSyncState state = await source.LoadStateAsync(cancellationToken).ConfigureAwait(false);
        state.ProfileId = targetProfileId;
        await target.SaveStateAsync(state, cancellationToken).ConfigureAwait(false);

        CloudProfileV1? pending = await source.LoadPendingRemoteAsync(cancellationToken).ConfigureAwait(false);
        if (pending != null)
            await target.SavePendingRemoteAsync(pending, cancellationToken).ConfigureAwait(false);
        CloudProfileV1? baseline = await source.LoadBaseSnapshotAsync(cancellationToken).ConfigureAwait(false);
        if (baseline != null)
            await target.SaveBaseSnapshotAsync(baseline, cancellationToken).ConfigureAwait(false);
        await source.ClearPendingRemoteAsync(cancellationToken).ConfigureAwait(false);
        await source.ClearBaseSnapshotAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<ProfileSyncResult> UploadProfileAsync(
        string profileId,
        CloudProfileV1 profileData,
        byte[]? profilePhoto = null,
        string? expectedRemoteRevision = null,
        CancellationToken cancellationToken = default,
        byte[]? profileCover = null)
    {
        ArgumentNullException.ThrowIfNull(profileData);
        SemaphoreSlim gate = Gate(profileId);
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            using GoogleOAuthSession? session = await RequireSessionAsync(profileId, cancellationToken)
                .ConfigureAwait(false);
            if (session == null) return DisconnectedResult();
            using var drive = new GoogleDriveAppDataClient(session, _applicationName);
            return await UploadProfileCoreAsync(
                profileId,
                profileData,
                profilePhoto,
                expectedRemoteRevision,
                drive,
                cancellationToken,
                cover: profileCover).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return Failure(ex);
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task<ProfileSyncResult> DownloadProfileAsync(
        string profileId,
        CancellationToken cancellationToken = default)
    {
        SemaphoreSlim gate = Gate(profileId);
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            using GoogleOAuthSession? session = await RequireSessionAsync(profileId, cancellationToken)
                .ConfigureAwait(false);
            if (session == null) return DisconnectedResult();
            using var drive = new GoogleDriveAppDataClient(session, _applicationName);
            RemoteProfilePayload? payload = await DownloadRemoteAsync(drive, cancellationToken).ConfigureAwait(false);
            return payload == null
                ? RemoteMissingResult()
                : DownloadResult(payload);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return Failure(ex);
        }
        finally
        {
            gate.Release();
        }
    }

    public Task<bool> HasStoredAuthorizationAsync(string profileId)
        => _oauth.HasStoredAuthorizationAsync(profileId);

    public async Task<byte[]?> DownloadProfileCoverAsync(
        string profileId,
        string expectedContentHash,
        CancellationToken cancellationToken = default)
    {
        SemaphoreSlim gate = Gate(profileId);
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            using GoogleOAuthSession? session = await RequireSessionAsync(profileId, cancellationToken).ConfigureAwait(false);
            if (session == null) return null;
            using var drive = new GoogleDriveAppDataClient(session, _applicationName);
            RemoteFileContent? file = await drive.DownloadFileAsync(RemoteProfileCoverFileName, cancellationToken).ConfigureAwait(false);
            if (file == null) return null;
            if (file.Content.Length > 24_000_000)
                throw new InvalidDataException("A capa remota excede o limite permitido.");
            string actualHash = ProfileSyncSerializer.ComputeBinaryHash(file.Content);
            if (!string.Equals(actualHash, expectedContentHash, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("A capa remota mudou durante o download.");
            return file.Content;
        }
        finally { gate.Release(); }
    }

    public Task<ProfileSyncResult> SyncAsync(
        string profileId,
        CloudProfileV1 localProfile,
        byte[]? localProfilePhoto = null,
        CancellationToken cancellationToken = default,
        byte[]? localProfileCover = null)
    {
        ArgumentNullException.ThrowIfNull(localProfile);
        return SyncAsync(profileId, () => (localProfile, localProfilePhoto, localProfileCover), cancellationToken, useStoredVerification: false);
    }

    internal async Task<ProfileSyncResult> SyncAsync(string profileId,
        Func<(CloudProfileV1 Profile, byte[]? Photo, byte[]? Cover)> createLocal,
        CancellationToken cancellationToken, bool useStoredVerification = true)
    {
        var local = new Lazy<(CloudProfileV1 Profile, byte[]? Photo, byte[]? Cover)>(createLocal);
        SemaphoreSlim gate = Gate(profileId);
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ProfileSyncLocalStore store = Store(profileId);
            ProfileSyncState state = await store.LoadStateAsync(cancellationToken).ConfigureAwait(false);
            if (!state.IsConnected) return DisconnectedResult();

            using GoogleOAuthSession? session = await RequireSessionAsync(profileId, cancellationToken)
                .ConfigureAwait(false);
            if (session == null) return DisconnectedResult();
            using var drive = new GoogleDriveAppDataClient(session, _applicationName);
            string[] names = [RemoteProfileFileName, RemoteProfilePhotoFileName, RemoteProfileCoverFileName];
            string? stamp = useStoredVerification ? store.SourceStamp() : null;
            var files = await drive.FindFilesAsync(names, cancellationToken).ConfigureAwait(false);
            if (!files.TryGetValue(RemoteProfileFileName, out var metadata)) return RemoteMissingResult();
            var versions = System.Text.Json.JsonSerializer.Serialize(names.Select(name => files.GetValueOrDefault(name))
                .Select(file => file == null ? null : new[] { file.Id, file.Revision, file.ContentHash }));
            bool cacheable = stamp != null && files.Values.All(file => file.Id.Length > 0 && file.Revision.Length > 0);
            var proof = cacheable ? store.ReadVerification() : null;
            if (proof != null && state.PendingAction == null && state.PendingConflict == null && state.LastSyncedAtUtc.HasValue &&
                state.VerifiedSnapshot.Length > 0 && state.RemoteProfileFileId == metadata.Id && state.RemoteProfileRevision == metadata.Revision &&
                proof.Stamp == stamp && proof.SnapshotKey == state.VerifiedSnapshot && proof.RemoteVersions == versions && store.SourceStamp() == stamp)
                return new ProfileSyncResult { Status = SyncStatus.Synced, Message = "Perfil sincronizado." };

            var (localProfile, localProfilePhoto, localProfileCover) = local.Value;
            if (state.MatchesVerifiedSnapshot(localProfile, metadata) &&
                MatchesAsset(files.GetValueOrDefault(RemoteProfilePhotoFileName), localProfile.ProfilePhoto.HasPhoto,
                    state.RemotePhotoFileId, state.RemotePhotoRevision, localProfilePhoto) &&
                MatchesAsset(files.GetValueOrDefault(RemoteProfileCoverFileName), localProfile.Cover.HasCover,
                    state.RemoteCoverFileId, state.RemoteCoverRevision, localProfileCover))
            {
                if (cacheable && store.SourceStamp() == stamp)
                    store.WriteVerification(new(stamp!, state.VerifiedSnapshot, versions));
                return new ProfileSyncResult { Status = SyncStatus.Synced, Message = "Perfil sincronizado." };
            }

            var remote = await DownloadRemoteAsync(drive, cancellationToken, metadata, files).ConfigureAwait(false);
            if (remote == null) return RemoteMissingResult();

            var result = await EvaluateRemoteAsync(
                profileId,
                localProfile,
                localProfilePhoto,
                localProfileCover,
                store,
                state,
                remote,
                drive,
                cancellationToken).ConfigureAwait(false);
            // Bind the acknowledgement only to the exact files observed before this merge.
            if (cacheable && result.Status == SyncStatus.Downloaded && result.RemoteRevision == metadata.Revision &&
                result.RemoteProfile is { } merged &&
                MatchesAsset(files.GetValueOrDefault(RemoteProfilePhotoFileName), merged.ProfilePhoto.HasPhoto,
                    remote.PhotoFile?.Id ?? "", remote.PhotoFile?.Revision ?? "", result.RemoteProfilePhoto) &&
                MatchesAsset(files.GetValueOrDefault(RemoteProfileCoverFileName), merged.Cover.HasCover,
                    "", "", result.RemoteProfileCover ?? localProfileCover))
                result.VerifiedRemoteVersions = versions;
            return result;
        }
        catch (RemoteFileChangedException)
        {
            // Outra gravação venceu a corrida. Releia uma vez e decida usando
            // os dados atuais; essa condição nunca deve virar conflito vazio.
            try
            {
                ProfileSyncLocalStore store = Store(profileId);
                ProfileSyncState state = await store.LoadStateAsync(cancellationToken).ConfigureAwait(false);
                using GoogleOAuthSession? session = await RequireSessionAsync(profileId, cancellationToken)
                    .ConfigureAwait(false);
                if (session == null) return DisconnectedResult();
                using var drive = new GoogleDriveAppDataClient(session, _applicationName);
                RemoteProfilePayload? remote = await DownloadRemoteAsync(drive, cancellationToken).ConfigureAwait(false);
                if (remote == null) return RemoteMissingResult();
                var (localProfile, localProfilePhoto, localProfileCover) = local.Value;
                return await EvaluateRemoteAsync(
                    profileId,
                    localProfile,
                    localProfilePhoto,
                    localProfileCover,
                    store,
                    state,
                    remote,
                    drive,
                    cancellationToken).ConfigureAwait(false);
            }
            catch (RemoteFileChangedException ex)
            {
                return Failure(ex);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                return Failure(ex);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return Failure(ex);
        }
        finally
        {
            gate.Release();
        }
    }

    // The credential vault is small and independent from the profile snapshot.
    // It is merged per entry so a machine that never saw an account cannot
    // overwrite it, and an explicit tombstone is the only way to remove one.
    public async Task<CredentialSyncResult> SyncCredentialsAsync(
        string profileId,
        CredentialVaultV1 local,
        CredentialVaultV1? baseline,
        CancellationToken cancellationToken = default,
        string? knownRemoteRevision = null)
    {
        ArgumentNullException.ThrowIfNull(local);
        string id = GoogleOAuthClient.SafeProfileId(profileId);
        SemaphoreSlim gate = _credentialGates.GetOrAdd(id, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            using GoogleOAuthSession? session = await RequireSessionAsync(id, cancellationToken).ConfigureAwait(false);
            if (session == null)
                return new CredentialSyncResult
                {
                    Status = SyncStatus.Disconnected,
                    Message = "Perfil não conectado ao Google Drive.",
                    Merged = local.Clone()
                };

            using var drive = new GoogleDriveAppDataClient(session, _applicationName);
            List<string> duplicateIdsToClean = new();
            CredentialVaultV1 duplicateLosers = CredentialVaultV1.Empty();
            var duplicateConflictKeys = new HashSet<string>(StringComparer.Ordinal);
            CredentialSyncLoopResult loop = await CredentialVaultSyncLoop.RunAsync(
                local,
                baseline,
                async token =>
                {
                    duplicateIdsToClean.Clear();
                    duplicateLosers = CredentialVaultV1.Empty();
                    duplicateConflictKeys.Clear();

                    IReadOnlyList<RemoteAppDataFile> files = await drive
                        .FindAllFilesAsync(RemoteCredentialFileName, token).ConfigureAwait(false);
                    if (files.Count == 0) return new CredentialRemoteSnapshot(CredentialVaultV1.Empty(), "");

                    RemoteAppDataFile primary = files[0];
                    if (files.Count == 1 && baseline != null &&
                        !string.IsNullOrWhiteSpace(knownRemoteRevision) &&
                        string.Equals(primary.Revision, knownRemoteRevision, StringComparison.Ordinal) &&
                        string.Equals(local.ContentHash(), baseline.ContentHash(), StringComparison.Ordinal))
                    {
                        return new CredentialRemoteSnapshot(baseline.Clone(), primary.Revision);
                    }

                    async Task<CredentialVaultV1> ReadVaultFileAsync(RemoteAppDataFile target)
                    {
                        RemoteFileContent content = await drive.DownloadFileAsync(target, token).ConfigureAwait(false);
                        if (content.Content.Length > MaxCredentialFileBytes)
                            throw new InvalidDataException("O cofre de credenciais do Drive excede o limite permitido.");
                        if (!string.Equals(content.File.Revision, target.Revision, StringComparison.Ordinal))
                            throw new CredentialRemoteChangedException("O cofre de credenciais mudou durante o download.");
                        return CredentialVaultV1.Deserialize(Encoding.UTF8.GetString(content.Content));
                    }

                    CredentialVaultV1 remoteVault = await ReadVaultFileAsync(primary).ConfigureAwait(false);
                    for (int i = 1; i < files.Count; i++)
                    {
                        CredentialVaultV1 siblingVault = await ReadVaultFileAsync(files[i]).ConfigureAwait(false);
                        CredentialMergeResult combined = CredentialVaultMerge.MergeLegacy(remoteVault, siblingVault);
                        remoteVault = combined.Merged;
                        foreach (string key in combined.ConflictKeys) duplicateConflictKeys.Add(key);
                        foreach (CredentialEntryV1 loser in combined.ConflictLosers.Entries)
                        {
                            duplicateLosers.Entries.RemoveAll(e => string.Equals(e.Key, loser.Key, StringComparison.Ordinal));
                            duplicateLosers.Entries.Add(loser);
                        }
                        if (!string.IsNullOrWhiteSpace(files[i].Id) &&
                            !string.Equals(files[i].Id, primary.Id, StringComparison.Ordinal))
                        {
                            duplicateIdsToClean.Add(files[i].Id);
                        }
                    }

                    return new CredentialRemoteSnapshot(
                        remoteVault,
                        primary.Revision,
                        ForceWrite: duplicateIdsToClean.Count > 0);
                },
                async (vault, revision, token) =>
                {
                    try
                    {
                        RemoteAppDataFile saved = await drive.UploadFileAsync(
                            RemoteCredentialFileName,
                            "application/json",
                            Encoding.UTF8.GetBytes(vault.Serialize()),
                            expectedRevision: revision.Length == 0 ? null : revision,
                            cancellationToken: token,
                            requireMissing: revision.Length == 0).ConfigureAwait(false);
                        foreach (string duplicateId in duplicateIdsToClean)
                        {
                            if (!string.Equals(duplicateId, saved.Id, StringComparison.Ordinal))
                                await drive.DeleteFileByIdAsync(duplicateId, token).ConfigureAwait(false);
                        }
                        return saved.Revision;
                    }
                    catch (RemoteFileChangedException ex)
                    {
                        // Another machine wrote first. Observe it again and merge
                        // on top instead of overwriting its credentials.
                        throw new CredentialRemoteChangedException(ex.Message);
                    }
                },
                cancellationToken: cancellationToken).ConfigureAwait(false);

            CredentialMergeResult merge = loop.Merge;
            CredentialVaultV1 allLosers = merge.ConflictLosers.Clone();
            foreach (CredentialEntryV1 loser in duplicateLosers.Entries)
            {
                if (allLosers.Entries.All(existing => !string.Equals(existing.Key, loser.Key, StringComparison.Ordinal)))
                    allLosers.Entries.Add(loser);
            }
            var allConflictKeys = merge.ConflictKeys.Union(duplicateConflictKeys, StringComparer.Ordinal).ToList();

            return new CredentialSyncResult
            {
                Status = loop.Uploaded ? SyncStatus.Uploaded
                    : merge.LocalNeedsUpdate ? SyncStatus.Downloaded
                    : SyncStatus.Synced,
                Message = loop.Uploaded ? "Credenciais enviadas ao Google Drive."
                    : merge.LocalNeedsUpdate ? "Credenciais recebidas do Google Drive."
                    : "Credenciais sincronizadas.",
                Merged = merge.Merged,
                ConflictLosers = allLosers,
                ConflictKeys = allConflictKeys,
                LocalNeedsUpdate = merge.LocalNeedsUpdate,
                RemoteNeedsUpdate = merge.RemoteNeedsUpdate,
                RemoteRevision = loop.Revision
            };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            SyncStatus status = Classify(ex);
            return new CredentialSyncResult
            {
                Status = status,
                Message = FailureMessage(ex, status),
                Merged = local.Clone()
            };
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<ProfileSyncResult> EvaluateRemoteAsync(
        string profileId,
        CloudProfileV1 localProfile,
        byte[]? localProfilePhoto,
        byte[]? localProfileCover,
        ProfileSyncLocalStore store,
        ProfileSyncState state,
        RemoteProfilePayload remote,
        GoogleDriveAppDataClient drive,
        CancellationToken cancellationToken)
    {
        string localContentHash = ProfileSyncSerializer.ComputeContentHash(localProfile);
        CloudProfileV1? pending = await store.LoadPendingRemoteAsync(cancellationToken).ConfigureAwait(false);
        PendingProfileRecovery recovery = ProfileSyncRecovery.Evaluate(state, pending, localProfile, remote.Profile);
        if (recovery == PendingProfileRecovery.ApplyRemote) return DownloadResult(remote);

        CloudProfileV1? baseline;
        ProfileThreeWayMergeResult merge;
        if (recovery == PendingProfileRecovery.Merge)
        {
            // Recover the interrupted apply with the local snapshot captured when the
            // merged payload was produced. It is the common ancestor of the current
            // device data and the cloud payload, so increments are counted once.
            CloudProfileV1? localAtMerge = await store.FindSnapshotByContentHashAsync(
                state.PendingLocalContentHash, cancellationToken).ConfigureAwait(false);
            baseline = localAtMerge;
            merge = localAtMerge != null
                ? ProfileSyncEngine.MergeThreeWay(localAtMerge, localProfile, remote.Profile)
                : ProfileSyncEngine.MergeLegacy(localProfile, remote.Profile);
        }
        else
        {
            baseline = await LoadOrMigrateBaseSnapshotAsync(
                store,
                state,
                localProfile,
                remote.Profile,
                cancellationToken).ConfigureAwait(false);
            merge = baseline != null
                ? ProfileSyncEngine.MergeThreeWay(baseline, localProfile, remote.Profile)
                : ProfileSyncEngine.MergeLegacy(localProfile, remote.Profile);
        }
        var artworkMerge = ProfileSyncEngine.MergeMissingArtwork(localProfile, remote.Profile);

        if (merge.HasConflicts)
        {
            ProfileSyncComparison comparison = ProfileSyncEngine.Compare(localProfile, remote.Profile);
            var decision = new ProfileSyncDecision
            {
                Action = ProfileSyncAction.Conflict,
                LocalContentHash = comparison.LocalContentHash,
                RemoteContentHash = comparison.RemoteContentHash,
                BaseContentHash = baseline == null
                    ? state.LastSyncedContentHash
                    : ProfileSyncSerializer.ComputeContentHash(baseline),
                Differences = merge.Conflicts
            };
            await SaveConflictAsync(store, state, decision, remote, cancellationToken).ConfigureAwait(false);
            return new ProfileSyncResult
            {
                Status = SyncStatus.Conflict,
                Action = ProfileSyncAction.Conflict,
                Message = "Os itens listados foram alterados de forma diferente neste dispositivo e na nuvem.",
                RemoteProfile = remote.Profile,
                LocalArtworkEnrichment = artworkMerge.LocalChanged ? localProfile : null,
                RemoteProfilePhoto = remote.Photo,
                RemoteProfileCover = remote.Cover,
                RemoteRevision = remote.ProfileFile.Revision,
                Differences = merge.Conflicts,
                ConflictPromptDeferred = state.ConflictPromptDeferred
            };
        }

        if (baseline == null)
        {
            await store.CreateBackupAsync(localProfile, "before-sync-migration-local", cancellationToken)
                .ConfigureAwait(false);
            await store.CreateBackupAsync(remote.Profile, "before-sync-migration-cloud", cancellationToken)
                .ConfigureAwait(false);
        }

        CloudProfileV1 merged = merge.MergedProfile;
        byte[]? mergedPhoto = SelectMergedProfilePhoto(
            merged,
            localProfile,
            localProfilePhoto,
            remote);
        byte[]? mergedCover = SelectMergedProfileCover(merged, localProfile, localProfileCover, remote);
        if (merge.RemoteNeedsUpdate && merged.Cover?.HasCover == true && mergedCover == null &&
            string.IsNullOrWhiteSpace(merged.Cover.SourceUrl))
        {
            RemoteFileContent? coverFile = await drive.DownloadFileAsync(RemoteProfileCoverFileName, cancellationToken)
                .ConfigureAwait(false);
            if (coverFile?.Content is { Length: > 0 } downloadedCover &&
                string.Equals(ProfileSyncSerializer.ComputeBinaryHash(downloadedCover), merged.Cover.ContentHash,
                    StringComparison.OrdinalIgnoreCase))
                mergedCover = downloadedCover;
            else
                throw new InvalidDataException("A capa personalizada não está disponível para combinar as alterações.");
        }

        if (merge.RemoteNeedsUpdate)
        {
            ProfileSyncResult upload = await UploadProfileCoreAsync(
                profileId,
                merged,
                mergedPhoto,
                remote.ProfileFile.Revision,
                drive,
                cancellationToken,
                deferLocalConfirmation: merge.LocalNeedsUpdate,
                pendingLocalContentHash: localContentHash,
                cover: mergedCover).ConfigureAwait(false);
            if (!merge.LocalNeedsUpdate)
                return WithLocalArtworkEnrichment(
                    upload,
                    artworkMerge.LocalChanged ? localProfile : null);

            return new ProfileSyncResult
            {
                Status = SyncStatus.Downloaded,
                Action = ProfileSyncAction.DownloadRemote,
                Message = "Alterações locais e da nuvem foram combinadas.",
                RemoteProfile = merged,
                LocalArtworkEnrichment = artworkMerge.LocalChanged ? localProfile : null,
                RemoteProfilePhoto = mergedPhoto,
                RemoteProfileCover = mergedCover,
                RemoteRevision = upload.RemoteRevision
            };
        }

        if (merge.LocalNeedsUpdate)
        {
            state.PendingAction = ProfileSyncAction.DownloadRemote;
            state.PendingLocalContentHash = localContentHash;
            state.RemoteProfileFileId = remote.ProfileFile.Id;
            state.RemoteProfileRevision = remote.ProfileFile.Revision;
            state.RemotePhotoFileId = remote.PhotoFile?.Id ?? "";
            state.RemotePhotoRevision = remote.PhotoFile?.Revision ?? "";
            state.RemoteCoverFileId = remote.CoverFile?.Id ?? "";
            state.RemoteCoverRevision = remote.CoverFile?.Revision ?? "";
            await store.SavePendingAsync(state, merged, cancellationToken).ConfigureAwait(false);
            return new ProfileSyncResult
            {
                Status = SyncStatus.Downloaded,
                Action = ProfileSyncAction.DownloadRemote,
                Message = "Alterações da nuvem foram aplicadas.",
                RemoteProfile = merged,
                LocalArtworkEnrichment = artworkMerge.LocalChanged ? localProfile : null,
                RemoteProfilePhoto = mergedPhoto,
                RemoteProfileCover = mergedCover,
                RemoteRevision = remote.ProfileFile.Revision
            };
        }

        await MarkSynchronizedAsync(
            store,
            state,
            remote,
            merged,
            cancellationToken).ConfigureAwait(false);
        return new ProfileSyncResult
        {
            Status = SyncStatus.Synced,
            Action = ProfileSyncAction.None,
            Message = "Perfil sincronizado.",
            LocalArtworkEnrichment = artworkMerge.LocalChanged ? localProfile : null
        };
    }

    private static async Task<CloudProfileV1?> LoadOrMigrateBaseSnapshotAsync(
        ProfileSyncLocalStore store,
        ProfileSyncState state,
        CloudProfileV1 local,
        CloudProfileV1 remote,
        CancellationToken cancellationToken)
    {
        CloudProfileV1? baseline = await store.LoadBaseSnapshotAsync(cancellationToken).ConfigureAwait(false);
        if (baseline != null) return baseline;

        string hash = state.LastSyncedContentHash ?? "";
        if (string.IsNullOrWhiteSpace(hash)) return null;

        if (string.Equals(ProfileSyncSerializer.ComputeContentHash(local), hash, StringComparison.Ordinal))
            baseline = CloneProfile(local);
        else if (string.Equals(ProfileSyncSerializer.ComputeContentHash(remote), hash, StringComparison.Ordinal))
            baseline = CloneProfile(remote);
        else
            baseline = await store.FindSnapshotByContentHashAsync(hash, cancellationToken).ConfigureAwait(false);

        if (baseline != null)
            await store.SaveBaseSnapshotAsync(baseline, cancellationToken).ConfigureAwait(false);
        return baseline;
    }

    private static byte[]? SelectMergedProfilePhoto(
        CloudProfileV1 merged,
        CloudProfileV1 local,
        byte[]? localPhoto,
        RemoteProfilePayload remote)
    {
        if (!merged.ProfilePhoto.HasPhoto) return null;
        string hash = merged.ProfilePhoto.ContentHash ?? "";
        if (localPhoto is { Length: > 0 } && string.Equals(
                hash,
                local.ProfilePhoto.ContentHash ?? "",
                StringComparison.Ordinal))
            return localPhoto;
        if (remote.Photo is { Length: > 0 } && string.Equals(
                hash,
                remote.Profile.ProfilePhoto.ContentHash ?? "",
                StringComparison.Ordinal))
            return remote.Photo;
        return localPhoto is { Length: > 0 } ? localPhoto : remote.Photo;
    }

    private static byte[]? SelectMergedProfileCover(CloudProfileV1 merged, CloudProfileV1 local,
        byte[]? localCover, RemoteProfilePayload remote)
    {
        if (merged.Cover?.HasCover != true) return null;
        string hash = merged.Cover.ContentHash ?? "";
        if (localCover is { Length: > 0 } && string.Equals(hash, local.Cover?.ContentHash ?? "", StringComparison.Ordinal))
            return localCover;
        if (remote.Cover is { Length: > 0 } && string.Equals(hash, remote.Profile.Cover?.ContentHash ?? "", StringComparison.Ordinal))
            return remote.Cover;
        return localCover is { Length: > 0 } ? localCover : remote.Cover;
    }

    private static CloudProfileV1 CloneProfile(CloudProfileV1 profile)
        => ProfileSyncSerializer.DeserializeProfile(ProfileSyncSerializer.SerializeProfile(profile))
           ?? throw new InvalidOperationException("Não foi possível clonar o perfil sincronizado.");

    private static ProfileSyncResult WithLocalArtworkEnrichment(
        ProfileSyncResult result,
        CloudProfileV1? localArtworkEnrichment)
        => new()
        {
            Status = result.Status,
            Action = result.Action,
            Message = result.Message,
            RemoteProfile = result.RemoteProfile,
            LocalArtworkEnrichment = localArtworkEnrichment,
            RemoteProfilePhoto = result.RemoteProfilePhoto,
            RemoteProfileCover = result.RemoteProfileCover,
            RemoteRevision = result.RemoteRevision,
            Differences = result.Differences,
            ConflictPromptDeferred = result.ConflictPromptDeferred
        };

    public async Task SetConflictPromptDeferredAsync(
        string profileId,
        bool deferred,
        CancellationToken cancellationToken = default)
    {
        SemaphoreSlim gate = Gate(profileId);
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ProfileSyncLocalStore store = Store(profileId);
            ProfileSyncState state = await store.LoadStateAsync(cancellationToken).ConfigureAwait(false);
            state.ConflictPromptDeferred = deferred;
            await store.SaveStateAsync(state, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            gate.Release();
        }
    }

    public async Task ConfirmRemoteAppliedAsync(
        string profileId,
        CloudProfileV1 appliedProfile,
        string remoteRevision,
        CancellationToken cancellationToken = default,
        IReadOnlyDictionary<string, string?>? localWrites = null,
        IReadOnlyDictionary<string, long>? expectedRevisions = null,
        CloudProfileV1? remoteBaseline = null,
        bool verifiedLocalProjection = false, string? verifiedRemoteVersions = null)
    {
        ArgumentNullException.ThrowIfNull(appliedProfile);
        SemaphoreSlim gate = Gate(profileId);
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ProfileSyncLocalStore store = Store(profileId);
            ProfileSyncState state = await store.LoadStateAsync(cancellationToken).ConfigureAwait(false);
            state.IsConnected = true;
            var baseline = remoteBaseline ?? appliedProfile;
            state.LastSyncedContentHash = ProfileSyncSerializer.ComputeContentHash(baseline);
            state.LastSyncedAtUtc = DateTimeOffset.UtcNow;
            // Only the caller that compared and atomically writes the local projection can attest it.
            state.VerifiedSnapshot = verifiedLocalProjection && localWrites != null && expectedRevisions != null &&
                state.RemoteProfileFileId.Length > 0 && remoteRevision.Length > 0 && state.RemoteProfileRevision == remoteRevision
                ? appliedProfile.VerificationKey(new RemoteAppDataFile { Id = state.RemoteProfileFileId, Revision = remoteRevision })
                : "";
            state.RemoteProfileRevision = remoteRevision;
            state.PendingAction = null;
            state.PendingLocalContentHash = "";
            state.PendingConflict = null;
            state.ConflictPromptDeferred = false;
            await store.SaveSynchronizedAsync(state, baseline, cancellationToken, localWrites, expectedRevisions,
                state.VerifiedSnapshot.Length > 0 ? verifiedRemoteVersions : null).ConfigureAwait(false);
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<ProfileSyncResult> UploadProfileCoreAsync(
        string profileId,
        CloudProfileV1 profile,
        byte[]? photo,
        string? expectedRemoteRevision,
        GoogleDriveAppDataClient drive,
        CancellationToken cancellationToken,
        bool deferLocalConfirmation = false,
        string? pendingLocalContentHash = null,
        byte[]? cover = null)
    {
        ProfileSyncLocalStore store = Store(profileId);
        ProfileSyncState state = await store.LoadStateAsync(cancellationToken).ConfigureAwait(false);
        if (deferLocalConfirmation)
        {
            // Journal before the remote write. If the process dies after Google
            // accepts it, the next sync can recognize the exact merged payload
            // instead of counting the same local increment twice.
            state.PendingAction = ProfileSyncAction.DownloadRemote;
            state.PendingLocalContentHash = pendingLocalContentHash ?? "";
            await store.SavePendingAsync(state, profile, cancellationToken).ConfigureAwait(false);
        }

        RemoteAppDataFile? photoFile = await drive.FindFileAsync(RemoteProfilePhotoFileName, cancellationToken)
            .ConfigureAwait(false);
        if (profile.ProfilePhoto.HasPhoto)
        {
            if (photo is { Length: > 0 })
            {
                string actualHash = ProfileSyncSerializer.ComputeBinaryHash(photo);
                if (!string.IsNullOrWhiteSpace(profile.ProfilePhoto.ContentHash) &&
                    !string.Equals(actualHash, profile.ProfilePhoto.ContentHash, StringComparison.Ordinal))
                {
                    throw new InvalidDataException("A foto local não corresponde ao hash do perfil.");
                }

                string driveHash = Convert.ToHexString(System.Security.Cryptography.MD5.HashData(photo))
                    .ToLowerInvariant();
                bool photoAlreadyCurrent = photoFile != null &&
                    string.Equals(photoFile.ContentHash, driveHash, StringComparison.OrdinalIgnoreCase);
                if (!photoAlreadyCurrent)
                {
                    // Use a revisão recém-lida. O estado pode estar defasado se a foto
                    // foi enviada, mas o JSON perdeu uma corrida logo em seguida.
                    photoFile = await drive.UploadFileAsync(
                        RemoteProfilePhotoFileName,
                        "image/jpeg",
                        photo,
                        photoFile?.Revision,
                        cancellationToken).ConfigureAwait(false);
                }
            }
            else if (photoFile == null)
            {
                throw new InvalidDataException("A foto do perfil ainda não está disponível para envio.");
            }
        }
        else if (photoFile != null)
        {
            await drive.DeleteFileAsync(RemoteProfilePhotoFileName, cancellationToken).ConfigureAwait(false);
            photoFile = null;
        }

        RemoteAppDataFile? coverFile = await drive.FindFileAsync(RemoteProfileCoverFileName, cancellationToken)
            .ConfigureAwait(false);
        if (profile.Cover?.HasCover == true)
        {
            if (cover is { Length: > 0 })
            {
                string actualHash = ProfileSyncSerializer.ComputeBinaryHash(cover);
                if (!string.IsNullOrWhiteSpace(profile.Cover.ContentHash) &&
                    !string.Equals(actualHash, profile.Cover.ContentHash, StringComparison.Ordinal))
                    throw new InvalidDataException("A capa local não corresponde ao hash do perfil.");
                string driveHash = Convert.ToHexString(System.Security.Cryptography.MD5.HashData(cover)).ToLowerInvariant();
                bool coverAlreadyCurrent = coverFile != null &&
                    string.Equals(coverFile.ContentHash, driveHash, StringComparison.OrdinalIgnoreCase);
                if (!coverAlreadyCurrent)
                    coverFile = await drive.UploadFileAsync(RemoteProfileCoverFileName, "image/jpeg", cover,
                        coverFile?.Revision, cancellationToken).ConfigureAwait(false);
            }
            else if (coverFile == null && string.IsNullOrWhiteSpace(profile.Cover.SourceUrl))
                throw new InvalidDataException("A capa do perfil ainda não está disponível para envio.");
        }
        else if (coverFile != null)
        {
            await drive.DeleteFileAsync(RemoteProfileCoverFileName, cancellationToken).ConfigureAwait(false);
            coverFile = null;
        }

        profile.UpdatedAtUtc = DateTimeOffset.UtcNow;
        byte[] json = Encoding.UTF8.GetBytes(ProfileSyncSerializer.SerializeProfile(profile));
        RemoteAppDataFile profileFile = await drive.UploadFileAsync(
            RemoteProfileFileName,
            "application/json",
            json,
            expectedRemoteRevision,
            cancellationToken).ConfigureAwait(false);

        state.ProfileId = profileId;
        state.IsConnected = true;
        state.RemoteProfileFileId = profileFile.Id;
        state.RemoteProfileRevision = profileFile.Revision;
        state.RemotePhotoFileId = photoFile?.Id ?? "";
        state.RemotePhotoRevision = photoFile?.Revision ?? "";
        state.RemoteCoverFileId = coverFile?.Id ?? "";
        state.RemoteCoverRevision = coverFile?.Revision ?? "";
        if (deferLocalConfirmation)
        {
            state.PendingAction = ProfileSyncAction.DownloadRemote;
            await store.SavePendingAsync(state, profile, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            state.LastSyncedContentHash = ProfileSyncSerializer.ComputeContentHash(profile);
            state.LastSyncedAtUtc = DateTimeOffset.UtcNow;
            state.PendingAction = null;
            state.PendingLocalContentHash = "";
            state.PendingConflict = null;
            state.ConflictPromptDeferred = false;
            await store.SaveSynchronizedAsync(state, profile, cancellationToken).ConfigureAwait(false);
        }

        return new ProfileSyncResult
        {
            Status = SyncStatus.Uploaded,
            Action = ProfileSyncAction.UploadLocal,
            Message = "Perfil enviado ao Google Drive.",
            RemoteProfileCover = cover,
            RemoteRevision = profileFile.Revision
        };
    }

    private static bool MatchesAsset(RemoteAppDataFile? metadata,
        bool required, string id, string revision, byte[]? localBytes)
    {
        if (!required) return true;
        if (metadata == null) return false;
        if (id.Length > 0 && revision.Length > 0 && metadata.Id == id && metadata.Revision == revision) return true;
        // Covers may have been fetched lazily after the merge base was recorded.
        return localBytes is { Length: > 0 } && string.Equals(metadata.ContentHash,
            Convert.ToHexString(System.Security.Cryptography.MD5.HashData(localBytes)), StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<RemoteProfilePayload?> DownloadRemoteAsync(
        GoogleDriveAppDataClient drive,
        CancellationToken cancellationToken,
        RemoteAppDataFile? metadata = null,
        IReadOnlyDictionary<string, RemoteAppDataFile>? files = null)
    {
        async Task<RemoteFileContent?> ReadAsset(string name)
        {
            if (files == null) return await drive.DownloadFileAsync(name, cancellationToken).ConfigureAwait(false);
            return files.TryGetValue(name, out var file)
                ? await drive.DownloadFileAsync(file, cancellationToken).ConfigureAwait(false) : null;
        }
        RemoteFileContent? profileFile = metadata == null
            ? await drive.DownloadFileAsync(RemoteProfileFileName, cancellationToken).ConfigureAwait(false)
            : await drive.DownloadFileAsync(metadata, cancellationToken).ConfigureAwait(false);
        if (profileFile == null) return null;

        CloudProfileV1? profile = ProfileSyncSerializer.DeserializeProfile(Encoding.UTF8.GetString(profileFile.Content));
        if (profile == null ||
            profile.SchemaVersion < 1 ||
            profile.SchemaVersion > ProfileSyncSnapshotFactory.CurrentSchemaVersion)
            throw new InvalidDataException("O perfil remoto usa um formato inválido ou incompatível.");
        if (profile.SchemaVersion is >= 7 and < 8 && (profile.CoverBase64 == null || profile.CoverBase64.Length > 32_000_000 ||
            (profile.CoverBase64.Length != 0 && (!profile.CoverBase64.StartsWith("/9j/", StringComparison.Ordinal) ||
            !Convert.TryFromBase64String(profile.CoverBase64, new byte[profile.CoverBase64.Length], out _)))))
            throw new InvalidDataException("A capa do perfil remoto é inválida.");
        if (profile.Steam != null) Doorpi.Steam.SteamProfileStore.Validate(profile.Steam);

        // Version 1 snapshots have no controller configuration. Explicit nulls
        // written by intermediate builds are optional empty sections as well.
        profile.ProfilePhoto ??= new CloudProfilePhotoV1();
        profile.Cover ??= new CloudProfileCoverV1();
        byte[]? legacyCoverBytes = null;
        if (profile.SchemaVersion < 8 && !string.IsNullOrEmpty(profile.CoverBase64))
        {
            byte[] legacyCover = Convert.FromBase64String(profile.CoverBase64);
            legacyCoverBytes = legacyCover;
            profile.Cover = new CloudProfileCoverV1
            {
                UseMostPlayedGame = false,
                HasCover = legacyCover.Length > 0,
                Source = "legacy",
                ContentHash = ProfileSyncSerializer.ComputeBinaryHash(legacyCover),
                CloudFileName = RemoteProfileCoverFileName
            };
            profile.SchemaVersion = 8;
            profile.CoverBase64 = "";
        }
        profile.Games ??= new List<CloudGameHistoryEntryV1>();
        profile.ControlProfiles ??= new List<CloudControlProfileV1>();
        profile.ControlAssignments ??= new List<CloudControlAssignmentV1>();
        var generatedShellIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (CloudControlProfileV1 controlProfile in profile.ControlProfiles)
        {
            controlProfile.TargetKind =
                string.Equals(controlProfile.Id, "global-default", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(controlProfile.Category, "global", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(controlProfile.TargetKind, "global", StringComparison.OrdinalIgnoreCase)
                    ? "global"
                    : string.Equals(controlProfile.Category, "store", StringComparison.OrdinalIgnoreCase) ||
                      string.Equals(controlProfile.TargetKind, "store", StringComparison.OrdinalIgnoreCase)
                        ? "store"
                        : "media";
            controlProfile.Bindings ??= new List<CloudControlBindingV1>();
            foreach (CloudControlBindingV1 binding in controlProfile.Bindings)
            {
                binding.ControllerButtons ??= new List<string>();
                binding.SecondaryControllerButtons ??= new List<string>();
                binding.Action ??= new CloudControlActionV1();
                binding.Action.VirtualKeys ??= new List<ushort>();
            }
            int removedBindings = controlProfile.Bindings.RemoveAll(binding =>
                IsLegacyGeneratedPointerBinding(controlProfile.Id, binding));
            if (removedBindings > 0 &&
                controlProfile.Bindings.Count == 0 &&
                controlProfile.BaseProfileId?.StartsWith("builtin-", StringComparison.OrdinalIgnoreCase) == true &&
                Math.Abs(controlProfile.MouseSensitivity - 1) < 0.001 &&
                Math.Abs(controlProfile.ScrollSensitivity - 1) < 0.001 &&
                Math.Abs(controlProfile.MouseDeadZone - 0.14) < 0.001)
            {
                generatedShellIds.Add(controlProfile.Id);
            }
        }
        if (generatedShellIds.Count > 0)
        {
            profile.ControlProfiles.RemoveAll(item => generatedShellIds.Contains(item.Id));
            profile.ControlAssignments.RemoveAll(item => generatedShellIds.Contains(item.ProfileId));
        }

        RemoteFileContent? photo = profile.ProfilePhoto.HasPhoto
            ? await ReadAsset(RemoteProfilePhotoFileName).ConfigureAwait(false)
            : null;
        if (profile.ProfilePhoto.HasPhoto && (photo == null || photo.Content.Length is 0 or > 8_000_000 ||
            (!string.IsNullOrEmpty(profile.ProfilePhoto.ContentHash) && !string.Equals(profile.ProfilePhoto.ContentHash,
                ProfileSyncSerializer.ComputeBinaryHash(photo.Content), StringComparison.OrdinalIgnoreCase))))
            throw new InvalidDataException("A foto do perfil remoto está ausente ou inválida.");
        RemoteFileContent? cover = profile.SchemaVersion < 8 && profile.Cover.HasCover
            ? await ReadAsset(RemoteProfileCoverFileName).ConfigureAwait(false)
            : null;
        byte[]? coverBytes = cover?.Content ?? legacyCoverBytes;
        if (coverBytes is { Length: > 0 } &&
            !string.Equals(ProfileSyncSerializer.ComputeBinaryHash(coverBytes), profile.Cover.ContentHash, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("A capa do perfil remoto não corresponde ao hash informado.");
        return new RemoteProfilePayload(
            profile,
            profileFile.File,
            photo?.Content,
            photo?.File,
            coverBytes,
            cover?.File);
    }

    private static bool IsLegacyGeneratedPointerBinding(
        string profileId,
        CloudControlBindingV1 binding)
    {
        if (!binding.Enabled ||
            binding.SecondaryControllerButtons.Count != 0 ||
            !string.Equals(binding.Trigger, "hold", StringComparison.OrdinalIgnoreCase) ||
            binding.ControllerButtons.Count != 1)
        {
            return false;
        }

        if (string.Equals(binding.Id, profileId + "-pointer", StringComparison.OrdinalIgnoreCase))
        {
            return string.Equals(binding.ControllerButtons[0], "left-stick", StringComparison.OrdinalIgnoreCase) &&
                   string.Equals(binding.Action.Type, "pointer", StringComparison.OrdinalIgnoreCase) &&
                   string.Equals(binding.Action.PointerDirection, "free", StringComparison.OrdinalIgnoreCase) &&
                   binding.Action.PointerDistance == 24;
        }

        return string.Equals(binding.Id, profileId + "-scroll", StringComparison.OrdinalIgnoreCase) &&
               string.Equals(binding.ControllerButtons[0], "right-stick", StringComparison.OrdinalIgnoreCase) &&
               string.Equals(binding.Action.Type, "wheel", StringComparison.OrdinalIgnoreCase) &&
               binding.Action.WheelDelta == 120;
    }

    private static async Task MarkSynchronizedAsync(
        ProfileSyncLocalStore store,
        ProfileSyncState state,
        RemoteProfilePayload remote,
        CloudProfileV1 synchronizedProfile,
        CancellationToken cancellationToken)
    {
        state.IsConnected = true;
        state.RemoteProfileFileId = remote.ProfileFile.Id;
        state.RemoteProfileRevision = remote.ProfileFile.Revision;
        state.RemotePhotoFileId = remote.PhotoFile?.Id ?? "";
        state.RemotePhotoRevision = remote.PhotoFile?.Revision ?? "";
        state.RemoteCoverFileId = remote.CoverFile?.Id ?? "";
        state.RemoteCoverRevision = remote.CoverFile?.Revision ?? "";
        state.VerifiedSnapshot = synchronizedProfile.VerificationKey(remote.ProfileFile);
        state.LastSyncedContentHash = ProfileSyncSerializer.ComputeContentHash(synchronizedProfile);
        state.LastSyncedAtUtc = DateTimeOffset.UtcNow;
        state.PendingAction = null;
        state.PendingLocalContentHash = "";
        state.PendingConflict = null;
        state.ConflictPromptDeferred = false;
        await store.SaveSynchronizedAsync(state, synchronizedProfile, cancellationToken).ConfigureAwait(false);
    }

    private static async Task SaveConflictAsync(
        ProfileSyncLocalStore store,
        ProfileSyncState state,
        ProfileSyncDecision decision,
        RemoteProfilePayload remote,
        CancellationToken cancellationToken)
    {
        bool sameConflict = state.PendingConflict != null &&
            string.Equals(state.PendingConflict.LocalContentHash, decision.LocalContentHash, StringComparison.Ordinal) &&
            string.Equals(state.PendingConflict.RemoteContentHash, decision.RemoteContentHash, StringComparison.Ordinal) &&
            string.Equals(state.PendingConflict.RemoteRevision, remote.ProfileFile.Revision, StringComparison.Ordinal);
        // Once the user defers the same set of conflicting fields, keep the prompt
        // deferred even if unrelated data (artwork, playtime) changed in between.
        bool sameConflictFields = state.PendingConflict?.Paths is { Count: > 0 } previousPaths &&
            previousPaths.SequenceEqual(
                decision.Differences.Select(difference => difference.Path).OrderBy(path => path, StringComparer.Ordinal),
                StringComparer.Ordinal);
        state.PendingAction = decision.Action;
        if (!sameConflict && !sameConflictFields) state.ConflictPromptDeferred = false;
        state.PendingConflict = new PendingProfileConflict
        {
            LocalContentHash = decision.LocalContentHash,
            RemoteContentHash = decision.RemoteContentHash,
            RemoteRevision = remote.ProfileFile.Revision,
            DetectedAtUtc = DateTimeOffset.UtcNow,
            Paths = decision.Differences
                .Select(difference => difference.Path)
                .OrderBy(path => path, StringComparer.Ordinal)
                .ToList()
        };
        state.RemoteProfileFileId = remote.ProfileFile.Id;
        state.RemoteProfileRevision = remote.ProfileFile.Revision;
        state.RemotePhotoFileId = remote.PhotoFile?.Id ?? "";
        state.RemotePhotoRevision = remote.PhotoFile?.Revision ?? "";
        state.RemoteCoverFileId = remote.CoverFile?.Id ?? "";
        state.RemoteCoverRevision = remote.CoverFile?.Revision ?? "";
        await store.SavePendingAsync(state, remote.Profile, cancellationToken).ConfigureAwait(false);
    }

    private async Task<GoogleOAuthSession?> RequireSessionAsync(
        string profileId,
        CancellationToken cancellationToken)
        => await _oauth.LoadExistingAsync(profileId, refreshIfExpired: true, cancellationToken)
            .ConfigureAwait(false);

    private ProfileSyncLocalStore Store(string profileId)
        => new(Path.Combine(_dataFolder, "users", GoogleOAuthClient.SafeProfileId(profileId)));

    private SemaphoreSlim Gate(string profileId)
        => _profileGates.GetOrAdd(GoogleOAuthClient.SafeProfileId(profileId), _ => new SemaphoreSlim(1, 1));

    private async Task<bool> SafeHasTokenAsync(string profileId)
    {
        try { return await _oauth.HasStoredAuthorizationAsync(profileId).ConfigureAwait(false); }
        catch { return false; }
    }

    private static ProfileSyncResult DownloadResult(RemoteProfilePayload remote)
        => new()
        {
            Status = SyncStatus.Downloaded,
            Action = ProfileSyncAction.DownloadRemote,
            Message = remote.Profile.ProfilePhoto.HasPhoto && remote.Photo == null
                ? "Perfil baixado, mas a foto remota não foi encontrada."
                : "Perfil baixado do Google Drive.",
            RemoteProfile = remote.Profile,
            RemoteProfilePhoto = remote.Photo,
            RemoteProfileCover = remote.Cover,
            RemoteRevision = remote.ProfileFile.Revision
        };

    private static ProfileSyncResult RemoteMissingResult()
        => new()
        {
            Status = SyncStatus.Failed,
            Action = ProfileSyncAction.RemoteMissing,
            Message = "Nenhum perfil Doorpi foi encontrado nesta conta Google."
        };

    private static ProfileSyncResult DisconnectedResult()
        => new()
        {
            Status = SyncStatus.Disconnected,
            Action = ProfileSyncAction.None,
            Message = "Perfil não conectado ao Google Drive."
        };

    private static ProfileSyncResult Failure(Exception exception)
    {
        System.Diagnostics.Debug.WriteLine("[ProfileSync] Full failure: " + exception);
        SyncStatus status = Classify(exception);
        return new ProfileSyncResult
        {
            Status = status,
            Action = ProfileSyncAction.None,
            Message = FailureMessage(exception, status)
        };
    }

    private static SyncStatus Classify(Exception exception)
    {
        if (FindException<GoogleOAuthConfigurationException>(exception) != null) return SyncStatus.Failed;
        if (FindException<GoogleOAuthCanceledException>(exception) != null) return SyncStatus.Failed;
        if (FindException<TokenResponseException>(exception) is { } tokenException &&
            string.Equals(tokenException.Error?.Error, "invalid_grant", StringComparison.OrdinalIgnoreCase))
            return SyncStatus.AuthenticationRequired;
        if (FindException<GoogleApiException>(exception) is { } apiException)
        {
            if (apiException.HttpStatusCode == HttpStatusCode.Unauthorized)
                return SyncStatus.AuthenticationRequired;
            int statusCode = (int)apiException.HttpStatusCode;
            if (apiException.HttpStatusCode == HttpStatusCode.RequestTimeout ||
                statusCode == 429 ||
                statusCode >= 500)
                return SyncStatus.Offline;
        }
        if (FindException<HttpRequestException>(exception) != null ||
            FindException<TimeoutException>(exception) != null ||
            FindException<TaskCanceledException>(exception) != null)
            return SyncStatus.Offline;
        return SyncStatus.Failed;
    }

    private static string FailureMessage(Exception exception, SyncStatus status)
    {
        if (FindException<InvalidDataException>(exception) is { } invalidData)
            return Localized(
                "Os dados de sincroniza\u00e7\u00e3o s\u00e3o incompat\u00edveis: " + invalidData.Message,
                "The synchronization data is incompatible: " + invalidData.Message);

        if (FindException<System.Text.Json.JsonException>(exception) != null)
            return Localized(
                "O perfil salvo no Google Drive cont\u00e9m dados inv\u00e1lidos. Os dados locais foram mantidos.",
                "The profile stored in Google Drive contains invalid data. Local data was preserved.");

        if (FindException<GoogleOAuthCanceledException>(exception) is { } canceled)
            return Localized(canceled.Message, canceled.TimedOut
                ? "The sign-in session expired. Try again."
                : "Sign-in was canceled before authorization was completed.");

        if (FindException<TokenResponseException>(exception) is { } tokenException &&
            string.Equals(tokenException.Error?.Error, "access_denied", StringComparison.OrdinalIgnoreCase))
            return Localized(
                "O acesso à conta Google não foi autorizado.",
                "Access to the Google account was not authorized.");

        if (IsDriveStorageFull(exception))
            return Localized(
                "O armazenamento do Google Drive está cheio. Libere espaço e tente sincronizar novamente.",
                "Google Drive storage is full. Free up space and try syncing again.");

        if (IsLocalStorageFull(exception))
            return Localized(
                "O armazenamento deste dispositivo está cheio. Libere espaço para concluir a sincronização.",
                "This device is out of storage. Free up space to finish syncing.");

        if (FindException<GoogleApiException>(exception) is { } apiException)
        {
            string reason = GoogleApiReason(apiException);
            if (reason is "rateLimitExceeded" or "userRateLimitExceeded" or "dailyLimitExceeded")
                return Localized(
                    "O Google Drive atingiu um limite temporário. A sincronização será tentada novamente depois.",
                    "Google Drive reached a temporary limit. Sync will be retried later.");
            if (reason is "domainPolicy" or "appNotAuthorizedToFile")
                return Localized(
                    "Esta conta Google não permite que o Doorpi acesse os dados de sincronização.",
                    "This Google account does not allow Doorpi to access sync data.");
            if (apiException.HttpStatusCode == HttpStatusCode.Forbidden)
                return Localized(
                    "O Google Drive recusou o acesso aos dados de sincronização.",
                    "Google Drive denied access to the sync data.");
        }

        return status switch
        {
            SyncStatus.Offline => Localized(
                "Não foi possível acessar o Google Drive. Verifique a conexão; os dados locais foram mantidos.",
                "Google Drive could not be reached. Check your connection; local data was preserved."),
            SyncStatus.AuthenticationRequired => Localized(
                "A conexão com o Google expirou ou foi revogada. Entre novamente para sincronizar.",
                "Your Google authorization expired or was revoked. Sign in again to sync."),
            SyncStatus.Disconnected => Localized(
                "Perfil não conectado ao Google Drive.",
                "Profile is not connected to Google Drive."),
            _ => Localized(
                "Não foi possível sincronizar o perfil. Os dados locais foram mantidos.",
                "The profile could not be synchronized. Local data was preserved.")
        };
    }

    private static bool IsDriveStorageFull(Exception exception)
    {
        GoogleApiException? apiException = FindException<GoogleApiException>(exception);
        if (apiException == null) return false;
        string reason = GoogleApiReason(apiException);
        return reason == "storageQuotaExceeded" ||
               (apiException.Message?.Contains("storage quota", StringComparison.OrdinalIgnoreCase) ?? false);
    }

    private static bool IsLocalStorageFull(Exception exception)
    {
        IOException? ioException = FindException<IOException>(exception);
        if (ioException == null) return false;
        int errorCode = ioException.HResult & 0xFFFF;
        return errorCode is 0x27 or 0x70;
    }

    private static string GoogleApiReason(GoogleApiException exception)
        => exception.Error?.Errors?
            .Select(error => error.Reason ?? "")
            .FirstOrDefault(reason => !string.IsNullOrWhiteSpace(reason)) ?? "";

    private static T? FindException<T>(Exception? exception) where T : Exception
    {
        while (exception != null)
        {
            if (exception is T match) return match;
            if (exception is AggregateException aggregate)
            {
                foreach (Exception inner in aggregate.Flatten().InnerExceptions)
                {
                    T? nested = FindException<T>(inner);
                    if (nested != null) return nested;
                }
            }
            exception = exception.InnerException;
        }
        return null;
    }

    private static string Localized(string portuguese, string english)
        => CultureInfo.CurrentUICulture.Name.StartsWith("pt", StringComparison.OrdinalIgnoreCase)
            ? portuguese
            : english;

    private sealed record RemoteProfilePayload(
        CloudProfileV1 Profile,
        RemoteAppDataFile ProfileFile,
        byte[]? Photo,
        RemoteAppDataFile? PhotoFile,
        byte[]? Cover,
        RemoteAppDataFile? CoverFile);
}
