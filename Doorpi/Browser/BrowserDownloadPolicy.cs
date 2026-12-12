using System.IO;

namespace Doorpi;

internal static class BrowserDownloadPolicy
{
    // Compare complete path segments without opening files or probing network drives.
    internal static bool IsInWatchedFolder(string path, IEnumerable<string> roots)
    {
        if (!Path.IsPathFullyQualified(path)) return false;
        string fullPath = Path.GetFullPath(path);
        foreach (string root in roots)
        {
            if (string.IsNullOrWhiteSpace(root) || !Path.IsPathFullyQualified(root)) continue;
            string relative = Path.GetRelativePath(root, fullPath);
            if (!Path.IsPathRooted(relative) && relative is not ("." or "..") &&
                !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                return true;
        }
        return false;
    }
}
