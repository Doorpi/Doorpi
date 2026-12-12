using System.IO;
using System.Net.Http;
using System.Text.Json;
using Doorpi.Social;
using Doorpi.Storage;
using Microsoft.Web.WebView2.Core;

namespace Doorpi;

public partial class MainWindow
{
    private sealed class SocialLinkAttempt(string owner, long generation, string profileName)
    {
        public string Owner { get; } = owner;
        public long Generation { get; } = generation;
        public string ProfileName { get; } = profileName;
        public string Nonce { get; } = Guid.NewGuid().ToString("N");
        public Uri? PageUri { get; set; }
        public CoreWebView2? Core { get; set; }
        public string? ProcessingCode { get; set; }
        public bool Accepted { get; set; }
    }

    private SocialLinkAttempt? _socialLinkAttempt;

    private bool IsSocialLinkCurrent(SocialLinkAttempt attempt) =>
        ReferenceEquals(_socialLinkAttempt, attempt) && currentUserId == attempt.Owner &&
        _themeProfileGeneration == attempt.Generation;

    private void EndSocialLinkAttempt(CoreWebView2? core)
    {
        var attempt = _socialLinkAttempt;
        if (attempt == null) return;
        if (!ReferenceEquals(attempt.Core, core)) return;
        _socialLinkAttempt = null;
    }

    private async Task BeginSocialLinkAsync(
        string owner, long generation, string profileName)
    {
        if (!SocialEnabled || string.IsNullOrWhiteSpace(owner) || !IsCurrentSession(owner, generation)) return;

        // Fecha a WebView anterior antes de criar a tentativa. Sem isso, o
        // encerramento da view antiga poderia limpar a tentativa nova, que
        // ainda não teve tempo de anexar o handler de mensagens.
        if (_ytWebView != null)
        {
            CloseYouTubeInline();
            await Task.Delay(300);
        }

        var link = ResolveSocialLinkEndpoint() ?? throw new InvalidOperationException("URL do Social não configurada.");
        var attempt = new SocialLinkAttempt(owner, generation, profileName);
        var builder = new UriBuilder(link)
        {
            Query = "nonce=" + Uri.EscapeDataString(attempt.Nonce) +
                    "&profile=" + Uri.EscapeDataString(profileName)
        };
        attempt.PageUri = builder.Uri;
        _socialLinkAttempt = attempt;

        try
        {
            await OpenWebViewInlineAsync(builder.Uri.AbsoluteUri, appName: "Conectar ao Doorpi Social",
                isGenericBrowser: true, socialLink: attempt);
        }
        catch
        {
            if (IsSocialLinkCurrent(attempt)) _socialLinkAttempt = null;
            throw;
        }
    }

    private async Task AttachSocialLinkAsync(CoreWebView2 core, SocialLinkAttempt attempt)
    {
        if (!IsSocialLinkCurrent(attempt)) return;
        attempt.Core = core;

        core.WebMessageReceived += async (_, args) =>
        {
            string message;
            try { message = args.TryGetWebMessageAsString(); } catch (ArgumentException) { return; }
            if (attempt.Accepted || !IsSocialLinkCurrent(attempt) ||
                !ReferenceEquals(core, _ytWebView?.CoreWebView2) ||
                !SocialLinkMessage.IsSamePage(attempt.PageUri, core.Source) ||
                !SocialLinkMessage.IsSamePage(attempt.PageUri, args.Source)) return;
            if (!SocialLinkMessage.TryReadCode(message, attempt.Nonce, out var code)) return;

            if (attempt.ProcessingCode == code) return;
            attempt.ProcessingCode = code;

            string directory = Path.Combine(dataFolder, "users", attempt.Owner);
            string profilePath = Path.Combine(directory, "user.json");

            try
            {
                var endpoint = ResolveSocialEndpoint() ?? throw new InvalidOperationException("URL do Social não configurada.");
                long revision = StateStorage.GetRevision(profilePath);
                string display = await SendSocialSnapshotAsync(endpoint, attempt.Owner, attempt.Generation,
                    directory, profilePath, attempt.ProfileName, code, CancellationToken.None);
                if (!IsSocialLinkCurrent(attempt)) return;

                try
                {
                    PersistSocialConnection(profilePath, attempt.Owner, attempt.Generation, revision, display);
                }
                catch (Exception ex) when (ex is IOException or InvalidOperationException)
                {
                    PostSocialLinkResult(core, attempt, true, display, "", "",
                        "O vínculo foi criado no Social, mas não foi possível salvar neste perfil do Doorpi. Abra esta tela de novo para salvar.");
                    return;
                }

                attempt.Accepted = true;
                PostSocialLinkResult(core, attempt, true, display, "", "", "");
            }
            catch (SocialApiException ex)
            {
                attempt.ProcessingCode = null;
                PostSocialLinkResult(core, attempt, false, "", ex.Code, ex.Message, "");
            }
            catch (HttpRequestException)
            {
                attempt.ProcessingCode = null;
                PostSocialLinkResult(core, attempt, false, "", "network",
                    "Falha de rede ao acessar o Doorpi Social. Confira sua conexão e tente de novo.", "");
            }
            catch (OperationCanceledException)
            {
                attempt.ProcessingCode = null;
                PostSocialLinkResult(core, attempt, false, "", "timeout",
                    "Tempo de conexão esgotado. Tente de novo.", "");
            }
            catch (Exception)
            {
                attempt.ProcessingCode = null;
                PostSocialLinkResult(core, attempt, false, "", "internal_error",
                    "Não foi possível preparar ou confirmar o snapshot. Tente de novo.", "");
            }
        };
    }

    private static void PostSocialLinkResult(
        CoreWebView2 core, SocialLinkAttempt attempt, bool ok, string name, string code, string message, string warning)
    {
        try
        {
            string payload = JsonSerializer.Serialize(new
            {
                type = "doorpiSocialLinkResult",
                nonce = attempt.Nonce,
                ok,
                name,
                code,
                message,
                warning
            });
            core.PostWebMessageAsJson(payload);
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            // A WebView pode ter sido fechada enquanto o snapshot era enviado.
        }
    }
}
