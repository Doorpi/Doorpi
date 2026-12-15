using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

namespace Doorpi;

public partial class MainWindow
{
    private void RunOneTimePlaytimeRepairForActiveUser()
    {
        string owner = currentUserId;
        long generation = Interlocked.Read(ref _themeProfileGeneration);
        if (string.IsNullOrWhiteSpace(owner) || owner == "default") return;

        try
        {
            var outcome = PlaytimeCorruptionRepair.RepairProfileOnce(
                dataFolder,
                owner,
                () => owner == currentUserId && generation == Interlocked.Read(ref _themeProfileGeneration));
            if (outcome.Repaired.Count > 0)
            {
                foreach (var item in outcome.Repaired)
                {
                    Debug.WriteLine(
                        $"[PlaytimeRepair] {owner} · {item.Name}: {item.BeforeMinutes}min -> {item.AfterMinutes}min ({item.Reason})");
                }
                ScheduleProfileSync(owner);
                ScheduleSocialSync(owner);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            Debug.WriteLine("[PlaytimeRepair] Falha ao verificar horas legadas: " + ex.Message);
        }
    }

    private void ReconcileLibraryAndCatalogAfterRemoteApply(string profileId)
    {
        if (!string.Equals(profileId, currentUserId, StringComparison.OrdinalIgnoreCase)) return;
        long generation = Interlocked.Read(ref _themeProfileGeneration);

        try
        {
            string profileGamesPath = Path.Combine(dataFolder, "users", profileId, "games.json");
            if (Doorpi.Storage.StateStorage.Exists(profileGamesPath))
            {
                var before = LoadGames()
                    .Select(g => (g.Id, g.TotalPlaytimeMinutes, g.LastPlayed, g.IgdbId, g.LocalSteamAppId))
                    .ToArray();
                SaveGames(LoadGames(), recordHistoryCheckpoint: true);
                var after = LoadGames()
                    .Select(g => (g.Id, g.TotalPlaytimeMinutes, g.LastPlayed, g.IgdbId, g.LocalSteamAppId))
                    .ToArray();

                if (!before.SequenceEqual(after) && _interactiveUserSessionStarted)
                {
                    Dispatcher.Invoke(() =>
                    {
                        if (IsCurrentSession(profileId, generation))
                            LoadGamesIntoUI();
                    });
                }
            }

            if (_interactiveUserSessionStarted)
            {
                Dispatcher.Invoke(() =>
                {
                    if (!IsCurrentSession(profileId, generation)) return;
                    if (_catalogReview is { Notice: false, Replacement: null })
                    {
                        ResetCatalogReview();
                    }
                    PostCatalogPendingSnapshot(profileId);
                });
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine("[ProfileSync] Falha ao reconciliar biblioteca após aplicar nuvem: " + ex.Message);
        }
    }
}
