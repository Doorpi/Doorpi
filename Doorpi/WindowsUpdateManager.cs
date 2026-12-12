using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Doorpi.Storage;

namespace Doorpi;

internal sealed class WindowsUpdateManager
{
    private const int OrcSucceeded = 2;
    private const int OrcSucceededWithErrors = 3;

    private readonly string _statePath;
    private readonly Func<bool> _rebootRequired;
    private readonly Func<List<WindowsUpdateItem>> _search;
    private readonly DateTimeOffset _bootTime = DateTimeOffset.UtcNow.AddMilliseconds(-Environment.TickCount64);
    private readonly SemaphoreSlim _operationLock = new(1, 1);
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public WindowsUpdateManager(string statePath, Func<bool>? rebootRequired = null,
        Func<List<WindowsUpdateItem>>? search = null)
    {
        _statePath = statePath;
        _rebootRequired = rebootRequired ?? ReadRebootRequired;
        _search = search ?? SearchAvailableUpdates;
    }

    public WindowsUpdateStatus LoadStatus()
    {
        try
        {
            var status = StateStorage.Exists(_statePath)
                ? JsonSerializer.Deserialize<WindowsUpdateStatus>(StateStorage.ReadAllText(_statePath), JsonOptions)
                    ?? throw new InvalidDataException("Estado do Windows Update inválido.")
                : CreateIdleStatus();
            bool reboot = IsRebootRequired();
            // Versões anteriores podiam salvar "reboot-required" com a flag já desativada.
            bool wasPending = status.RebootRequired || status.Status == "reboot-required";
            bool oldInstallation = status.LastCheckedAt < _bootTime &&
                (wasPending || status.Status == "available" || status.OverallPercent == 100);
            if (!status.RefreshPending && ((wasPending && !reboot) || oldInstallation))
            {
                return CheckingStatus(status.LastCheckedAt, reboot);
            }
            status.RebootRequired = reboot;
            if (reboot && status.Status is "idle" or "up-to-date")
            {
                status.Status = "reboot-required";
                status.Message = "Reinício necessário para concluir as atualizações do Windows.";
            }
            return status;
        }
        catch (Exception ex)
        {
            Debug.WriteLine("[WindowsUpdate] Falha ao carregar estado: " + ex.Message);
            return new WindowsUpdateStatus { Status = "error", Error = ex.Message,
                Message = "Não foi possível ler o estado do Windows Update. Verifique as atualizações novamente." };
        }
    }

    private static WindowsUpdateStatus CheckingStatus(DateTimeOffset lastCheckedAt, bool reboot) => new()
    {
        Status = "checking",
        Message = "Verificando atualizações do Windows...",
        LastCheckedAt = lastCheckedAt,
        RebootRequired = reboot
    };

    public bool IsBusy => _operationLock.CurrentCount == 0;

    public async Task<WindowsUpdateStatus> GetStatusAsync(bool scan, IProgress<WindowsUpdateStatus>? progress = null)
    {
        await _operationLock.WaitAsync().ConfigureAwait(false);
        try
        {
            var status = LoadStatus();
            // Sob o semáforo, trabalhos em andamento no cache são de uma execução interrompida.
            if (!scan && !status.RefreshPending && status.Status is not ("checking" or "downloading" or "installing"))
            {
                progress?.Report(status);
                return status;
            }

            var checking = CheckingStatus(status.LastCheckedAt, status.RebootRequired);
            checking.RefreshPending = !scan || status.RefreshPending;
            SaveStatus(checking);
            progress?.Report(checking);

            var updates = await Task.Run(_search).ConfigureAwait(false);
            var rebootRequired = IsRebootRequired();
            var result = new WindowsUpdateStatus
            {
                Status = rebootRequired
                    ? "reboot-required"
                    : updates.Count > 0 ? "available" : "up-to-date",
                Message = rebootRequired
                    ? "Reinício necessário para concluir as atualizações do Windows."
                    : updates.Count > 0
                        ? updates.Count == 1
                            ? "1 atualização disponível pelo Windows Update."
                            : $"{updates.Count} atualizações disponíveis pelo Windows Update."
                        : "Windows atualizado.",
                LastCheckedAt = DateTimeOffset.UtcNow,
                RebootRequired = rebootRequired,
                Updates = updates
            };

            SaveStatus(result);
            progress?.Report(result);
            return result;
        }
        catch (Exception ex)
        {
            var error = LoadStatus();
            error.RefreshPending |= !scan;
            error.Status = IsAccessDenied(ex) ? "access-denied" : "error";
            error.Message = IsAccessDenied(ex)
                ? "O Windows bloqueou a operação automática. Abra o Windows Update para continuar."
                : "Não foi possível verificar as atualizações do Windows.";
            error.Error = ex.Message;
            SaveStatus(error);
            progress?.Report(error);
            return error;
        }
        finally
        {
            _operationLock.Release();
        }
    }

