using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace LivenCenter.Core.Security;

/// <summary>
/// Encrypts sensitive credentials (e.g. proxy password) using Windows DPAPI (CurrentUser scope)
/// so secrets are never stored in plain text inside Data/settings.json.
/// </summary>
public static partial class SecretProtector
{
    private const string Prefix = "dpapi:";
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("LivenCenter.ProxySecret.v1");

    public static string Protect(string? plainText)
    {
        if (string.IsNullOrEmpty(plainText))
            return string.Empty;

        if (plainText.StartsWith(Prefix, StringComparison.Ordinal))
            return plainText;

        if (OperatingSystem.IsWindows())
        {
            var bytes = Encoding.UTF8.GetBytes(plainText);
            var encrypted = ProtectWindows(bytes);
            return Prefix + Convert.ToBase64String(encrypted);
        }

        // Non-Windows fallback (future cross-platform builds)
        return plainText;
    }

    public static string Unprotect(string? storedValue)
    {
        if (string.IsNullOrEmpty(storedValue))
            return string.Empty;

        if (!storedValue.StartsWith(Prefix, StringComparison.Ordinal))
            return storedValue;

        if (!OperatingSystem.IsWindows())
            return string.Empty;

        try
        {
            var payload = Convert.FromBase64String(storedValue[Prefix.Length..]);
            var decrypted = UnprotectWindows(payload);
            return Encoding.UTF8.GetString(decrypted);
        }
        catch
        {
            return string.Empty;
        }
    }

    public static string RedactSecrets(string input)
    {
        if (string.IsNullOrEmpty(input))
            return input;
        return ProxyCredentialRegex().Replace(input, "$1***:***@");
    }

    [SupportedOSPlatform("windows")]
    private static byte[] ProtectWindows(byte[] data)
        => ProtectedData.Protect(data, Entropy, DataProtectionScope.CurrentUser);

    [SupportedOSPlatform("windows")]
    private static byte[] UnprotectWindows(byte[] data)
        => ProtectedData.Unprotect(data, Entropy, DataProtectionScope.CurrentUser);

    [GeneratedRegex(@"((?:https?|socks5h?)://)([^:@\s/]+):([^@\s/]+)@", RegexOptions.IgnoreCase)]
    private static partial Regex ProxyCredentialRegex();
}
