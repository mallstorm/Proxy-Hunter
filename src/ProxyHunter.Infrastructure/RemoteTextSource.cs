using System.Net;
using System.Net.Sockets;
using System.Text;
using ProxyHunter.Core;

namespace ProxyHunter.Infrastructure;

/// <summary>One-shot HTTPS TXT import. No redirects, credentials, system proxy or automatic refresh.</summary>
public sealed class RemoteTextSource : IDisposable
{
    private const int MaxBytes = 4 * 1024 * 1024;
    private const int MaxEntries = 20_000;
    private readonly HttpClient _client;

    public RemoteTextSource()
    {
        var handler = new SocketsHttpHandler
        {
            UseProxy = false, AllowAutoRedirect = false, AutomaticDecompression = DecompressionMethods.None,
            ConnectTimeout = TimeSpan.FromSeconds(8), PooledConnectionLifetime = TimeSpan.Zero,
            ConnectCallback = ConnectPublicAsync
        };
        _client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(30) };
    }

    internal RemoteTextSource(HttpMessageHandler handler) => _client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(30) };

    private static async ValueTask<Stream> ConnectPublicAsync(SocketsHttpConnectionContext context, CancellationToken cancellationToken)
    {
        // Resolve once, reject mixed public/private IPv4 answers, then connect to the checked
        // address directly; SocketsHttpHandler still authenticates TLS against the URL hostname.
        var addresses = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, cancellationToken);
        return await ConnectResolvedAsync(addresses, context.DnsEndPoint.Port, IsPublicIPv4, cancellationToken);
    }

    // Policy is injected only for isolated integration tests; the production entry point above
    // always supplies IsPublicIPv4 and the port resolved from the HTTPS URL.
    internal static async ValueTask<Stream> ConnectResolvedAsync(IPAddress[] addresses, int port, Func<IPAddress, bool> allowed, CancellationToken cancellationToken)
    {
        var v4 = addresses.Where(a => a.AddressFamily == AddressFamily.InterNetwork).Distinct().ToArray();
        if (v4.Length == 0 || v4.Any(a => !allowed(a))) throw new HttpRequestException("DNS result is not an allowed public IPv4 address.");
        Exception? last = null;
        foreach (var address in v4)
        {
            var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            try
            {
                await socket.ConnectAsync(new IPEndPoint(address, port), cancellationToken);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch (SocketException ex) { last = ex; socket.Dispose(); }
            catch { socket.Dispose(); throw; }
        }
        throw new HttpRequestException("Unable to connect to the source.", last);
    }

    public static bool IsPublicIPv4(IPAddress address)
    {
        if (address.AddressFamily != AddressFamily.InterNetwork) return false;
        var b = address.GetAddressBytes();
        if (b[0] is 0 or 10 or 127 || b[0] >= 224) return false;
        if (b[0] == 100 && b[1] is >= 64 and <= 127) return false;
        if (b[0] == 169 && b[1] == 254) return false;
        if (b[0] == 172 && b[1] is >= 16 and <= 31) return false;
        if (b[0] == 192 && (b[1] == 168 || b[1] == 0 || (b[1] == 88 && b[2] == 99))) return false;
        if (b[0] == 198 && (b[1] is 18 or 19 || (b[1] == 51 && b[2] == 100))) return false;
        if (b[0] == 203 && b[1] == 0 && b[2] == 113) return false;
        return true;
    }

    public static bool TryValidateUrl(string? address, bool allowQuery, out Uri? uri)
    {
        uri = null;
        if (string.IsNullOrWhiteSpace(address) || address.Length > 2048 || address.Any(char.IsControl) ||
            !Uri.TryCreate(address, UriKind.Absolute, out var parsed) || parsed.Scheme != Uri.UriSchemeHttps ||
            !string.IsNullOrEmpty(parsed.UserInfo) || !string.IsNullOrEmpty(parsed.Fragment) || parsed.Port != 443 ||
            (!allowQuery && !string.IsNullOrEmpty(parsed.Query))) return false;
        uri = parsed;
        return true;
    }

    public async Task<RemoteImport> FetchAsync(string address, ProxyProtocol hint, CancellationToken cancellationToken = default)
    {
        if (!TryValidateUrl(address, allowQuery: true, out var uri) || !Enum.IsDefined(hint))
            throw new ArgumentException("Only HTTPS URLs on port 443 without credentials or fragments are supported.", nameof(address));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(30));
        cancellationToken = deadline.Token;
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        using var response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();
        if (response.Content.Headers.ContentLength > MaxBytes) throw new InvalidDataException("Source exceeds 4 MiB.");
        await using var body = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var buffer = new MemoryStream();
        var chunk = new byte[16384];
        int read;
        while ((read = await body.ReadAsync(chunk, cancellationToken)) != 0)
        {
            if (buffer.Length + read > MaxBytes) throw new InvalidDataException("Source exceeds 4 MiB.");
            buffer.Write(chunk, 0, read);
        }
        buffer.Position = 0;
        using var reader = new StreamReader(buffer, new UTF8Encoding(false, true), detectEncodingFromByteOrderMarks: true);
        var entries = new List<Endpoint>(); var seen = new HashSet<string>(StringComparer.Ordinal);
        int invalid = 0, duplicates = 0;
        while (await reader.ReadLineAsync(cancellationToken) is { } line)
        {
            if (!EndpointParser.TryParse(line, hint, out var endpoint)) { invalid++; continue; }
            if (!seen.Add(endpoint!.CanonicalId)) { duplicates++; continue; }
            if (entries.Count == MaxEntries) throw new InvalidDataException("Source exceeds 20,000 unique addresses.");
            entries.Add(endpoint);
        }
        if (entries.Count == 0) throw new InvalidDataException("The source contains no valid addresses.");
        return new RemoteImport(entries, invalid, duplicates);
    }

    public void Dispose() => _client.Dispose();
}
public sealed record RemoteImport(IReadOnlyList<Endpoint> Entries, int Invalid, int Duplicates);
