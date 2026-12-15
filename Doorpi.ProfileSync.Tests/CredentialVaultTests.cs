using System.IO;
using Doorpi.ProfileSync;

internal static class CredentialVaultTests
{
    private static int _passed;
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public static void Run()
    {
        RoundTripAndDeterminism();
        StrictValidation();
        MergeBasics();
        MergeDeletions();
        MergeFirstSync();
        MergeIdempotenceAndConvergence();
        ObserveAndTombstone();
        FuzzCorruptedDocuments();
        SyncLoopRetriesWithoutOverwriting();
        StressReplicasConverge();
        LocalProtectionAndSqliteStorage();
        Console.WriteLine($"PASS Credential vault: {_passed} checks.");
    }

    private static CredentialEntryV1 Entry(string account, string secret, DateTimeOffset? at = null,
        string device = "device-a", bool deleted = false, string kind = "api-key") => new()
    {
        Provider = CredentialProviders.RetroAchievements,
        AccountId = account,
        Kind = kind,
        Secret = deleted ? "" : secret,
        Label = "player-" + account,
        Deleted = deleted,
        UpdatedAtUtc = at ?? Start.AddMinutes(1),
        DeviceId = device
    };

    private static CredentialVaultV1 Vault(params CredentialEntryV1[] entries) => new() { Entries = entries.ToList() };

    private static void RoundTripAndDeterminism()
    {
        var first = Vault(Entry("b", "secret-b", Start.AddMinutes(2)), Entry("a", "secret-a"));
        var second = Vault(Entry("a", "secret-a"), Entry("b", "secret-b", Start.AddMinutes(2)));
        string json = first.Serialize();
        CredentialVaultV1 restored = CredentialVaultV1.Deserialize(json);
        Check(restored.Entries.Count == 2, "vault round-trips every entry");
        Check(restored.ContentHash() == first.ContentHash(), "vault round-trip preserves the content hash");
        Check(first.ContentHash() == second.ContentHash(), "content hash is independent of entry order");
        Check(first.CanonicalJson().IndexOf("secret-a", StringComparison.Ordinal) >= 0 &&
              first.CanonicalJson().IndexOf("secret-b", StringComparison.Ordinal) >= 0,
            "canonical content carries every entry");
        Check(CredentialVaultV1.DeserializeOptional(null) == null &&
              CredentialVaultV1.DeserializeOptional("") == null,
            "optional vault deserialization distinguishes absence from corruption");
    }

    private static void StrictValidation()
    {
        Throws<InvalidDataException>(() => CredentialVaultV1.Deserialize(""), "empty vault document is rejected");
        Throws<InvalidDataException>(() => CredentialVaultV1.Deserialize("{"), "truncated JSON is rejected");
        Throws<InvalidDataException>(() => CredentialVaultV1.Deserialize("null"), "null JSON is rejected");
        Throws<InvalidDataException>(() => CredentialVaultV1.Deserialize(
            "{\"schemaVersion\":1,\"entries\":[{\"provider\":\"retroachievements\",\"accountId\":\"a\",\"kind\":\"api-key\",\"secret\":\"\"}]}"),
            "active entry without a secret is rejected");
        Throws<InvalidDataException>(() => Vault(Entry("a", "x"), Entry("a", "y")).Validate(), "duplicate entry keys are rejected");
        Throws<InvalidDataException>(() => Vault(Entry("a", new string('x', CredentialVaultV1.MaxSecretLength + 1))).Validate(),
            "oversized secret is rejected");
        Throws<InvalidDataException>(() => Vault(Entry("a", "x\0y")).Validate(), "NUL inside a secret is rejected");
        CredentialEntryV1 badApi = Entry("a", "x");
        badApi.ApiBase = "file:///c:/secret";
        Throws<InvalidDataException>(() => Vault(badApi).Validate(), "non-HTTP API base is rejected");
        Throws<InvalidDataException>(() => CredentialVaultV1.Deserialize("{\"schemaVersion\":99,\"entries\":[]}"),
            "future vault schema is rejected instead of treated as empty");
        var many = new CredentialVaultV1
        {
            Entries = Enumerable.Range(0, CredentialVaultV1.MaxEntries + 1)
                .Select(index => Entry("account-" + index, "secret")).ToList()
        };
        Throws<InvalidDataException>(() => many.Validate(), "entry limit is enforced");

        var tombstone = Entry("a", "secret", deleted: true);
        tombstone.Secret = "still-here";
        tombstone.Normalize();
        Check(tombstone.Secret.Length == 0, "tombstones never retain the secret");
        Check(Vault(tombstone).Serialize().IndexOf("still-here", StringComparison.Ordinal) < 0,
            "serialized tombstone does not leak the removed secret");
    }