    public async Task<WindowsUpdateStatus> DownloadAndInstallAsync(
        Func<IReadOnlyCollection<WindowsUpdateItem>, IProgress<WindowsUpdateStatus>?, Task<WindowsUpdateInstallResult>> elevatedInstaller,
        IProgress<WindowsUpdateStatus>? progress = null)
    {
        await _operationLock.WaitAsync().ConfigureAwait(false);
        try
        {
            var starting = LoadStatus();
            starting.Status = "checking";
            starting.Message = "Preparando atualizações do Windows...";
            starting.Error = "";
            progress?.Report(starting);
            SaveStatus(starting);

            var updates = await Task.Run(_search).ConfigureAwait(false);
            if (updates.Count == 0)
            {
                var noUpdates = new WindowsUpdateStatus
                {
                    Status = IsRebootRequired() ? "reboot-required" : "up-to-date",
                    Message = IsRebootRequired()
                        ? "Reinício necessário para concluir as atualizações do Windows."
                        : "Windows atualizado.",
                    LastCheckedAt = DateTimeOffset.UtcNow,
                    RebootRequired = IsRebootRequired(),
                    Updates = new List<WindowsUpdateItem>()
                };
                SaveStatus(noUpdates);
                progress?.Report(noUpdates);
                return noUpdates;
            }

            var downloading = new WindowsUpdateStatus
            {
                Status = "downloading",
                Message = "Baixando atualizações do Windows...",
                LastCheckedAt = DateTimeOffset.UtcNow,
                Updates = updates,
                RebootRequired = IsRebootRequired(),
                PackageProgress = updates.Select(update => new WindowsUpdatePackageProgress
                {
                    UpdateId = update.UpdateId,
                    Title = update.Title,
                    Status = update.IsDownloaded ? "downloaded" : "pending",
                    Percent = update.IsDownloaded ? 100 : 0
                }).ToList()
            };
            progress?.Report(downloading);
            SaveStatus(downloading);

            var installResult = await elevatedInstaller(updates, progress).ConfigureAwait(false);
            if (installResult.ResultCode is not OrcSucceeded and not OrcSucceededWithErrors)
            {
                var failed = LoadStatus();
                failed.Status = "error";
                failed.Message = installResult.Phase == "download"
                    ? "O Windows Update não conseguiu baixar um ou mais pacotes."
                    : installResult.Phase == "cancelled"
                        ? "A permissão administrativa foi cancelada."
                        : "O Windows Update não concluiu a instalação automaticamente.";
                failed.LastInstallResultCode = installResult.ResultCode;
                failed.LastInstallHResult = installResult.HResult;
                failed.LastInstallPhase = installResult.Phase;
                failed.Error = installResult.Error;
                failed.PackageResults = installResult.Packages;
                failed.PackageProgress = BuildFinalPackageProgress(updates, installResult.Packages, failed: true);
                SaveStatus(failed);
                progress?.Report(failed);
                return failed;
            }

            var finalUpdates = _search();
            var rebootRequired = IsRebootRequired() || installResult.RebootRequired;
            var status = new WindowsUpdateStatus
            {
                Status = rebootRequired
                    ? "reboot-required"
                    : finalUpdates.Count > 0 ? "available" : "up-to-date",
                Message = rebootRequired
                    ? "Atualizações instaladas. Reinicie para concluir."
                    : finalUpdates.Count > 0
                        ? finalUpdates.Count == 1
                            ? "1 atualização ainda pendente."
                            : $"{finalUpdates.Count} atualizações ainda pendentes."
                        : "Atualizações do Windows instaladas.",
                LastCheckedAt = DateTimeOffset.UtcNow,
                RebootRequired = rebootRequired,
                Updates = finalUpdates,
                LastInstallResultCode = installResult.ResultCode,
                LastInstallHResult = installResult.HResult,
                LastInstallPhase = installResult.Phase,
                PackageResults = installResult.Packages,
                PackageProgress = BuildFinalPackageProgress(updates, installResult.Packages, failed: false),
                OverallPercent = 100
            };

            SaveStatus(status);
            progress?.Report(status);
            return status;
        }
        catch (Exception ex)
        {
            var error = LoadStatus();
            error.Status = IsAccessDenied(ex) ? "access-denied" : "error";
            error.Message = IsAccessDenied(ex)
                ? "O Windows bloqueou a instalação automática. Abra o Windows Update para continuar."
                : "Falha ao instalar as atualizações do Windows.";
            error.Error = ex.Message;
            SaveStatus(error);
            progress?.Report(error);
            return error;
        }
        finally
        {
            _operationLock.Release();
        }
    }

