using System.IO;

namespace Doorpi;

internal static class SaveLaunchRoute
{
    private static string? Provider(string target)
    {
        if (target.StartsWith("shell:AppsFolder", StringComparison.OrdinalIgnoreCase)) return "Xbox / pacote Windows";
        if (Uri.TryCreate(target,UriKind.Absolute,out var uri) && !uri.IsFile)
            return uri.Scheme.ToLowerInvariant() switch
            {
                "steam" => "Steam", "com.epicgames.launcher" => "Epic", "goggalaxy" => "GOG",
                "uplay" or "ubisoftconnect" => "Ubisoft Connect", "origin" or "origin2" or "link2ea" or "eadm" => "EA app",
                "rockstar" or "rockstar-games-launcher" => "Rockstar Games Launcher",
                "ms-xbox" or "ms-xbox-game" or "ms-gamingoverlay" => "Xbox", _ => uri.Scheme
            };
        return Path.GetFileNameWithoutExtension(target).ToLowerInvariant() switch
        {
            "steam" => "Steam", "epicgameslauncher" => "Epic", "galaxyclient" => "GOG",
            "ubisoftconnect" or "upc" or "uplay" or "uplayservice" => "Ubisoft Connect",
            "eadesktop" or "ealauncher" or "ealink" or "origin" => "EA app",
            "playgtav" or "playrdr2" or "socialclubhelper" or "rockstarservice" => "Rockstar Games Launcher",
            "larilauncher" => "Larian Launcher", "riotclientservices" => "Riot Client",
            "gamelaunchhelper" or "xboxpcapp" => "Xbox",
            "launcher" => target.Contains("Rockstar",StringComparison.OrdinalIgnoreCase) ? "Rockstar Games Launcher" : "launcher externo",
            "cmd" or "powershell" or "pwsh" or "explorer" or "rundll32" or "wscript" or "cscript" => "comando intermediário",
            _ => null
        };
    }

    private static IOException Unsupported(string name) => new($"Lançamento via {name}. O Doorpi ainda não consegue confirmar o isolamento dos saves desse fluxo. A troca está bloqueada.");

    internal static string Resolve(string source,string url,string path,string command)
    {
        string primary = string.IsNullOrWhiteSpace(url) ? path : url;
        if (!string.IsNullOrWhiteSpace(command))
        {
            if (!LaunchCommand.TryParse(command,out var spec) || spec == null) throw Unsupported("comando personalizado");
            var client = Provider(spec.FileName);
            if (client != null) throw Unsupported(client + " (comando personalizado)");
            if (!spec.FileName.Equals(path,StringComparison.OrdinalIgnoreCase) || !primary.Equals(path,StringComparison.OrdinalIgnoreCase))
                throw Unsupported("comando personalizado diferente do destino cadastrado");
        }
        var route = Provider(primary);
        var additional = Provider(path);
        if (additional != null && additional != route) throw Unsupported(additional);
        string origin = source.Trim().ToLowerInvariant();
        bool genericOrigin = origin is "" or "local" or "folder" or "windows" or "manual" or "custom";
        string storeOrigin = origin switch { "gog galaxy" => "gog", "epic games" => "epic", _ => origin };
        if (!genericOrigin && !string.Equals(storeOrigin,route,StringComparison.OrdinalIgnoreCase))
            throw Unsupported(source);
        if (route != null)
        {
            if (Uri.TryCreate(primary,UriKind.Absolute,out var uri) && !uri.IsFile)
            {
                if (route == "Steam" && StorageUninstallEvidence.SteamLaunchAppId(primary) != null) return route;
                if (route == "Epic" && uri.Host.Equals("apps",StringComparison.OrdinalIgnoreCase)) return route;
                if (route == "GOG" && uri.Host.Equals("launch",StringComparison.OrdinalIgnoreCase)) return route;
            }
            throw Unsupported(route);
        }
        if (!primary.Equals(path,StringComparison.OrdinalIgnoreCase)) throw Unsupported("destino indireto");
        if (!Path.IsPathFullyQualified(path) || !Path.GetExtension(path).Equals(".exe",StringComparison.OrdinalIgnoreCase))
            throw Unsupported("atalho ou destino desconhecido");
        return "";
    }

    internal static string EpicGuestExecutable(string launchUrl, string selectedExe, string? manifestDirectory = null)
    {
        string id = Uri.UnescapeDataString(new Uri(launchUrl).AbsolutePath.Trim('/'));
        string manifests = manifestDirectory ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "Epic", "EpicGamesLauncher", "Data", "Manifests");
        string? match = null;
        foreach (var file in Directory.EnumerateFiles(manifests, "*.item"))
        {
            using var doc = System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllText(file));
            var item = doc.RootElement;
            string? Field(string key) => item.TryGetProperty(key, out var value) ? value.GetString() : null;
            var parts = new[] { Field("CatalogNamespace"), Field("CatalogItemId"), Field("AppName") };
            if (parts.Any(string.IsNullOrWhiteSpace) || string.Join(":", parts) != id) continue;
            if (match != null || !item.TryGetProperty("bCanRunOffline", out var offline) ||
                offline.ValueKind != System.Text.Json.JsonValueKind.True ||
                !item.TryGetProperty("bRequiresAuth", out var auth) ||
                auth.ValueKind != System.Text.Json.JsonValueKind.False || !string.IsNullOrWhiteSpace(Field("LaunchCommand")))
                throw new IOException("O manifesto Epic não confirma lançamento direto offline sem autenticação e sem comando adicional.");
            string install = Field("InstallLocation") ?? "";
            string relative = Field("LaunchExecutable") ?? "";
            if (!Path.IsPathFullyQualified(install) || string.IsNullOrWhiteSpace(relative) || Path.IsPathRooted(relative))
                throw new IOException("Caminho de instalação Epic inválido.");
            string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(install));
            string exe = Path.GetFullPath(Path.Combine(root, relative));
            if (!exe.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                !exe.Equals(Path.GetFullPath(selectedExe), StringComparison.OrdinalIgnoreCase) || !exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !File.Exists(exe))
                throw new IOException("Selecione o executável declarado no manifesto da instalação Epic.");
            CheckGuestExecutable(exe);
            match = exe;
        }
        return match ?? throw new IOException("Instalação Epic sem manifesto correspondente ao jogo cadastrado.");
    }

    internal static void CheckGuestExecutable(string exe)
    {
        var launcher = Provider(exe);
        if (launcher != null) throw Unsupported(launcher);
    }
}
