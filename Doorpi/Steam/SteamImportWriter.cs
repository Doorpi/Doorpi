using System.IO;
using System.Text.Json;
using Doorpi.Storage;

namespace Doorpi.Steam;

// Network requests may take minutes. Re-read mutable library and history rows for every
// commit, rebasing over local playtime and artwork edits without rebinding the session.
internal sealed class SteamImportWriter(string directory, string account, long sessionRevision, Func<bool> current)
{
    private readonly string _session = SteamProfileStore.SessionPath(directory);
    private readonly string _operation = Path.Combine(directory, "steam-sync-operation.json");
    private readonly string _stage = Path.Combine(directory, "steam-import-stage.json");
    private sealed record Batch(SteamProfileData Snapshot, int[] PendingAppIds, int[]? CheckedLocalAppIds = null);

    // A stage is private to this profile. The profile, cloud and Social keep reading
    // the last published version until all the required queries have succeeded.
    internal static string? StageAccount(string directory)
    {
        string path = Path.Combine(directory, "steam-import-stage.json");
        if (!StateStorage.Exists(path)) return null;
        using var stage = JsonDocument.Parse(StateStorage.ReadAllText(path));
        if (!stage.RootElement.TryGetProperty("Snapshot",out var snapshot) ||
            !snapshot.TryGetProperty("SteamId", out var id) || !SteamLinkClient.ValidSteamId(id.GetString()))
            throw new InvalidDataException("Lote Steam inválido.");
        return id.GetString();
    }

    internal SteamProfileData? ReadStage()
    {
        Validate(default);
        if (!StateStorage.Exists(_stage)) return null;
        var batch = JsonSerializer.Deserialize<Batch>(StateStorage.ReadAllText(_stage));
        if (batch?.Snapshot?.SteamId != account || batch.PendingAppIds == null ||
            batch.PendingAppIds.Any(id => id <= 0) || batch.PendingAppIds.Distinct().Count() != batch.PendingAppIds.Length)
            throw new InvalidDataException("Lote Steam inválido.");
        SteamProfileStore.Validate(batch.Snapshot);
        batch.Snapshot.RetryRequired = true;
        batch.Snapshot.PendingAppIds = batch.PendingAppIds;
        batch.Snapshot.CheckedLocalAppIds = batch.CheckedLocalAppIds ?? [];
        if (batch.Snapshot.CheckedLocalAppIds.Any(id => id <= 0))
            throw new InvalidDataException("Identificador Steam inválido no lote.");
        return batch.Snapshot;
    }

    internal void Stage(SteamProfileData incoming, string operation, CancellationToken token)
    {
        Validate(token);
        if (incoming.SteamId != account) throw new InvalidDataException("Perfil Steam divergente.");
        SteamProfileStore.Validate(incoming);
        var revisions = StateStorage.ReadRevisions([_stage, _operation, _session]);
        var batch = JsonSerializer.Serialize(new Batch(incoming, incoming.PendingAppIds, incoming.CheckedLocalAppIds));
        StateStorage.ExecuteTransaction(() =>
        {
            Validate(token);
            StateStorage.WriteBatchIfRevision(new Dictionary<string,string?> {
                [_stage] = batch, [_stage + ".bak"] = null, [_operation] = operation
            }, revisions);
        });
    }
    private readonly string _library = Path.Combine(directory, "games.json");
    private readonly string _history = Path.Combine(directory, "game-history.json");

    private void Validate(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!current() || StateStorage.GetRevision(_session) != sessionRevision)
            throw new OperationCanceledException("A conta Steam mudou.", token);
    }

    internal (List<GameHistoryEntry> History, List<GameModel> Library) ReadLocal()
    {
        var snapshot = StateStorage.ReadSnapshot([_history, _library]);
        return (Rows<GameHistoryEntry>(snapshot.Documents[_history]), Rows<GameModel>(snapshot.Documents[_library]));
    }

    private static List<T> Rows<T>(string? raw) => raw == null ? [] :
        JsonSerializer.Deserialize<List<T>>(raw) ?? throw new InvalidDataException("Registro da biblioteca inválido.");

    internal SteamProfileData Commit(SteamProfileData incoming, string operation, CancellationToken token,
        IReadOnlyDictionary<string,long>? observed = null)
    {
        if (incoming.RetryRequired || incoming.PendingAppIds.Length != 0 || incoming.HiddenHours)
            throw new InvalidDataException("A sincronização Steam ainda está incompleta.");
        if (incoming.SteamId != account) throw new InvalidDataException("Perfil Steam divergente.");
        string[] steamPaths = SteamProfileStore.DataNames.Select(name => Path.Combine(directory, name)).ToArray();
        for (int attempt = 0; ; attempt++)
        {
            Validate(token);
            var ledgerPath = Path.Combine(directory, "doorpi-local-trophies.json");
            var revisions = StateStorage.ReadRevisions(steamPaths.Concat([_library, _history, _operation, _session, _stage, ledgerPath]));
            var existing = SteamProfileStore.Read(directory);
            if (existing?.SteamId != account && existing?.Games.Count == 0) existing = null;
            var data = SteamProfileMerge.Merge(existing, incoming)!;
            var snapshot = StateStorage.ReadSnapshot([_history, _library]);
            var history = Rows<GameHistoryEntry>(snapshot.Documents[_history]);
            var library = Rows<GameModel>(snapshot.Documents[_library]);
            SteamHistoryImport.Apply(data, history, library);
            var writes = SteamProfileStore.BuildWrites(directory, data);
            // Offline unlocks belong to Doorpi. Keep the Steam response intact.
            if (observed?.Count > 0)
            {
                var ledger = StateStorage.Exists(ledgerPath)
                    ? JsonSerializer.Deserialize<Dictionary<string,long>>(StateStorage.ReadAllText(ledgerPath))
                        ?? throw new InvalidDataException("Registro de conquistas inválido.")
                    : new Dictionary<string,long>();
                bool changed = false;
                foreach (var item in observed) changed |= ledger.TryAdd(item.Key, item.Value);
                if (changed) writes[ledgerPath] = JsonSerializer.Serialize(ledger);
            }
            writes[_stage] = writes[_stage + ".bak"] = null;
            writes[_operation] = operation;
            string historyJson = JsonSerializer.Serialize(history);
            if (snapshot.Documents[_history] != historyJson) writes[_history] = historyJson;
            string libraryJson = JsonSerializer.Serialize(library);
            if (snapshot.Documents[_library] != null && snapshot.Documents[_library] != libraryJson) writes[_library] = libraryJson;
            try
            {
                StateStorage.ExecuteTransaction(() =>
                {
                    Validate(token);
                    StateStorage.WriteBatchIfRevision(writes, revisions);
                });
                return data;
            }
            catch (StorageConflictException) when (attempt < 2) { }
        }
    }
}
