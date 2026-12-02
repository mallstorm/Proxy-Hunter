using System.Net;
using System.Net.Sockets;
using System.Text;
using ProxyHunter.Core;
using ProxyHunter.Engine;
internal static class ScannerTests
{
    public static async Task RunAsync()
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        foreach (var protocol in new[] { ProxyProtocol.Http, ProxyProtocol.Socks4, ProxyProtocol.Socks4a, ProxyProtocol.Socks5 })
        {
            var listener = new TcpListener(IPAddress.Loopback, 0); listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var server = Task.Run(async () =>
            {
                for (int attempt = 0; attempt < 2; attempt++)
                {
                using var socket = await listener.AcceptTcpClientAsync(deadline.Token);
                await using var stream = socket.GetStream();
                var first = new byte[1]; await stream.ReadExactlyAsync(first, deadline.Token);
                if (first[0] == 5)
                {
                    var count = new byte[1]; await stream.ReadExactlyAsync(count, deadline.Token);
                    var methods = new byte[count[0]]; await stream.ReadExactlyAsync(methods, deadline.Token);
                    await stream.WriteAsync(new byte[]{5,0}, deadline.Token);
                    var request = new byte[4]; await stream.ReadExactlyAsync(request, deadline.Token);
                    int length = request[3] switch { 1 => 4, 4 => 16, 3 => await ReadByte(stream,deadline.Token), _ => throw new Exception("Invalid SOCKS address") };
                    var tail = new byte[length+2]; await stream.ReadExactlyAsync(tail,deadline.Token);
                    await stream.WriteAsync(new byte[]{5,0,0,1,127,0,0,1,0,80},deadline.Token);
                }
                else if (first[0] == 4)
                {
                    var request = new byte[7]; await stream.ReadExactlyAsync(request,deadline.Token);
                    while (await ReadByte(stream,deadline.Token) != 0) { }
                    if (request[3] == 0 && request[4] == 0 && request[5] == 0 && request[6] != 0)
                        while (await ReadByte(stream,deadline.Token) != 0) { }
                    await stream.WriteAsync(new byte[]{0,90,0,80,127,0,0,1},deadline.Token);
                }
                var buf = new byte[8192]; int used = 0;
                if (first[0] == (byte)'G') buf[used++] = first[0];
                while (used < buf.Length)
                {
                    var count = await stream.ReadAsync(buf.AsMemory(used),deadline.Token); if(count==0) break; used+=count;
                    if (Encoding.ASCII.GetString(buf,0,used).Contains("\r\n\r\n")) break;
                }
                await stream.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 7\r\nConnection: close\r\n\r\nfixture"),deadline.Token);
                }
            });
            try
            {
                var checker = new ProxyChecker(IPAddress.IsLoopback);
                var endpoint = new Endpoint(protocol,"127.0.0.1",port);
                var result = await checker.CheckAsync(endpoint,[new TestTarget(new Uri("http://example.com/"),"fixture")],deadline.Token);
                if(result.Status is not (CheckStatus.Verified or CheckStatus.Slow)) throw new Exception($"{protocol} check failed: {result}");
                var wrong = await checker.CheckAsync(endpoint,[new TestTarget(new Uri("http://example.com/"),"different")],deadline.Token);
                if (wrong.Status != CheckStatus.Failed) throw new Exception("Fake 200 accepted.");
                if((await checker.CheckAsync(endpoint,[],deadline.Token)).Status != CheckStatus.Inconclusive) throw new Exception("Target outage damaged result");
                await server;
            }
            finally {listener.Stop();}
        }
        int saved = 0;
        var pipeline = new ScanPipeline(new ProxyChecker());
        await pipeline.RunAsync(Candidates(), [new TestTarget(new Uri("http://127.0.0.1/"), "expected")], (result, token) =>
        {
            if (result.Status != CheckStatus.Inconclusive || result.Score != null) throw new Exception("Target outage damaged score.");
            Interlocked.Increment(ref saved); return Task.CompletedTask;
        }, workers: 8, token: deadline.Token);
        if (saved != 1000) throw new Exception("Pipeline lost candidates.");
        try
        {
            await pipeline.RunAsync(Candidates(), [new TestTarget(new Uri("http://127.0.0.1/"), "expected")], (_, _) => throw new InvalidOperationException("sink fixture"), workers: 8, token: deadline.Token);
            throw new Exception("Sink failure ignored.");
        }
        catch (Exception e) when (e is InvalidOperationException or OperationCanceledException) { }
        Console.WriteLine("PASS: bounded pipeline, target outage, sink failure cancellation");
        Console.WriteLine("PASS: HTTP/SOCKS4/4a/5 real socket handshakes and expected HTTP traffic; no healthy targets => Inconclusive");
    }
    private static async IAsyncEnumerable<Endpoint> Candidates()
    {
        for (int i=0;i<1000;i++) { yield return new Endpoint(ProxyProtocol.Http,"example.com",8080); await Task.Yield(); }
    }
    private static async Task<byte> ReadByte(Stream stream,CancellationToken token) {var b=new byte[1];await stream.ReadExactlyAsync(b,token);return b[0];}
}
