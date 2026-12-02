using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using ProxyHunter.Core;

namespace ProxyHunter.Engine;

/// <summary>Bounded real HTTP requests through the selected proxy; normal TLS validation.</summary>
public sealed class ProxyChecker
{
    private readonly Func<IPAddress, bool> _allowed;
    public ProxyChecker() : this(IsPublicIPv4) { }
    internal ProxyChecker(Func<IPAddress, bool> allowed) => _allowed = allowed;
    public static bool IsPublicIPv4(IPAddress address)
    {
        if (address.AddressFamily != AddressFamily.InterNetwork) return false;
        var b = address.GetAddressBytes();
        return !(b[0] is 0 or 10 or 127 || b[0] >= 224 || b[0] == 100 && b[1] is >= 64 and <= 127 ||
            b[0] == 169 && b[1] == 254 || b[0] == 172 && b[1] is >= 16 and <= 31 ||
            b[0] == 192 && (b[1] is 0 or 168 || b[1] == 88 && b[2] == 99) ||
            b[0] == 198 && (b[1] is 18 or 19 || b[1] == 51 && b[2] == 100) ||
            b[0] == 203 && b[1] == 0 && b[2] == 113);
    }
    private HttpClient CreateClient(Endpoint? proxy)
    {
        var handler = new SocketsHttpHandler { AllowAutoRedirect = false, UseProxy = proxy is not null,
            ConnectTimeout = TimeSpan.FromSeconds(6), MaxResponseHeadersLength = 16,
            Proxy = proxy is null ? null : new WebProxy(new Uri(proxy.CanonicalId), false),
            ConnectCallback = async (context, token) =>
            {
                var ips = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, token);
                var allowed = ips.Where(a => a.AddressFamily == AddressFamily.InterNetwork).ToArray();
                if (allowed.Length == 0 || allowed.Any(a => !_allowed(a))) throw new HttpRequestException("Address policy rejected connection.");
                var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
                try { await socket.ConnectAsync(new IPEndPoint(allowed[0], context.DnsEndPoint.Port), token); return new NetworkStream(socket, true); }
                catch { socket.Dispose(); throw; }
            }
        };
        return new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(20) };
    }
    private static void Validate(TestTarget target)
    {
        if (!target.Url.IsAbsoluteUri || target.Url.Scheme is not ("http" or "https") || target.Url.UserInfo.Length != 0 ||
            target.Url.Fragment.Length != 0 || target.ExpectedBody.Length is < 1 or > 8192) throw new ArgumentException("Invalid test target.");
    }
    private static async Task<bool> MatchesAsync(HttpClient client, TestTarget target, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(20));
        using var response = await client.GetAsync(target.Url, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
        if (response.StatusCode != HttpStatusCode.OK || response.Content.Headers.ContentLength > 8192) return false;
        await using var body = await response.Content.ReadAsStreamAsync(deadline.Token);
        var bytes = new byte[8193]; var used = 0;
        while (used < bytes.Length)
        {
            var count = await body.ReadAsync(bytes.AsMemory(used), deadline.Token);
            if (count == 0) break;
            used += count;
        }
        return used <= 8192 && new UTF8Encoding(false, true).GetString(bytes, 0, used) == target.ExpectedBody;
    }
    public async Task<bool> IsTargetHealthyAsync(TestTarget target, CancellationToken token = default)
    {
        Validate(target);
        using var client = CreateClient(null);
        try { return await MatchesAsync(client, target, token); }
        catch (Exception e) when (e is HttpRequestException or IOException or DecoderFallbackException or OperationCanceledException && !token.IsCancellationRequested) { return false; }
    }
    public async Task<CheckResult> CheckAsync(Endpoint endpoint, IReadOnlyList<TestTarget> healthyTargets, CancellationToken token = default)
    {
        if (healthyTargets.Count == 0) return new(endpoint, CheckStatus.Inconclusive, null, "No healthy targets");
        foreach (var target in healthyTargets) Validate(target);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(20));
        using var client = CreateClient(endpoint);
        var elapsed = Stopwatch.StartNew();
        try
        {
            foreach (var target in healthyTargets)
                if (await MatchesAsync(client, target, deadline.Token))
                    return new(endpoint, elapsed.ElapsedMilliseconds > 3000 ? CheckStatus.Slow : CheckStatus.Verified, elapsed.Elapsed.TotalMilliseconds, "Expected response received");
            return new(endpoint, CheckStatus.Failed, null, "Unexpected target response");
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { return new(endpoint, CheckStatus.Inconclusive, null, "Timeout"); }
        catch (Exception e) when (e is HttpRequestException or IOException or DecoderFallbackException) { return new(endpoint, CheckStatus.Failed, null, "Protocol or transport failure"); }
    }
}
