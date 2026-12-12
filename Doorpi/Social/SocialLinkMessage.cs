using System.Text.Json;

namespace Doorpi.Social;

internal static class SocialLinkMessage
{
    internal const string Prefix = "doorpi_social_link:";

    internal static bool TryReadCode(string? message, string? expectedNonce, out string code)
    {
        code = "";
        if (message == null || !message.StartsWith(Prefix, StringComparison.Ordinal)) return false;

        try
        {
            using var document = JsonDocument.Parse(message[Prefix.Length..]);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("type", out var type) ||
                type.ValueKind != JsonValueKind.String ||
                type.GetString() != "doorpiSocialLinkCode" ||
                !root.TryGetProperty("nonce", out var nonce) ||
                nonce.ValueKind != JsonValueKind.String ||
                nonce.GetString() != expectedNonce ||
                !root.TryGetProperty("code", out var codeNode) ||
                codeNode.ValueKind != JsonValueKind.String) return false;

            string? value = codeNode.GetString();
            if (!SocialSnapshot.ValidCode(value ?? "")) return false;
            code = value!;
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    internal static bool IsSamePage(Uri? expected, string? source)
    {
        if (expected == null || !Uri.TryCreate(source, UriKind.Absolute, out var uri)) return false;
        return string.Equals(uri.Scheme, expected.Scheme, StringComparison.OrdinalIgnoreCase) &&
               string.Equals(uri.Host, expected.Host, StringComparison.OrdinalIgnoreCase) &&
               uri.Port == expected.Port &&
               string.Equals(uri.AbsolutePath, expected.AbsolutePath, StringComparison.Ordinal);
    }
}
