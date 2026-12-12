namespace Doorpi;

internal static class MediaResponsePolicy
{
    internal static bool SuppliesMetadata(string appId, string url) => appId switch
    {
        "netflix" => url.Contains("/metadata", StringComparison.OrdinalIgnoreCase),
        "disneyplus" => url.Contains("/page/entity-", StringComparison.OrdinalIgnoreCase) ||
                        url.Contains("/deeplink", StringComparison.OrdinalIgnoreCase),
        _ => false
    };
}
