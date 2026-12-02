using System.Globalization;
using System.Net;
using System.Net.Sockets;

namespace ProxyHunter.Core;

public enum ProxyProtocol { Http, Https, Socks4, Socks4a, Socks5 }

// Credentials are deliberately excluded: accepting them would require secure storage.
public sealed record Endpoint(ProxyProtocol Protocol, string Host, int Port)
{
    public string Address => Host.Contains(':') ? $"[{Host}]:{Port}" : $"{Host}:{Port}";
    public string CanonicalId => $"{Protocol.ToString().ToLowerInvariant()}://{Address}";
}

public static class EndpointParser
{
    public static bool TryParse(string? text, ProxyProtocol? hint, out Endpoint? endpoint)
    {
        endpoint = null;
        if (string.IsNullOrWhiteSpace(text) || text.Length > 2048) return false;
        text = text.Trim();
        if (text.Any(char.IsControl) || text.Any(char.IsWhiteSpace)) return false;
        var protocol = hint;
        var delimiter = text.IndexOf("://", StringComparison.Ordinal);
        if (delimiter >= 0)
        {
            protocol = text[..delimiter].ToLowerInvariant() switch
            {
                "http" => ProxyProtocol.Http, "https" => ProxyProtocol.Https,
                "socks4" => ProxyProtocol.Socks4, "socks4a" => ProxyProtocol.Socks4a,
                "socks5" => ProxyProtocol.Socks5, _ => null
            };
            text = text[(delimiter + 3)..];
        }
        if (protocol is null || text.IndexOfAny(['/', '?', '#', '@', '\\']) >= 0) return false;
        string host, portText;
        if (text.StartsWith('['))
        {
            var end = text.IndexOf(']');
            if (end < 2 || end + 1 >= text.Length || text[end + 1] != ':') return false;
            host = text[1..end]; portText = text[(end + 2)..];
            if (!IPAddress.TryParse(host, out var ipv6) || ipv6.AddressFamily != AddressFamily.InterNetworkV6 || host.Contains('%')) return false;
            host = ipv6.ToString();
        }
        else
        {
            var colon = text.LastIndexOf(':');
            if (colon <= 0 || text.IndexOf(':') != colon) return false;
            host = text[..colon]; portText = text[(colon + 1)..];
            if (IPAddress.TryParse(host, out var ip))
            {
                if (ip.AddressFamily != AddressFamily.InterNetwork) return false;
                host = ip.ToString();
            }
            else
            {
                try { host = new IdnMapping().GetAscii(host.TrimEnd('.')).ToLowerInvariant(); }
                catch (ArgumentException) { return false; }
                if (host.Length > 253 || Uri.CheckHostName(host) != UriHostNameType.Dns) return false;
            }
        }
        if (!int.TryParse(portText, NumberStyles.None, CultureInfo.InvariantCulture, out int port) || port is < 1 or > 65535) return false;
        endpoint = new Endpoint(protocol.Value, host, port);
        return true;
    }
}