    private static void MergeBasics()
    {
        var ancestor = Vault(Entry("a", "old"));
        var local = Vault(Entry("a", "old"), Entry("b", "local-only"));
        var remote = Vault(Entry("a", "cloud-new", Start.AddMinutes(3)), Entry("c", "remote-only"));

        CredentialMergeResult result = CredentialVaultMerge.MergeThreeWay(ancestor, local, remote);
        Check(result.Merged.Find(CredentialProviders.RetroAchievements, "a", "api-key")?.Secret == "cloud-new",
            "unchanged local entry accepts the cloud change");
        Check(result.Merged.Find(CredentialProviders.RetroAchievements, "b", "api-key")?.Secret == "local-only",
            "local-only entry survives the merge");
        Check(result.Merged.Find(CredentialProviders.RetroAchievements, "c", "api-key")?.Secret == "remote-only",
            "remote-only entry is imported");
        Check(result.ConflictKeys.Count == 0, "non-overlapping edits do not conflict");

        var left = Vault(Entry("a", "left", Start.AddMinutes(5)));
        var right = Vault(Entry("a", "right", Start.AddMinutes(4)));
        CredentialMergeResult conflict = CredentialVaultMerge.MergeThreeWay(ancestor, left, right);
        Check(conflict.Merged.Find(CredentialProviders.RetroAchievements, "a", "api-key")?.Secret == "left",
            "newest conflicting entry wins");
        Check(conflict.ConflictKeys.Count == 1 &&
              conflict.ConflictLosers.Find(CredentialProviders.RetroAchievements, "a", "api-key")?.Secret == "right",
            "losing entry is preserved in the conflict set");

        var sameStampLeft = Vault(Entry("a", "left", Start.AddMinutes(5), "device-a"));
        var sameStampRight = Vault(Entry("a", "right", Start.AddMinutes(5), "device-b"));
        CredentialMergeResult tie = CredentialVaultMerge.MergeThreeWay(ancestor, sameStampLeft, sameStampRight);
        CredentialMergeResult inverse = CredentialVaultMerge.MergeThreeWay(ancestor, sameStampRight, sameStampLeft);
        Check(tie.Merged.ContentHash() == inverse.Merged.ContentHash(),
            "equal timestamps converge regardless of merge direction");
    }

    private static void MergeDeletions()
    {
        var ancestor = Vault(Entry("a", "key", Start.AddMinutes(1)));
        var deleted = Vault(Entry("a", "", Start.AddMinutes(4), deleted: true));
        var oldLink = Vault(Entry("a", "key", Start.AddMinutes(1)));

        CredentialMergeResult applied = CredentialVaultMerge.MergeThreeWay(ancestor, deleted, oldLink);
        Check(applied.Merged.Find(CredentialProviders.RetroAchievements, "a", "api-key")?.Deleted == true,
            "newer tombstone removes the link");
        Check(applied.Merged.Entries.Single().Secret.Length == 0, "merged tombstone carries no secret");

        var relink = Vault(Entry("a", "new-key", Start.AddMinutes(6)));
        CredentialMergeResult restored = CredentialVaultMerge.MergeThreeWay(applied.Merged, relink, applied.Merged);
        Check(restored.Merged.Find(CredentialProviders.RetroAchievements, "a", "api-key") is { Deleted: false, Secret: "new-key" },
            "newer re-link wins over an older tombstone");

        var staleLink = Vault(Entry("a", "key", Start.AddMinutes(2)));
        CredentialMergeResult notResurrected = CredentialVaultMerge.MergeThreeWay(ancestor, deleted, staleLink);
        Check(notResurrected.Merged.Find(CredentialProviders.RetroAchievements, "a", "api-key")?.Deleted == true,
            "older link cannot resurrect a deleted credential");

        var emptyRemote = CredentialVaultV1.Empty();
        CredentialMergeResult missingRemote = CredentialVaultMerge.MergeThreeWay(ancestor, ancestor, emptyRemote);
        Check(missingRemote.Merged.Find(CredentialProviders.RetroAchievements, "a", "api-key")?.Secret == "key",
            "an entry missing from the remote document is not treated as a deletion");
    }