    public bool IsRebootRequired() => _rebootRequired();

    private static bool ReadRebootRequired()
    {
        try
        {
            var type = Type.GetTypeFromProgID("Microsoft.Update.SystemInfo", throwOnError: false);
            if (type != null)
            {
                dynamic info = Activator.CreateInstance(type)!;
                return (bool)info.RebootRequired;
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine("[WindowsUpdate] WUA reboot check falhou: " + ex.Message);
        }

        bool hasRebootKey = PendingRebootRegistryKeys.Any(path =>
        {
            try
            {
                using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(path);
                return key != null;
            }
            catch
            {
                return false;
            }
        });

        if (hasRebootKey) return true;

        try
        {
            using var sessionManager = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
                @"SYSTEM\CurrentControlSet\Control\Session Manager");
            return sessionManager?.GetValue("PendingFileRenameOperations") != null;
        }
        catch
        {
            return false;
        }
    }

    private static WindowsUpdateStatus CreateIdleStatus()
    {
        return new WindowsUpdateStatus
        {
            Status = "idle",
            Message = "As atualizações do Windows ainda não foram verificadas.",
            RebootRequired = false,
            Updates = new List<WindowsUpdateItem>()
        };
    }

    private static List<WindowsUpdatePackageProgress> BuildFinalPackageProgress(
        IReadOnlyCollection<WindowsUpdateItem> updates,
        IReadOnlyCollection<WindowsUpdatePackageResult> results,
        bool failed)
    {
        var resultById = results
            .Where(result => !string.IsNullOrWhiteSpace(result.UpdateId))
            .ToDictionary(result => result.UpdateId, StringComparer.OrdinalIgnoreCase);

        return updates.Select(update =>
        {
            resultById.TryGetValue(update.UpdateId, out var result);
            bool packageFailed = result != null && result.ResultCode is not OrcSucceeded and not OrcSucceededWithErrors;
            return new WindowsUpdatePackageProgress
            {
                UpdateId = update.UpdateId,
                Title = update.Title,
                Status = result?.RebootRequired == true
                    ? "reboot-required"
                    : packageFailed || (failed && result == null) ? "error" : "installed",
                Percent = packageFailed ? 0 : 100,
                RebootRequired = result?.RebootRequired == true
            };
        }).ToList();
    }

