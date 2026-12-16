using System.Net;

namespace LivenCenter.SDK;

public enum ProxyProtocol
{
    Off = 0,
    Http = 1,
    Https = 2,
    Socks5 = 3
}

public sealed record ProxySettings
{
    public ProxyProtocol Protocol { get; init; } = ProxyProtocol.Off;
    public string Host { get; init; } = string.Empty;
    public int Port { get; init; } = 10808;
    public string Username { get; init; } = string.Empty;
    public string Password { get; init; } = string.Empty;

    public bool IsEnabled => Protocol != ProxyProtocol.Off && !string.IsNullOrWhiteSpace(Host) && Port is > 0 and <= 65535;

    public string Scheme => Protocol switch
    {
        ProxyProtocol.Http => "http",
        ProxyProtocol.Https => "https",
        ProxyProtocol.Socks5 => "socks5",
        _ => string.Empty
    };

    /// <summary>
    /// Builds a proxy URI suitable for yt-dlp (--proxy) and .NET WebProxy.
    /// Returns null when proxy is disabled or invalid.
    /// </summary>
    public string? ToProxyUri(bool includeCredentials = true)
    {
        if (!IsEnabled)
            return null;

        var cleanHost = Host.Trim();
        if (cleanHost.Contains(' ') || cleanHost.Contains('\r') || cleanHost.Contains('\n'))
            return null;

        // Wrap raw IPv6 literals if needed
        if (cleanHost.Contains(':') && !cleanHost.StartsWith('['))
            cleanHost = $"[{cleanHost}]";

        if (includeCredentials && !string.IsNullOrEmpty(Username))
        {
            var user = Uri.EscapeDataString(Username);
            var pass = Uri.EscapeDataString(Password ?? string.Empty);
            return $"{Scheme}://{user}:{pass}@{cleanHost}:{Port}";
        }

        return $"{Scheme}://{cleanHost}:{Port}";
    }

    public string ToSafeDisplayString()
    {
        if (!IsEnabled)
            return "Off";
        return $"{Scheme.ToUpperInvariant()} {Host.Trim()}:{Port}";
    }

    public SocketsHttpHandler CreateHttpHandler(bool useProxy = true)
    {
        var handler = new SocketsHttpHandler
        {
            PooledConnectionLifetime = TimeSpan.FromMinutes(2),
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate | DecompressionMethods.Brotli,
            AllowAutoRedirect = true,
            MaxAutomaticRedirections = 5
        };

        if (useProxy && IsEnabled)
        {
            var uriStr = ToProxyUri(includeCredentials: false);
            if (!string.IsNullOrEmpty(uriStr))
            {
                var proxy = new WebProxy(new Uri(uriStr));
                if (!string.IsNullOrEmpty(Username))
                {
                    proxy.Credentials = new NetworkCredential(Username, Password ?? string.Empty);
                }
                handler.Proxy = proxy;
                handler.UseProxy = true;
            }
        }
        else
        {
            handler.UseProxy = false;
        }

        return handler;
    }
}