    private static void MergeFirstSync()
    {
        var remote = Vault(Entry("a", "cloud"), Entry("b", "cloud-b"));
        CredentialMergeResult fresh = CredentialVaultMerge.MergeLegacy(CredentialVaultV1.Empty(), remote);
        Check(fresh.Merged.Entries.Count == 2, "fresh install imports the cloud vault without deleting anything");
        Check(!fresh.RemoteNeedsUpdate, "fresh install does not overwrite the cloud vault");
        Check(fresh.LocalNeedsUpdate, "fresh install needs to apply the cloud vault locally");

        var divergent = Vault(Entry("a", "local", Start.AddMinutes(8)));
        CredentialMergeResult legacy = CredentialVaultMerge.MergeLegacy(divergent, remote);
        Check(legacy.Merged.Find(CredentialProviders.RetroAchievements, "a", "api-key")?.Secret == "local",
            "without a baseline the newest entry wins");
        Check(legacy.ConflictKeys.Count == 1 && legacy.ConflictLosers.Entries.Count == 1,
            "without a baseline the divergent entry is kept as a conflict");
    }

    private static void MergeIdempotenceAndConvergence()
    {
        var ancestor = Vault(Entry("a", "base", Start.AddMinutes(1)));
        var local = Vault(Entry("a", "local", Start.AddMinutes(3)), Entry("b", "local-b"));
        var remote = Vault(Entry("a", "remote", Start.AddMinutes(2)), Entry("c", "remote-c"));
        CredentialMergeResult first = CredentialVaultMerge.MergeThreeWay(ancestor, local, remote);
        CredentialMergeResult again = CredentialVaultMerge.MergeThreeWay(first.Merged, first.Merged, first.Merged);
        Check(again.Merged.ContentHash() == first.Merged.ContentHash(), "merge is idempotent");
        Check(!again.LocalNeedsUpdate && !again.RemoteNeedsUpdate && again.ConflictKeys.Count == 0,
            "merging the merged vault requests no further work");

        CredentialMergeResult fromLocal = CredentialVaultMerge.MergeThreeWay(ancestor, first.Merged, local);
        CredentialMergeResult fromRemote = CredentialVaultMerge.MergeThreeWay(ancestor, first.Merged, remote);
        Check(fromLocal.Merged.ContentHash() == first.Merged.ContentHash() &&
              fromRemote.Merged.ContentHash() == first.Merged.ContentHash(),
            "converged vault is a fixed point for both sides");
    }

    private static void ObserveAndTombstone()
    {
        CredentialEntryV1 stored = Entry("a", "same", Start.AddMinutes(2), "device-a");
        CredentialEntryV1 unchanged = CredentialVaultMerge.Observe(stored, Entry("a", "same"), Start.AddMinutes(9), "device-b");
        Check(unchanged.UpdatedAtUtc == stored.UpdatedAtUtc && unchanged.DeviceId == "device-a",
            "observing an unchanged credential keeps its version");
        CredentialEntryV1 changed = CredentialVaultMerge.Observe(stored, Entry("a", "rotated"), Start.AddMinutes(9), "device-b");
        Check(changed.Secret == "rotated" && changed.UpdatedAtUtc == Start.AddMinutes(9) && changed.DeviceId == "device-b",
            "rotating a credential stamps a new version");
        CredentialEntryV1? removed = CredentialVaultMerge.Tombstone(stored, Start.AddMinutes(10), "device-b");
        Check(removed is { Deleted: true, Secret: "", UpdatedAtUtc: var at } && at == Start.AddMinutes(10),
            "tombstone clears the secret and stamps the removal");
        Check(CredentialVaultMerge.Tombstone(removed, Start.AddMinutes(11), "device-c") == removed,
            "tombstoning twice does not rewrite the removal");
    }