    private static List<WindowsUpdateItem> SearchAvailableUpdates()
    {
        dynamic session = CreateUpdateSession();
        dynamic searcher = session.CreateUpdateSearcher();
        dynamic result = searcher.Search("IsInstalled=0 and IsHidden=0 and Type='Software'");
        dynamic updateCollection = result.Updates;

        var updates = new List<WindowsUpdateItem>();
        int count = (int)updateCollection.Count;
        for (int i = 0; i < count; i++)
        {
            dynamic update = updateCollection.Item(i);
            updates.Add(MapUpdate(update));
        }

        return updates
            .OrderByDescending(u => u.IsDownloaded)
            .ThenBy(u => u.Title, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private static dynamic CreateUpdateSession()
    {
        var type = Type.GetTypeFromProgID("Microsoft.Update.Session", throwOnError: true)!;
        dynamic session = Activator.CreateInstance(type)!;
        session.ClientApplicationID = "Doorpi";
        return session;
    }

    private static WindowsUpdateItem MapUpdate(dynamic update)
    {
        return new WindowsUpdateItem
        {
            UpdateId = SafeString(() => update.Identity.UpdateID),
            RevisionNumber = SafeInt(() => update.Identity.RevisionNumber),
            Title = SafeString(() => update.Title),
            Description = SafeString(() => update.Description),
            MsrcSeverity = SafeString(() => update.MsrcSeverity),
            IsDownloaded = SafeBool(() => update.IsDownloaded),
            RebootBehavior = SafeInt(() => update.InstallationBehavior.RebootBehavior),
            SizeBytes = SafeLong(() => update.MaxDownloadSize)
        };
    }

    private static string SafeString(Func<dynamic> read)
    {
        try { return Convert.ToString(read()) ?? ""; }
        catch { return ""; }
    }

    private static int SafeInt(Func<dynamic> read)
    {
        try { return Convert.ToInt32(read()); }
        catch { return 0; }
    }

    private static long SafeLong(Func<dynamic> read)
    {
        try { return Convert.ToInt64(read()); }
        catch { return 0; }
    }

    private static bool SafeBool(Func<dynamic> read)
    {
        try { return Convert.ToBoolean(read()); }
        catch { return false; }
    }

    private static bool IsAccessDenied(Exception ex)
    {
        if (ex is UnauthorizedAccessException) return true;
        if (ex is COMException comEx)
        {
            uint code = unchecked((uint)comEx.HResult);
            return code is 0x80070005 or 0x80240044;
        }

        return ex.InnerException != null && IsAccessDenied(ex.InnerException);
    }

    private void SaveStatus(WindowsUpdateStatus status)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_statePath)!);
            StateStorage.WriteAllText(_statePath, JsonSerializer.Serialize(status, JsonOptions));
        }
        catch (Exception ex)
        {
            Debug.WriteLine("[WindowsUpdate] Falha ao salvar estado: " + ex.Message);
        }
    }

    private static readonly string[] PendingRebootRegistryKeys =
    {
        @"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending",
        @"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired"
    };

}

internal sealed class WindowsUpdateStatus
{
    public bool RefreshPending { get; set; }
    public string Status { get; set; } = "idle";
    public string Message { get; set; } = "";
    public DateTimeOffset LastCheckedAt { get; set; } = DateTimeOffset.MinValue;
    public bool RebootRequired { get; set; }
    public List<WindowsUpdateItem> Updates { get; set; } = new();
    public string Error { get; set; } = "";
    public int LastInstallResultCode { get; set; }
    public int LastInstallHResult { get; set; }
    public string LastInstallPhase { get; set; } = "";
    public List<WindowsUpdatePackageResult> PackageResults { get; set; } = new();
    public int OverallPercent { get; set; }
    public List<WindowsUpdatePackageProgress> PackageProgress { get; set; } = new();
}

internal sealed class WindowsUpdateItem
{
    public string UpdateId { get; set; } = "";
    public int RevisionNumber { get; set; }
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public string MsrcSeverity { get; set; } = "";
    public bool IsDownloaded { get; set; }
    public int RebootBehavior { get; set; }
    public long SizeBytes { get; set; }
}

internal sealed class WindowsUpdateInstallResult
{
    public string Phase { get; set; } = "";
    public int ResultCode { get; set; }
    public int HResult { get; set; }
    public bool RebootRequired { get; set; }
    public string Error { get; set; } = "";
    public List<WindowsUpdatePackageResult> Packages { get; set; } = new();
}

internal sealed class WindowsUpdatePackageResult
{
    public string UpdateId { get; set; } = "";
    public string Title { get; set; } = "";
    public int ResultCode { get; set; }
    public int HResult { get; set; }
    public bool RebootRequired { get; set; }
}

internal sealed class WindowsUpdatePackageProgress
{
    public string UpdateId { get; set; } = "";
    public string Title { get; set; } = "";
    public string Status { get; set; } = "pending";
    public int Percent { get; set; }
    public bool RebootRequired { get; set; }
}
