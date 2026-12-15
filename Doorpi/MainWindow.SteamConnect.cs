using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using Doorpi.Steam;
using Doorpi.Storage;

namespace Doorpi;

public partial class MainWindow
{
    private static SteamLinkClient SteamLogin => new(SteamHttpClient);
    private CancellationTokenSource? _steamAuthorization;
    private CancellationTokenSource? _steamImportCancellation;
    private SteamLinkClient.Attempt? _steamBrowserLink;
    // Only the short-lived browser URL is encoded. The verifier stays in the native process.
    private string? _steamMobileQr;

    private void ClearSteamAuthorization()
    {
        _steamAuthorization = null;
        _steamBrowserLink = null;
        _steamMobileQr = null;
    }

    private void ResetSteamProfileSession()
    {
        _steamAuthorization?.Cancel();
        ClearSteamAuthorization();
        _steamImportCancellation?.Cancel();
        _steamRefreshTimer.Stop();
    }

    private static void OpenSteamBrowser(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
        { throw new SteamLinkException("unavailable", "Não foi possível abrir o navegador. Confira o navegador padrão e tente novamente."); }
    }

    private static SteamPersonalAccess PersonalFromClipboard()
    {
        try { return new SteamPersonalAccess(System.Windows.Clipboard.GetText().Trim()); }
        catch (System.Runtime.InteropServices.ExternalException) { throw SteamPersonalAccess.Invalid(); }
    }

    private async Task BeginSteamConnectAsync(string directory, string owner, long generation, Action<string, bool, string> status,
        bool standard = false, SteamPersonalAccess? personal = null, bool mobile = false)
    {
        if (_steamAuthorization != null)
        {
            if (!mobile && _steamMobileQr == null && _steamBrowserLink != null)
                OpenSteamBrowser(_steamBrowserLink.Url.AbsoluteUri);
            status("Aguardando confirmação da Steam.", true, "");
            return;
        }
        if (_steamImportGate.CurrentCount == 0)
        {
            status("Aguarde a sincronização atual.", true, "");
            return;
        }
        var previous = TryReadSteamSession(directory);
        var path = SteamProfileStore.SessionPath(directory);
        long revision = StateStorage.GetRevision(path);
        string accountPath = Path.Combine(directory, SteamProfileStore.DataNames[0]);
        long accountRevision = StateStorage.GetRevision(accountPath);
        using var authorization = new CancellationTokenSource(TimeSpan.FromMinutes(10));
        var token = authorization.Token;
        _steamAuthorization = authorization;
        _steamMobileQr = mobile ? "" : null;
        bool Current() => IsCurrentSession(owner, generation) && _steamAuthorization == authorization &&
            StateStorage.GetRevision(path) == revision && StateStorage.GetRevision(accountPath) == accountRevision;
        SteamSession? unclaimed = null;
        try
        {
            status(mobile ? "Gerando QR Code…" : "Confirme a conta Steam no navegador.", true, "");
            var attempt = await SteamLogin.StartAsync(token);
            if (!Current()) throw new OperationCanceledException();
            _steamBrowserLink = attempt;
            if (mobile)
            {
                var png = QRCoder.PngByteQRCodeHelper.GetQRCode(attempt.Url.AbsoluteUri, QRCoder.QRCodeGenerator.ECCLevel.M, 8);
                _steamMobileQr = Convert.ToBase64String(png);
                status("Confirme a conta Steam pelo celular.", true, "");
            }
            else OpenSteamBrowser(attempt.Url.AbsoluteUri);
            while (true)
            {
                await Task.Delay(TimeSpan.FromSeconds(3), token);
                if (!Current()) throw new OperationCanceledException();
                try { unclaimed = await SteamLogin.PollAsync(attempt, token); }
                catch (Exception e) when (!token.IsCancellationRequested && (e is HttpRequestException or TaskCanceledException ||
                    e is SteamLinkException { Code: "unavailable" })) { continue; }
                if (!Current()) throw new OperationCanceledException();
                if (unclaimed != null) break;
            }
            if (previous != null && previous.SteamId != unclaimed.SteamId)
                throw new SteamLinkException("account","Confirme a conta Steam já vinculada a este perfil.");
            if (standard) unclaimed.Personal = false;
            if (personal != null)
            {
                await personal.VerifyAsync(SteamHttpClient, unclaimed.SteamId, token);
                if (!Current()) throw new OperationCanceledException();
                unclaimed.Personal = true;
            }
            SteamProfileStore.SaveSession(directory, unclaimed, revision, accountRevision, personal);
            unclaimed = null;
            ScheduleCredentialSync(owner, delayMs: 250);
        }
        catch (OperationCanceledException) when (_steamAuthorization != authorization || !IsCurrentSession(owner, generation))
        { return; }
        catch (OperationCanceledException)
        { throw new SteamLinkException("expired", "O prazo para confirmar a conta terminou. Entre novamente."); }
        finally
        {
            if (unclaimed != null) _ = RevokeSteamAsync(unclaimed);
            if (_steamAuthorization == authorization) ClearSteamAuthorization();
        }
        if (!IsCurrentSession(owner, generation)) return;
        // The external page and the menu can both close without cancelling this task.
        await TryHandleSteamProfileMessageAsync("steamImport", JsonSerializer.SerializeToElement(new { profileId = owner }));
    }

    private static async Task<bool> RevokeSteamAsync(SteamSession session)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        try { await SteamLogin.DisconnectAsync(session, timeout.Token); return true; }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException) { return false; }
    }

    private static SteamSession? TryReadSteamSession(string directory)
    {
        try { return SteamProfileStore.ReadSession(directory); }
        catch (Exception ex) when (ex is CryptographicException or InvalidDataException or FormatException or JsonException)
        {
            Debug.WriteLine("[Steam] Vínculo local ilegível. Entre novamente.");
            return null;
        }
    }
}