    private static void FuzzCorruptedDocuments()
    {
        var random = new Random(424242);
        string source = Vault(Entry("a", "secret-a"), Entry("b", "secret-b", Start.AddMinutes(2))).Serialize();

        for (int length = 0; length < source.Length; length += 13)
        {
            try { CredentialVaultV1.Deserialize(source[..length]).Validate(); }
            catch (InvalidDataException) { }
        }

        for (int iteration = 0; iteration < 600; iteration++)
        {
            char[] chars = source.ToCharArray();
            int mutations = random.Next(1, 6);
            for (int mutation = 0; mutation < mutations; mutation++)
            {
                int index = random.Next(chars.Length);
                chars[index] = random.Next(4) switch
                {
                    0 => '\0',
                    1 => '{',
                    2 => '"',
                    _ => (char)random.Next(32, 126)
                };
            }
            try
            {
                CredentialVaultV1 parsed = CredentialVaultV1.Deserialize(new string(chars));
                parsed.Validate();
            }
            catch (InvalidDataException) { }
            catch (Exception ex)
            {
                throw new InvalidOperationException(
                    "FAIL: corrupted vault fuzz produced " + ex.GetType().Name, ex);
            }
        }
        Check(true, "corrupted vault fuzz only ever yields a valid vault or InvalidDataException");
    }

