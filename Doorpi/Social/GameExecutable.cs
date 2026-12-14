using System.Globalization;
using System.IO;
using System.Linq;

namespace Doorpi.Social;

internal static class GameExecutable
{
    internal static string Target(GameModel game) =>
        !string.IsNullOrWhiteSpace(game.LaunchCommand) ? LaunchCommand.ExecutablePathOrName(game.LaunchCommand) :
        !string.IsNullOrWhiteSpace(game.LaunchUrl) ? game.LaunchUrl : game.Path;

    // Identidade de destino usada para impedir duas entradas da biblioteca que
    // abrem exatamente o mesmo alvo. Argumentos diferentes continuam sendo
    // jogos distintos, mesmo quando compartilham o executável.
    internal static string LibraryTargetKey(GameModel game)
    {
        string target = NormalizeTarget(game.LaunchTarget);
        if (!game.IsEmulated) return target;
        return string.Join('\u001f', NormalizeTarget(game.EmulatorId), NormalizeTarget(game.RomPath), target);
    }

    internal static GameModel? FindLibraryDuplicate(IEnumerable<GameModel> games, GameModel candidate)
    {
        string key = LibraryTargetKey(candidate);
        if (key.Length == 0) return null;
        return games.FirstOrDefault(other =>
            !ReferenceEquals(other, candidate) &&
            (candidate.Id.Length == 0 || !string.Equals(other.Id, candidate.Id, StringComparison.Ordinal)) &&
            LibraryIdentityKeys(other).Contains(key, StringComparer.Ordinal));
    }

    // Um item de loja pode executar por URL e ainda assim ter um caminho local
    // cadastrado. Todos esses destinos contam como a mesma entrada da biblioteca.
    private static IEnumerable<string> LibraryIdentityKeys(GameModel game)
    {
        string command = NormalizeTarget(game.LaunchCommand);
        string url = NormalizeTarget(game.LaunchUrl);
        string path = NormalizeTarget(game.Path);
        if (command.Length > 0) yield return command;
        if (url.Length > 0) yield return url;
        if (path.Length > 0) yield return path;
        if (game.IsEmulated)
            yield return string.Join('\u001f', NormalizeTarget(game.EmulatorId), NormalizeTarget(game.RomPath),
                NormalizeTarget(game.LaunchTarget));
    }

    private static string NormalizeTarget(string? value)
    {
        string target = (value ?? "").Trim().Trim('"');
        if (target.Length == 0) return "";
        if (!target.Contains("://", StringComparison.Ordinal))
        {
            try
            {
                if (Path.IsPathFullyQualified(target)) target = Path.GetFullPath(target);
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException) { }
            target = target.Replace('/', '\\');
        }
        return target.ToUpperInvariant();
    }

    internal static string FileForMetadata(GameModel game)
    {
        string target = Target(game);
        return target.Contains("://") && string.IsNullOrWhiteSpace(game.LaunchCommand) ? game.Path : target;
    }

    // Hash only the executable Doorpi actually launches. Never hash a launcher
    // shared by store links, a full disc image, or a user's display name.
    internal static string ContentDigest(GameModel game)
    {
        string path = Target(game);
        if (game.IsEmulated || !Path.IsPathFullyQualified(path) ||
            !path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return "";
        using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            128 * 1024, FileOptions.SequentialScan);
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(input));
    }

    internal static string Stamp(GameModel game)
    {
        if (!string.IsNullOrEmpty(game.EmulatorId)) return "";
        try
        {
            var file = new FileInfo(FileForMetadata(game));
            if (!file.Extension.Equals(".exe",StringComparison.OrdinalIgnoreCase) || !file.Exists) return "";
            return string.Create(CultureInfo.InvariantCulture, $"{file.Length}:{file.LastWriteTimeUtc.Ticks}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { return ""; }
    }
}
