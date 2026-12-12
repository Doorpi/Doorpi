namespace Doorpi.Social;

internal static class SocialEndpoint
{
    internal static Uri? ResolveBase(string? runtime, string? build, bool development)
    {
        var value = !string.IsNullOrWhiteSpace(runtime) ? runtime : build;
        if (string.IsNullOrWhiteSpace(value) && development) value = "http://localhost:8080";
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || string.IsNullOrEmpty(uri.Host) ||
            uri.UserInfo.Length > 0 || uri.Query.Length > 0 || uri.Fragment.Length > 0) return null;
        if (uri.Scheme != "https" && !(uri.Scheme == "http" && uri.Host is "localhost" or "127.0.0.1")) return null;
        return new Uri(uri.AbsoluteUri.TrimEnd('/') + "/");
    }

    internal static Uri? Resolve(string? runtime, string? build, bool development) =>
        ResolveBase(runtime, build, development) is { } root
            ? new Uri(root, "v1/connections/doorpi/complete")
            : null;

    internal static Uri? ResolveLink(string? runtime, string? build, bool development) =>
        ResolveBase(runtime, build, development) is { } root
            ? new Uri(root, "v1/connections/doorpi/link")
            : null;
}
