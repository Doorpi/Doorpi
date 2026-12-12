namespace Doorpi.ProfileSync;

internal enum PendingProfileRecovery { None, ApplyRemote, Merge }

internal static class ProfileSyncRecovery
{
    internal static PendingProfileRecovery Evaluate(ProfileSyncState state, CloudProfileV1? pending,
        CloudProfileV1 local, CloudProfileV1 remote)
    {
        if (state.PendingAction != ProfileSyncAction.DownloadRemote || pending == null ||
            string.IsNullOrWhiteSpace(state.PendingLocalContentHash) ||
            ProfileSyncSerializer.ComputeContentHash(pending) != ProfileSyncSerializer.ComputeContentHash(remote))
            return PendingProfileRecovery.None;
        if (ProfileSyncSerializer.ComputeContentHash(local) == state.PendingLocalContentHash)
            return PendingProfileRecovery.ApplyRemote;
        // The cloud still holds the exact payload produced by the interrupted merge,
        // but the device changed after it. Merge again instead of asking the user:
        // an interrupted commit is an operation failure, not conflicting data.
        return PendingProfileRecovery.Merge;
    }
}
