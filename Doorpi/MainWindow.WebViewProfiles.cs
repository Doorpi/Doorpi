using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace Doorpi
{
    public partial class MainWindow
    {
        private const string WebViewProfileSchemaVersion = "2";
        private const string GenericWebViewEnvironmentKind = "webapps";
        private const string YouTubeWebViewEnvironmentKind = "youtube";

        private readonly object _webViewProfileStorageLock = new();
        private readonly object _mediaWebViewEnvironmentLock = new();
        private bool _webViewProfileStorageReady;
        private string _webViewProfileStorageError = "";
        private Task<CoreWebView2Environment>? _genericMediaWebViewEnvironmentTask;
        private Task<CoreWebView2Environment>? _youtubeMediaWebViewEnvironmentTask;
        private readonly object _retainedMediaSessionCookieLock = new();
        private readonly Dictionary<string, List<RetainedMediaSessionCookie>> _retainedMediaSessionCookies =
            new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, Task> _retainedMediaSessionCookieCaptures =
            new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, DateTime> _retainedMediaSessionCookieLastPersistedUtc =
            new(StringComparer.OrdinalIgnoreCase);
        private static readonly byte[] RetainedMediaSessionCookieEntropy =
            Encoding.UTF8.GetBytes("Doorpi.WebViewSessionCookieVault.v1");

        private sealed class RetainedMediaSessionCookie
        {
            public string Name { get; init; } = "";
            public string Value { get; init; } = "";
            public string Domain { get; init; } = "";
            public string Path { get; init; } = "/";
            public bool IsHttpOnly { get; init; }
            public bool IsSecure { get; init; }
            public CoreWebView2CookieSameSiteKind SameSite { get; init; }
        }

        private string WebViewProfileSchemaMarkerPath =>
            Path.Combine(DoorpiPaths.BrowserProfilesFolder, ".profile-schema-v2");

        private string WebViewProfileIndexPath =>
            Path.Combine(DoorpiPaths.BrowserProfilesFolder, "profiles-v2.json");

        private string RetainedMediaSessionCookieVaultFolder =>
            Path.Combine(DoorpiPaths.BrowserProfilesFolder, "session-cookie-vault");

        private string GenericWebViewUserDataFolder =>
            Path.Combine(DoorpiPaths.BrowserProfilesFolder, GenericWebViewEnvironmentKind);

        private string YouTubeWebViewUserDataFolder =>
            Path.Combine(DoorpiPaths.BrowserProfilesFolder, YouTubeWebViewEnvironmentKind);

        private string StoreInstallerWebViewRoot =>
            Path.Combine(DoorpiPaths.BrowserProfilesFolder, "store-installer-temp");

        private sealed class StoredWebViewProfile
        {
            public string ProfileName { get; set; } = "";
            public string OwnerUserId { get; set; } = "";
            public string AppKey { get; set; } = "";
            public string EnvironmentKind { get; set; } = GenericWebViewEnvironmentKind;
            public bool PendingDeletion { get; set; }
        }

        private sealed record MediaWebViewProfileIdentity(
            string ProfileName,
            string OwnerUserId,
            string AppKey,
            string EnvironmentKind);

        private void InitializeWebViewProfileStorage()
        {
            lock (_webViewProfileStorageLock)
            {
                if (_webViewProfileStorageReady) return;
                if (!string.IsNullOrWhiteSpace(_webViewProfileStorageError))
                    throw new InvalidOperationException(_webViewProfileStorageError);

                try
                {
                    string root = Path.GetFullPath(DoorpiPaths.BrowserProfilesFolder);
                    string expected = Path.GetFullPath(Path.Combine(DoorpiPaths.DataFolder, "browser-profiles"));
                    if (!string.Equals(root, expected, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("A raiz dos perfis WebView2 não corresponde à pasta de dados esperada.");

                    if (!File.Exists(WebViewProfileSchemaMarkerPath) ||
                        !string.Equals(File.ReadAllText(WebViewProfileSchemaMarkerPath).Trim(), WebViewProfileSchemaVersion, StringComparison.Ordinal))
                    {
                        DeleteDirectoryCompletely(root);
                        Directory.CreateDirectory(root);
                        Directory.CreateDirectory(GenericWebViewUserDataFolder);
                        Directory.CreateDirectory(YouTubeWebViewUserDataFolder);
                        Directory.CreateDirectory(StoreInstallerWebViewRoot);
                        SafeWriteAllText(WebViewProfileIndexPath, "[]");
                        SafeWriteAllText(WebViewProfileSchemaMarkerPath, WebViewProfileSchemaVersion);
                        Debug.WriteLine("[WebViewProfiles] Estrutura Chromium legada removida; schema v2 criado.");
                    }
                    else
                    {
                        Directory.CreateDirectory(root);
                        Directory.CreateDirectory(GenericWebViewUserDataFolder);
                        Directory.CreateDirectory(YouTubeWebViewUserDataFolder);
                        Directory.CreateDirectory(StoreInstallerWebViewRoot);
                        // Snapshot only previous installers. A new one may start before cleanup runs.
                        try
                        {
                            foreach (string path in Directory.GetDirectories(StoreInstallerWebViewRoot))
                                ScheduleStoreInstallerWebViewProfileCleanup(path);
                        }
                        catch (Exception ex)
                        {
                            Debug.WriteLine("[StoreInstall] Pasta temporária ainda em uso; nova limpeza será tentada depois: " + ex.Message);
                        }
                    }

                    _webViewProfileStorageReady = true;
                }
                catch (Exception ex)
                {
                    _webViewProfileStorageError =
                        "Não foi possível limpar e inicializar os perfis Chromium do Doorpi: " + ex.Message;
                    Debug.WriteLine("[WebViewProfiles] " + _webViewProfileStorageError);
                    throw new InvalidOperationException(_webViewProfileStorageError, ex);
                }
            }
        }

        private static void DeleteDirectoryCompletely(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path)) return;

            Exception? lastError = null;
            for (int attempt = 0; attempt < 6; attempt++)
            {
                try
                {
                    foreach (string file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
                    {
                        try { File.SetAttributes(file, FileAttributes.Normal); } catch { }
                    }

                    Directory.Delete(path, recursive: true);
                    return;
                }
                catch (Exception ex)
                {
                    lastError = ex;
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                    Thread.Sleep(120 + (attempt * 120));
                }
            }

            throw new IOException($"A pasta '{path}' continuou em uso após as tentativas de limpeza.", lastError);
        }

        private Task<CoreWebView2Environment> GetMediaWebViewEnvironmentAsync(bool isYouTube)
        {
            InitializeWebViewProfileStorage();

            lock (_mediaWebViewEnvironmentLock)
            {
                ref Task<CoreWebView2Environment>? environmentTask = ref isYouTube
                    ? ref _youtubeMediaWebViewEnvironmentTask
                    : ref _genericMediaWebViewEnvironmentTask;

                if (environmentTask != null) return environmentTask;

                string renderModeVariable = isYouTube
                    ? "DOORPI_YOUTUBE_WEBVIEW_RENDER_MODE"
                    : "DOORPI_WEBVIEW_RENDER_MODE";
                string extraArgsVariable = isYouTube
                    ? "DOORPI_YOUTUBE_WEBVIEW_EXTRA_ARGS"
                    : "DOORPI_MEDIA_WEBVIEW_EXTRA_ARGS";
                string browserArgs = WebViewRuntimeArguments.Build(
                    renderModeVariable,
                    defaultRenderMode: "hardware",
                    extraArgsVariable);
                string userDataFolder = isYouTube
                    ? YouTubeWebViewUserDataFolder
                    : GenericWebViewUserDataFolder;
                bool extensionsEnabled = !isYouTube;
                var options = new CoreWebView2EnvironmentOptions(browserArgs)
                {
                    AreBrowserExtensionsEnabled = extensionsEnabled
                };

                LogWebViewDiagnostic(
                    $"shared-environment-create kind={(isYouTube ? YouTubeWebViewEnvironmentKind : GenericWebViewEnvironmentKind)} " +
                    $"folder={userDataFolder} extensions={extensionsEnabled} args={browserArgs}");

                Task<CoreWebView2Environment> created =
                    CoreWebView2Environment.CreateAsync(null, userDataFolder, options);
                environmentTask = created;
                _ = created.ContinueWith(task =>
                {
                    if (!task.IsFaulted && !task.IsCanceled) return;
                    lock (_mediaWebViewEnvironmentLock)
                    {
                        if (isYouTube && ReferenceEquals(_youtubeMediaWebViewEnvironmentTask, created))
                            _youtubeMediaWebViewEnvironmentTask = null;
                        else if (!isYouTube && ReferenceEquals(_genericMediaWebViewEnvironmentTask, created))
                            _genericMediaWebViewEnvironmentTask = null;
                    }
                }, TaskScheduler.Default);
                return created;
            }
        }

        private static CoreWebView2ControllerOptions CreateMediaWebViewControllerOptions(
            CoreWebView2Environment environment,
            string profileName)
        {
            var options = environment.CreateCoreWebView2ControllerOptions();
            options.ProfileName = profileName;
            options.IsInPrivateModeEnabled = false;
            options.DefaultBackgroundColor = System.Drawing.Color.Black;
            return options;
        }

        private static bool ShouldRetainMediaSessionCookies(string? url)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri)) return false;
            return uri.Host.Equals("open.spotify.com", StringComparison.OrdinalIgnoreCase);
        }

        private string GetRetainedMediaSessionCookieVaultPath(string profileName)
        {
            string safeProfileName = string.Concat((profileName ?? "")
                .Where(character => char.IsLetterOrDigit(character) || character is '_' or '-'));
            if (string.IsNullOrWhiteSpace(safeProfileName))
                throw new InvalidOperationException("O perfil do cofre de sessão não é válido.");
            return Path.Combine(RetainedMediaSessionCookieVaultFolder, safeProfileName + ".bin");
        }

        private void SaveRetainedMediaSessionCookieVault(
            string profileName,
            IReadOnlyCollection<RetainedMediaSessionCookie> cookies)
        {
            byte[] plaintext = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(cookies));
            byte[] encrypted = Array.Empty<byte>();
            string temporaryPath = "";
            try
            {
                encrypted = ProtectedData.Protect(
                    plaintext,
                    RetainedMediaSessionCookieEntropy,
                    DataProtectionScope.CurrentUser);
                Directory.CreateDirectory(RetainedMediaSessionCookieVaultFolder);
                string path = GetRetainedMediaSessionCookieVaultPath(profileName);
                temporaryPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                File.WriteAllBytes(temporaryPath, encrypted);
                File.Move(temporaryPath, path, overwrite: true);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(plaintext);
                if (encrypted.Length > 0) CryptographicOperations.ZeroMemory(encrypted);
                if (!string.IsNullOrWhiteSpace(temporaryPath) && File.Exists(temporaryPath))
                {
                    try { File.Delete(temporaryPath); } catch { }
                }
            }
        }

        private List<RetainedMediaSessionCookie> LoadRetainedMediaSessionCookieVault(string profileName)
        {
            string path = GetRetainedMediaSessionCookieVaultPath(profileName);
            if (!File.Exists(path)) return new();

            byte[] encrypted = File.ReadAllBytes(path);
            byte[] plaintext = Array.Empty<byte>();
            try
            {
                plaintext = ProtectedData.Unprotect(
                    encrypted,
                    RetainedMediaSessionCookieEntropy,
                    DataProtectionScope.CurrentUser);
                return JsonSerializer.Deserialize<List<RetainedMediaSessionCookie>>(plaintext) ?? new();
            }
            catch (Exception ex)
            {
                LogWebViewDiagnostic(
                    $"session-cookie-vault-read-failed profile={profileName} provider=spotify error={TruncateForLog(ex.Message)}");
                return new();
            }
            finally
            {
                CryptographicOperations.ZeroMemory(encrypted);
                if (plaintext.Length > 0) CryptographicOperations.ZeroMemory(plaintext);
            }
        }

        private void DeleteRetainedMediaSessionCookieVault(string profileName)
        {
            if (string.IsNullOrWhiteSpace(profileName)) return;
            try
            {
                string path = GetRetainedMediaSessionCookieVaultPath(profileName);
                if (File.Exists(path)) File.Delete(path);
            }
            catch (Exception ex)
            {
                Debug.WriteLine("[WebViewProfiles] Falha ao excluir cofre da sessão: " + ex.Message);
            }
        }

        private Task CaptureRetainedMediaSessionCookiesAsync(
            CoreWebView2? core,
            string profileName,
            string sourceUrl,
            bool force = false)
        {
            if (core == null || string.IsNullOrWhiteSpace(profileName) ||
                !ShouldRetainMediaSessionCookies(sourceUrl)) return Task.CompletedTask;

            lock (_retainedMediaSessionCookieLock)
            {
                if (_retainedMediaSessionCookieCaptures.TryGetValue(profileName, out Task? pending))
                    return pending;
                if (!force &&
                    _retainedMediaSessionCookieLastPersistedUtc.TryGetValue(profileName, out DateTime lastPersisted) &&
                    DateTime.UtcNow - lastPersisted < TimeSpan.FromSeconds(30))
                {
                    return Task.CompletedTask;
                }

                Task capture = CaptureRetainedMediaSessionCookiesCoreAsync(core, profileName);
                _retainedMediaSessionCookieCaptures[profileName] = capture;
                return capture;
            }
        }

        private async Task CaptureRetainedMediaSessionCookiesAfterDelayAsync(
            CoreWebView2 core,
            string profileName,
            string sourceUrl,
            int delayMilliseconds = 2000)
        {
            try
            {
                await Task.Delay(Math.Max(0, delayMilliseconds));
                await CaptureRetainedMediaSessionCookiesAsync(
                    core,
                    profileName,
                    sourceUrl,
                    force: true);
            }
            catch (Exception ex)
            {
                LogWebViewDiagnostic(
                    $"session-cookie-delayed-retain-failed profile={profileName} provider=spotify error={TruncateForLog(ex.Message)}");
            }
        }

        private async Task CaptureRetainedMediaSessionCookiesCoreAsync(
            CoreWebView2 core,
            string profileName)
        {
            await Task.Yield();
            try
            {
                var retained = new Dictionary<string, RetainedMediaSessionCookie>(StringComparer.Ordinal);
                foreach (string origin in new[]
                         {
                             "https://open.spotify.com/",
                             "https://accounts.spotify.com/",
                             "https://www.spotify.com/"
                         })
                {
                    IReadOnlyList<CoreWebView2Cookie> cookies =
                        await core.CookieManager.GetCookiesAsync(origin);
                    foreach (CoreWebView2Cookie cookie in cookies.Where(item => item.IsSession))
                    {
                        var snapshot = new RetainedMediaSessionCookie
                        {
                            Name = cookie.Name,
                            Value = cookie.Value,
                            Domain = cookie.Domain,
                            Path = string.IsNullOrWhiteSpace(cookie.Path) ? "/" : cookie.Path,
                            IsHttpOnly = cookie.IsHttpOnly,
                            IsSecure = cookie.IsSecure,
                            SameSite = cookie.SameSite
                        };
                        retained[$"{snapshot.Domain}\u001f{snapshot.Path}\u001f{snapshot.Name}"] = snapshot;
                    }
                }

                lock (_retainedMediaSessionCookieLock)
                    _retainedMediaSessionCookies[profileName] = retained.Values.ToList();
                SaveRetainedMediaSessionCookieVault(profileName, retained.Values.ToList());
                lock (_retainedMediaSessionCookieLock)
                    _retainedMediaSessionCookieLastPersistedUtc[profileName] = DateTime.UtcNow;
                LogWebViewDiagnostic(
                    $"session-cookie-retain profile={profileName} provider=spotify count={retained.Count} persisted=true");
            }
            catch (Exception ex)
            {
                LogWebViewDiagnostic(
                    $"session-cookie-retain-failed profile={profileName} provider=spotify error={TruncateForLog(ex.Message)}");
            }
            finally
            {
                lock (_retainedMediaSessionCookieLock)
                    _retainedMediaSessionCookieCaptures.Remove(profileName);
            }
        }

        private async Task RestoreRetainedMediaSessionCookiesAsync(
            CoreWebView2 core,
            string profileName,
            string sourceUrl)
        {
            if (string.IsNullOrWhiteSpace(profileName) || !ShouldRetainMediaSessionCookies(sourceUrl)) return;

            Task? pending;
            lock (_retainedMediaSessionCookieLock)
                _retainedMediaSessionCookieCaptures.TryGetValue(profileName, out pending);
            if (pending != null)
            {
                try { await pending; } catch { }
            }

            List<RetainedMediaSessionCookie> retained;
            lock (_retainedMediaSessionCookieLock)
            {
                retained = _retainedMediaSessionCookies.TryGetValue(profileName, out var stored)
                    ? stored.ToList()
                    : new();
                _retainedMediaSessionCookies.Remove(profileName);
            }
            if (retained.Count == 0)
                retained = LoadRetainedMediaSessionCookieVault(profileName);

            foreach (RetainedMediaSessionCookie snapshot in retained)
            {
                var cookie = core.CookieManager.CreateCookie(
                    snapshot.Name,
                    snapshot.Value,
                    snapshot.Domain,
                    snapshot.Path);
                cookie.IsHttpOnly = snapshot.IsHttpOnly;
                cookie.IsSecure = snapshot.IsSecure;
                cookie.SameSite = snapshot.SameSite;
                core.CookieManager.AddOrUpdateCookie(cookie);
            }
            if (retained.Count > 0)
                LogWebViewDiagnostic(
                    $"session-cookie-restore profile={profileName} provider=spotify count={retained.Count} vault=true");
        }

        private async Task DisposeMediaWebViewAfterSessionCaptureAsync(
            WebView2 view,
            Task sessionCapture,
            bool closingBrowser)
        {
            try { await sessionCapture; } catch { }
            // Generic browser capture usually completes inline. Let queued focus and render run
            // first, but keep disposal on the owning WPF thread.
            if (closingBrowser && !view.Dispatcher.HasShutdownStarted)
                await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
            using (BootStartupTrace.Measure("webapp-dispose"))
            {
                try { view.Dispose(); } catch { }
            }
            if (!Dispatcher.HasShutdownStarted && _cleanupAndExitStarted == 0 && _ytWebView == null)
                await RetryPendingWebViewProfileDeletionsAsync(CancellationToken.None);
        }

        private async Task EnsureWebViewWithProfileAsync(
            WebView2 view,
            CoreWebView2Environment environment,
            string profileName)
        {
            if (string.IsNullOrWhiteSpace(profileName))
                throw new InvalidOperationException("O perfil WebView2 ativo não foi definido.");

            var controllerOptions = CreateMediaWebViewControllerOptions(environment, profileName);
            await view.EnsureCoreWebView2Async(environment, controllerOptions);
        }

        private MediaWebViewProfileIdentity ResolveMediaWebViewProfile(string url, bool isYouTube)
        {
            MediaAppModel? media = null;
            try
            {
                media = LoadMediaApps().FirstOrDefault(app =>
                    string.Equals(app.Url, url, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(app.Id, url, StringComparison.OrdinalIgnoreCase));
            }
            catch { }

            string ownerUserId = !string.IsNullOrWhiteSpace(media?.OwnerUserId)
                ? media.OwnerUserId
                : (string.IsNullOrWhiteSpace(currentUserId) ? "default" : currentUserId);
            string appKey;
            if (_isGenericBrowserMode)
            {
                appKey = DoorpiBrowserAppId;
            }
            else if (media != null)
            {
                appKey = GetMediaAppKey(media);
            }
            else if (isYouTube)
            {
                appKey = "youtube";
            }
            else
            {
                var nativeApp = _nativeApps.FirstOrDefault(app => IsSameCanonicalWebUrl(url, app.Url));
                appKey = nativeApp != default
                    ? nativeApp.Id
                    : Convert.ToHexString(MD5.HashData(Encoding.UTF8.GetBytes(url)))[..10].ToLowerInvariant();
            }

            string environmentKind = isYouTube
                ? YouTubeWebViewEnvironmentKind
                : GenericWebViewEnvironmentKind;
            string profileName = BuildStableWebViewProfileName(ownerUserId, appKey);
            return new MediaWebViewProfileIdentity(
                profileName,
                ownerUserId,
                appKey,
                environmentKind);
        }

        private static string BuildStableWebViewProfileName(string ownerUserId, string appKey)
        {
            static string HashToken(string value)
            {
                string normalized = (value ?? "").Trim().ToLowerInvariant();
                return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(normalized)))
                    [..20]
                    .ToLowerInvariant();
            }

            return $"u_{HashToken(ownerUserId)}_a_{HashToken(appKey)}";
        }

        private void RegisterMediaWebViewProfile(MediaWebViewProfileIdentity identity)
        {
            lock (_webViewProfileStorageLock)
            {
                var profiles = LoadStoredWebViewProfilesUnsafe();
                var existing = profiles.FirstOrDefault(profile =>
                    string.Equals(profile.ProfileName, identity.ProfileName, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(profile.EnvironmentKind, identity.EnvironmentKind, StringComparison.OrdinalIgnoreCase));
                if (existing == null)
                {
                    profiles.Add(new StoredWebViewProfile
                    {
                        ProfileName = identity.ProfileName,
                        OwnerUserId = identity.OwnerUserId,
                        AppKey = identity.AppKey,
                        EnvironmentKind = identity.EnvironmentKind
                    });
                }
                else
                {
                    if (!existing.PendingDeletion && existing.OwnerUserId == identity.OwnerUserId &&
                        existing.AppKey == identity.AppKey) return;
                    existing.OwnerUserId = identity.OwnerUserId;
                    existing.AppKey = identity.AppKey;
                    existing.PendingDeletion = false;
                }

                SaveStoredWebViewProfilesUnsafe(profiles);
            }
        }

        private List<StoredWebViewProfile> LoadStoredWebViewProfilesUnsafe()
        {
            InitializeWebViewProfileStorage();
            if (!File.Exists(WebViewProfileIndexPath)) return new List<StoredWebViewProfile>();
            return JsonSerializer.Deserialize<List<StoredWebViewProfile>>(File.ReadAllText(WebViewProfileIndexPath))
                ?? throw new InvalidDataException("Índice de perfis WebView2 inválido.");
        }

        private void SaveStoredWebViewProfilesUnsafe(List<StoredWebViewProfile> profiles)
        {
            SafeWriteAllText(
                WebViewProfileIndexPath,
                JsonSerializer.Serialize(profiles, IndentedJsonOptions));
        }

        private async Task DeleteMediaWebViewProfileAsync(MediaAppModel media)
        {
            string ownerUserId = string.IsNullOrWhiteSpace(media.OwnerUserId)
                ? currentUserId
                : media.OwnerUserId;
            string appKey = GetMediaAppKey(media);
            await DeleteRegisteredWebViewProfilesAsync(profile =>
                string.Equals(profile.OwnerUserId, ownerUserId, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(profile.AppKey, appKey, StringComparison.OrdinalIgnoreCase));
        }

        private Task DeleteWebViewProfilesForOwnerAsync(string ownerUserId) =>
            DeleteRegisteredWebViewProfilesAsync(profile =>
                string.Equals(profile.OwnerUserId, ownerUserId, StringComparison.OrdinalIgnoreCase));

        private async Task DeleteRegisteredWebViewProfilesAsync(Func<StoredWebViewProfile, bool> predicate)
        {
            List<StoredWebViewProfile> targets;
            lock (_webViewProfileStorageLock)
            {
                var profiles = LoadStoredWebViewProfilesUnsafe();
                targets = profiles.Where(predicate).ToList();
                foreach (var target in targets) target.PendingDeletion = true;
                SaveStoredWebViewProfilesUnsafe(profiles);
            }

            foreach (var target in targets)
                await DeleteRegisteredWebViewProfileAsync(target);
        }

        private async Task DeleteRegisteredWebViewProfileAsync(StoredWebViewProfile target)
        {
            try
            {
                if (!Dispatcher.CheckAccess())
                {
                    await Dispatcher.InvokeAsync(() => DeleteRegisteredWebViewProfileAsync(target)).Task.Unwrap();
                    return;
                }

                bool isYouTube = string.Equals(
                    target.EnvironmentKind,
                    YouTubeWebViewEnvironmentKind,
                    StringComparison.OrdinalIgnoreCase);
                CoreWebView2Environment environment = await GetMediaWebViewEnvironmentAsync(isYouTube);
                var deleteView = new WebView2();
                try { deleteView.DefaultBackgroundColor = System.Drawing.Color.Black; } catch { }
                var host = new Window
                {
                    Width = 1,
                    Height = 1,
                    Left = -32000,
                    Top = -32000,
                    Opacity = 0,
                    ShowActivated = false,
                    ShowInTaskbar = false,
                    WindowStyle = WindowStyle.None,
                    Content = deleteView
                };

                try
                {
                    host.Show();
                    await EnsureWebViewWithProfileAsync(deleteView, environment, target.ProfileName);
                    await deleteView.CoreWebView2.Profile.ClearBrowsingDataAsync();
                    deleteView.CoreWebView2.Profile.Delete();
                }
                finally
                {
                    host.Content = null;
                    try { deleteView.Dispose(); } catch { }
                    try { host.Close(); } catch { }
                }

                lock (_webViewProfileStorageLock)
                {
                    var profiles = LoadStoredWebViewProfilesUnsafe();
                    profiles.RemoveAll(profile =>
                        string.Equals(profile.ProfileName, target.ProfileName, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(profile.EnvironmentKind, target.EnvironmentKind, StringComparison.OrdinalIgnoreCase));
                    SaveStoredWebViewProfilesUnsafe(profiles);
                }
                lock (_retainedMediaSessionCookieLock)
                {
                    _retainedMediaSessionCookies.Remove(target.ProfileName);
                    _retainedMediaSessionCookieCaptures.Remove(target.ProfileName);
                    _retainedMediaSessionCookieLastPersistedUtc.Remove(target.ProfileName);
                }
                DeleteRetainedMediaSessionCookieVault(target.ProfileName);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[WebViewProfiles] Falha ao excluir perfil {target.ProfileName}: {ex.Message}");
            }
        }

        private async Task RetryPendingWebViewProfileDeletionsAsync(CancellationToken cancellationToken)
        {
            List<StoredWebViewProfile> pending;
            try
            {
                lock (_webViewProfileStorageLock)
                    pending = LoadStoredWebViewProfilesUnsafe().Where(profile => profile.PendingDeletion).ToList();
            }
            catch (Exception ex)
            {
                Debug.WriteLine("[WebViewProfiles] Limpeza adiada: " + ex.Message);
                return;
            }

            foreach (var profile in pending)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await DeleteRegisteredWebViewProfileAsync(profile);
            }
        }

        private string CreateStoreInstallerWebViewProfilePath(string storeId)
        {
            InitializeWebViewProfileStorage();
            Directory.CreateDirectory(StoreInstallerWebViewRoot);
            return Path.Combine(
                StoreInstallerWebViewRoot,
                $"{SafePathSegment(storeId)}-{Guid.NewGuid():N}");
        }

        private void ScheduleStoreInstallerWebViewProfileCleanup(string profilePath)
        {
            if (string.IsNullOrWhiteSpace(profilePath)) return;
            _ = Task.Run(async () =>
            {
                for (int attempt = 0; attempt < 12; attempt++)
                {
                    try
                    {
                        await Task.Delay(250 + (attempt * 250)).ConfigureAwait(false);
                        string fullPath = Path.GetFullPath(profilePath);
                        string root = Path.GetFullPath(StoreInstallerWebViewRoot)
                            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) +
                            Path.DirectorySeparatorChar;
                        if (!fullPath.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return;
                        if (Directory.Exists(fullPath)) Directory.Delete(fullPath, recursive: true);
                        return;
                    }
                    catch (Exception ex)
                    {
                        if (attempt == 11)
                            Debug.WriteLine("[StoreInstall] Perfil temporário será limpo no próximo boot: " + ex.Message);
                    }
                }
            });
        }

        private void ClearMediaWebViewEnvironmentReferences()
        {
            lock (_mediaWebViewEnvironmentLock)
            {
                _genericMediaWebViewEnvironmentTask = null;
                _youtubeMediaWebViewEnvironmentTask = null;
            }
        }
    }
}