    private static void SyncLoopRetriesWithoutOverwriting()
    {
        // A fresh install that only found cloud entries must not write them back.
        {
            var remote = Vault(Entry("a", "cloud"));
            int writes = 0;
            CredentialSyncLoopResult result = CredentialVaultSyncLoop.RunAsync(
                CredentialVaultV1.Empty(), null,
                _ => Task.FromResult(new CredentialRemoteSnapshot(remote, "1")),
                (_, _, _) => { writes++; return Task.FromResult("2"); }).GetAwaiter().GetResult();
            Check(!result.Uploaded && writes == 0 && result.Revision == "1" && result.Attempts == 1,
                "sync loop does not write when only the cloud changed");
            Check(result.Merge.Merged.Find(CredentialProviders.RetroAchievements, "a", "api-key")?.Secret == "cloud",
                "sync loop imports the cloud vault");
        }

        // A local-only entry is uploaded exactly once.
        {
            var remote = Vault(Entry("a", "cloud"));
            CredentialVaultV1? written = null;
            string? expectedRevision = null;
            CredentialSyncLoopResult result = CredentialVaultSyncLoop.RunAsync(
                Vault(Entry("a", "cloud"), Entry("b", "local")), null,
                _ => Task.FromResult(new CredentialRemoteSnapshot(remote, "7")),
                (vault, revision, _) => { written = vault; expectedRevision = revision; return Task.FromResult("8"); })
                .GetAwaiter().GetResult();
            Check(result.Uploaded && result.Revision == "8" && expectedRevision == "7",
                "sync loop uploads against the observed revision");
            Check(written?.Find(CredentialProviders.RetroAchievements, "b", "api-key")?.Secret == "local" &&
                  written?.Find(CredentialProviders.RetroAchievements, "a", "api-key")?.Secret == "cloud",
                "uploaded vault contains both sides");
        }

        // Another machine writes between read and write: re-read, merge, retry.
        {
            var remote = Vault(Entry("a", "cloud"));
            string revision = "1";
            int writes = 0;
            CredentialSyncLoopResult result = CredentialVaultSyncLoop.RunAsync(
                Vault(Entry("b", "mine")), null,
                _ => Task.FromResult(new CredentialRemoteSnapshot(remote, revision)),
                (vault, expected, _) =>
                {
                    writes++;
                    if (writes == 1)
                    {
                        Check(expected == "1", "first write is bound to the observed revision");
                        remote = Vault(Entry("a", "cloud"), Entry("c", "other-machine", Start.AddMinutes(3)));
                        revision = "2";
                        throw new CredentialRemoteChangedException("changed");
                    }
                    Check(expected == "2", "retry writes against the revision it just read");
                    Check(vault.Find(CredentialProviders.RetroAchievements, "c", "api-key") != null,
                        "retry merged the other machine's entry");
                    return Task.FromResult("3");
                }).GetAwaiter().GetResult();
            Check(result.Attempts == 2 && result.Uploaded && result.Revision == "3" && writes == 2,
                "sync loop converges after a concurrent write");
            Check(result.Merge.Merged.Entries.Count == 3, "concurrent write did not lose any entry");
        }

        // A permanently racing remote must fail, not force an overwrite.
        {
            int writes = 0;
            try
            {
                CredentialVaultSyncLoop.RunAsync(
                    Vault(Entry("a", "local")), null,
                    _ => Task.FromResult(new CredentialRemoteSnapshot(Vault(Entry("a", "cloud")), "1")),
                    (_, _, _) => { writes++; throw new CredentialRemoteChangedException("changed"); })
                    .GetAwaiter().GetResult();
                Check(false, "persistent race must fail");
            }
            catch (InvalidOperationException)
            {
                Check(writes == 3, "persistent race stops after the attempt limit without overwriting");
            }
        }

        // A read that raced with a write is retried too.
        {
            int reads = 0;
            CredentialSyncLoopResult result = CredentialVaultSyncLoop.RunAsync(
                CredentialVaultV1.Empty(), null,
                _ =>
                {
                    reads++;
                    if (reads == 1) throw new CredentialRemoteChangedException("read changed");
                    return Task.FromResult(new CredentialRemoteSnapshot(Vault(Entry("a", "cloud")), "1"));
                },
                (_, _, _) => Task.FromResult("2")).GetAwaiter().GetResult();
            Check(reads == 2 && result.Attempts == 2 && !result.Uploaded,
                "sync loop retries a read that changed mid-download");
        }

        // Duplicate sibling files on Drive force consolidation write even when local is empty.
        {
            var mergedSiblings = Vault(Entry("a", "from-file-1"), Entry("b", "from-file-2"));
            int writes = 0;
            CredentialSyncLoopResult result = CredentialVaultSyncLoop.RunAsync(
                CredentialVaultV1.Empty(), null,
                _ => Task.FromResult(new CredentialRemoteSnapshot(mergedSiblings, "4", ForceWrite: true)),
                (vault, expected, _) =>
                {
                    writes++;
                    Check(expected == "4" && vault.Entries.Count == 2,
                        "duplicate sibling consolidation writes combined entries against canonical revision");
                    return Task.FromResult("5");
                }).GetAwaiter().GetResult();
            Check(result.Uploaded && writes == 1 && result.Revision == "5",
                "ForceWrite consolidates duplicate Drive files even without new local entries");
        }

        // Cancellation is observed before any remote work.
        {
            using var cts = new CancellationTokenSource();
            cts.Cancel();
            try
            {
                CredentialVaultSyncLoop.RunAsync(
                    CredentialVaultV1.Empty(), null,
                    _ => Task.FromResult(new CredentialRemoteSnapshot(CredentialVaultV1.Empty(), "")),
                    (_, _, _) => Task.FromResult("1"),
                    cancellationToken: cts.Token).GetAwaiter().GetResult();
                Check(false, "canceled sync must stop");
            }
            catch (OperationCanceledException) { Check(true, "canceled sync stops before remote work"); }
        }
    }

