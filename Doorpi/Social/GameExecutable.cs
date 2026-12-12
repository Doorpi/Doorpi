using System.Globalization;
using System.IO;

namespace Doorpi.Social;

internal static class GameExecutable
{
    internal static string Target(GameModel game) =>
        !string.IsNullOrWhiteSpace(game.LaunchCommand) ? LaunchCommand.ExecutablePathOrName(game.LaunchCommand) :
        !string.IsNullOrWhiteSpace(game.LaunchUrl) ? game.LaunchUrl : game.Path;

    internal static string FileForMetadata(GameModel game)
    {
        string target = Target(game);
        return target.Contains("://") && string.IsNullOrWhiteSpace(game.LaunchCommand) ? game.Path : target;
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