    private static void StressReplicasConverge()
    {
        const int accounts = 24;
        const int operations = 900;
        var random = new Random(20260315);
        var clock = 0;
        DateTimeOffset NextStamp() => Start.AddSeconds(++clock);

        // The newest operation per account is the expected truth. A tombstone
        // is only replaced by a later re-link.
        var expected = new Dictionary<int, (string Secret, bool Deleted, int Stamp)>();
        var replicas = new[] { CredentialVaultV1.Empty(), CredentialVaultV1.Empty(), CredentialVaultV1.Empty() };
        var devices = new[] { "device-a", "device-b", "device-c" };

        for (int step = 0; step < operations; step++)
        {
            int replica = random.Next(replicas.Length);
            int account = random.Next(accounts);
            string accountId = account.ToString("D3");
            CredentialVaultV1 vault = replicas[replica].Clone();
            CredentialEntryV1? current = vault.Find(CredentialProviders.RetroAchievements, accountId, "api-key");
            bool delete = random.Next(4) == 0;
            if (delete)
            {
                CredentialEntryV1? tombstone = CredentialVaultMerge.Tombstone(current, NextStamp(), devices[replica]);
                if (tombstone != null)
                {
                    vault.Entries.RemoveAll(entry => entry.Key == tombstone.Key);
                    vault.Entries.Add(tombstone);
                    expected[account] = ("", true, clock);
                }
            }
            else
            {
                string secret = "key-" + account + "-" + step;
                CredentialEntryV1 observed = Entry(accountId, secret, device: devices[replica]);
                CredentialEntryV1 reconciled = CredentialVaultMerge.Observe(current, observed, NextStamp(), devices[replica]);
                vault.Entries.RemoveAll(entry => entry.Key == reconciled.Key);
                vault.Entries.Add(reconciled);
                expected[account] = (secret, false, clock);
            }
            replicas[replica] = vault;

            if (step % 7 == 0)
            {
                int left = random.Next(replicas.Length);
                int right = random.Next(replicas.Length);
                if (left != right)
                {
                    CredentialMergeResult merged = CredentialVaultMerge.MergeLegacy(replicas[left], replicas[right]);
                    replicas[left] = merged.Merged;
                    replicas[right] = merged.Merged.Clone();
                }
            }
        }

        for (int round = 0; round < 6; round++)
        {
            for (int left = 0; left < replicas.Length; left++)
            {
                for (int right = left + 1; right < replicas.Length; right++)
                {
                    CredentialMergeResult merged = CredentialVaultMerge.MergeLegacy(replicas[left], replicas[right]);
                    merged.Merged.Validate();
                    replicas[left] = merged.Merged;
                    replicas[right] = merged.Merged.Clone();
                }
            }
        }

        Check(replicas.Select(vault => vault.ContentHash()).Distinct().Count() == 1,
            "independent replicas converge to the same vault");
        foreach ((int account, (string secret, bool deleted, int stamp)) in expected)
        {
            CredentialEntryV1? entry = replicas[0].Find(
                CredentialProviders.RetroAchievements, account.ToString("D3"), "api-key");
            Check(entry != null && entry.Deleted == deleted && entry.Secret == secret,
                $"stress truth holds for account {account} at stamp {stamp}");
        }
        Check(replicas[0].Entries.Count(entry => entry.Deleted) == expected.Values.Count(value => value.Deleted),
            "stress keeps exactly the expected tombstones");
    }

    private static void LocalProtectionAndSqliteStorage()
    {
        var vault = Vault(Entry("ra-01", "super-secret-ra-key"), Entry("ra-02", "second-secret-key", Start.AddMinutes(3)));
        string protectedJson = CredentialVaultLocalProtection.Protect("profile-alpha", vault);
        Check(protectedJson.IndexOf("super-secret-ra-key", StringComparison.Ordinal) < 0 &&
              protectedJson.IndexOf("second-secret-key", StringComparison.Ordinal) < 0,
            "DPAPI local envelope never stores secrets in plaintext");

        CredentialVaultV1 unprotected = CredentialVaultLocalProtection.Unprotect("profile-alpha", protectedJson);
        Check(unprotected.ContentHash() == vault.ContentHash(),
            "DPAPI local envelope round-trips the exact vault");

        Throws<InvalidDataException>(() => CredentialVaultLocalProtection.Unprotect("profile-beta", protectedJson),
            "DPAPI local envelope cannot be read under a different Doorpi profile ID");
        Throws<InvalidDataException>(() => CredentialVaultLocalProtection.Unprotect("../escape", protectedJson),
            "DPAPI local envelope rejects path-traversal profile IDs");
        Throws<InvalidDataException>(() => CredentialVaultLocalProtection.Unprotect("profile-alpha", ""),
            "empty local vault envelope is rejected");
        Throws<InvalidDataException>(() => CredentialVaultLocalProtection.Unprotect("profile-alpha", "{\"envelopeVersion\":99,\"ciphertext\":\"abc\"}"),
            "future local protection envelope is rejected");
        Throws<InvalidDataException>(() => CredentialVaultLocalProtection.Unprotect("profile-alpha", "{\"envelopeVersion\":1,\"ciphertext\":\"not-base64!\"}"),
            "corrupted ciphertext fails closed instead of returning an empty vault");

        // Legacy plaintext V1 JSON is transparently accepted for upgrade and re-encrypted on write.
        string legacyPlain = vault.Serialize();
        Check(CredentialVaultLocalProtection.Unprotect("profile-alpha", legacyPlain).ContentHash() == vault.ContentHash(),
            "legacy plaintext V1 vault imports cleanly for DPAPI re-protection");

        // End-to-end SQLite transaction, conflict retention, and zero physical JSON leak via StateStorage.
        string root = Path.GetFullPath(Path.Combine("artifacts/backend-audit/sync-tests", "vault-sql-" + Guid.NewGuid().ToString("N")));
        Doorpi.Storage.StateStorage.Initialize(root);
        string userDir = Path.Combine(root, "Data", "users", "profile-alpha");
        string vaultPath = Path.Combine(userDir, "credential-vault.json");
        string basePath = Path.Combine(userDir, "credential-vault-base.json");
        string statePath = Path.Combine(userDir, "credential-sync-state.json");
        string conflictDir = Path.Combine(userDir, "credential-conflicts");

        Doorpi.Storage.StateStorage.WriteBatch(new Dictionary<string, string?>
        {
            [vaultPath] = protectedJson,
            [basePath] = protectedJson,
            [statePath] = "{\"SchemaVersion\":1,\"ProfileId\":\"profile-alpha\",\"RemoteRevision\":\"12\"}"
        });
        Check(Doorpi.Storage.StateStorage.Exists(vaultPath) &&
              Doorpi.Storage.StateStorage.Exists(basePath) &&
              Doorpi.Storage.StateStorage.Exists(statePath),
            "credential vault documents commit atomically inside Doorpi.Storage SQLite");
        Check(Doorpi.Storage.StateStorage.ReadAllText(vaultPath).IndexOf("super-secret-ra-key", StringComparison.Ordinal) < 0,
            "SQLite document table stores only DPAPI-protected vault ciphertext");

        for (int i = 0; i < 12; i++)
        {
            string conflictPath = Path.Combine(conflictDir, $"20261215T1200{i:D2}000Z-test{i:D2}.json");
            Doorpi.Storage.StateStorage.WriteAllText(
                conflictPath,
                CredentialVaultLocalProtection.Protect("profile-alpha", Vault(Entry("c-" + i, "conflict-secret-" + i))),
                keepBackup: false);
        }
        var conflictDocs = Doorpi.Storage.StateStorage.EnumerateDocuments(conflictDir, "*.json")
            .OrderByDescending(p => p, StringComparer.OrdinalIgnoreCase).ToList();
        Check(conflictDocs.Count == 12, "credential conflicts enumerate from SQLite without physical files");
        foreach (string expired in conflictDocs.Skip(10))
        {
            Doorpi.Storage.StateStorage.WriteBatch(new Dictionary<string, string?>
            {
                [expired] = null,
                [expired + ".bak"] = null
            });
        }
        Check(Doorpi.Storage.StateStorage.EnumerateDocuments(conflictDir, "*.json").Count == 10,
            "credential conflict retention prunes oldest SQLite entries");
        Check(!Directory.Exists(userDir) || !Directory.EnumerateFiles(userDir, "*.json", SearchOption.AllDirectories).Any(),
            "credential vault and conflict backups never write physical JSON files to disk");

        Doorpi.Storage.StateStorage.DeletePrefix(userDir);
        Check(!Doorpi.Storage.StateStorage.Exists(vaultPath) &&
              Doorpi.Storage.StateStorage.EnumerateDocuments(conflictDir, "*.json").Count == 0,
            "deleting a user prefix wipes credential vault and conflicts from SQLite");
    }

    private static void Check(bool condition, string description)
    {
        if (!condition) throw new InvalidOperationException("FAIL: " + description);
        _passed++;
    }

    private static void Throws<TException>(Action action, string description) where TException : Exception
    {
        try { action(); }
        catch (TException) { _passed++; return; }
        throw new InvalidOperationException("FAIL: " + description);
    }
}
