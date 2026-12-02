using System.Security.Authentication;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using ProxyHunter.Core;
using ProxyHunter.Infrastructure;

internal static class RemoteTlsTests
{
    public static async Task RunAsync()
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=source.test", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var san = new SubjectAlternativeNameBuilder(); san.AddDnsName("source.test");
        request.CertificateExtensions.Add(san.Build());
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyCertSign, true));
        using var generated = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddHours(1));
        using var cert = X509CertificateLoader.LoadPkcs12(generated.Export(X509ContentType.Pfx), null, X509KeyStorageFlags.Exportable);
        await TestFetch(cert, "source.test", true, false);
        await TestFetch(cert, "wrong.test", false, false);
        await TestFetch(cert, "source.test", false, true);
        await TestCancellation(cert);
        try
        {
            await RemoteTextSource.ConnectResolvedAsync([IPAddress.Parse("8.8.8.8"), IPAddress.Loopback], 443, RemoteTextSource.IsPublicIPv4, CancellationToken.None);
            throw new Exception("Mixed DNS answer accepted.");
        }
        catch (HttpRequestException) { }
        Console.WriteLine("PASS: local HTTPS transfer, TLS hostname, untrusted certificate mixed DNS rejection and body cancellation");
    }

    private static async Task TestCancellation(X509Certificate2 certificate)
    {
        var listener = new TcpListener(IPAddress.Loopback, 0); listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        using var safety = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        using var cancel = new CancellationTokenSource();
        var headersSent = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var server = Task.Run(async () =>
        {
            try
            {
                using var socket = await listener.AcceptTcpClientAsync(safety.Token);
                await using var tls = new SslStream(socket.GetStream());
                await tls.AuthenticateAsServerAsync(new SslServerAuthenticationOptions { ServerCertificate = certificate }, safety.Token);
                var buf = new byte[4096]; _ = await tls.ReadAsync(buf, safety.Token);
                await tls.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 100\r\n\r\n"), safety.Token);
                headersSent.TrySetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, cancel.Token);
            }
            catch (OperationCanceledException) { }
        });
        try
        {
            var handler = new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false,
                ConnectCallback = (_, token) => RemoteTextSource.ConnectResolvedAsync([IPAddress.Loopback], port, IPAddress.IsLoopback, token) };
            handler.SslOptions.CertificateChainPolicy = new X509ChainPolicy { TrustMode = X509ChainTrustMode.CustomRootTrust, RevocationMode = X509RevocationMode.NoCheck };
            handler.SslOptions.CertificateChainPolicy.CustomTrustStore.Add(certificate);
            using var source = new RemoteTextSource(handler);
            var fetch = source.FetchAsync("https://source.test/list", ProxyProtocol.Http, cancel.Token);
            await headersSent.Task.WaitAsync(safety.Token);
            cancel.Cancel();
            try { await fetch; throw new Exception("Body cancellation was ignored."); }
            catch (OperationCanceledException) { }
        }
        finally { cancel.Cancel(); listener.Stop(); await server; }
    }

    private static async Task TestFetch(X509Certificate2 certificate, string host, bool expectSuccess, bool untrusted)
    {
        var listener = new TcpListener(IPAddress.Loopback, 0); listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var server = Task.Run(async () =>
        {
            try
            {
                using var socket = await listener.AcceptTcpClientAsync(timeout.Token);
                await using var tls = new SslStream(socket.GetStream());
                await tls.AuthenticateAsServerAsync(new SslServerAuthenticationOptions { ServerCertificate = certificate }, timeout.Token);
                var buf = new byte[4096]; var used = 0;
                while (used < buf.Length)
                {
                    var count = await tls.ReadAsync(buf.AsMemory(used), timeout.Token);
                    if (count == 0) return;
                    used += count;
                    if (Encoding.ASCII.GetString(buf, 0, used).Contains("\r\n\r\n", StringComparison.Ordinal)) break;
                }
                var payload = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 15\r\nConnection: close\r\n\r\nexample.com:80\n");
                await tls.WriteAsync(payload, timeout.Token);
            }
            catch (Exception e) when (e is IOException or AuthenticationException or OperationCanceledException) { }
        });
        try
        {
            var handler = new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false,
                ConnectCallback = (_, token) => RemoteTextSource.ConnectResolvedAsync([IPAddress.Loopback], port, a => IPAddress.IsLoopback(a), token) };
            if (!untrusted)
            {
                handler.SslOptions.CertificateChainPolicy = new X509ChainPolicy { TrustMode = X509ChainTrustMode.CustomRootTrust, RevocationMode = X509RevocationMode.NoCheck };
                handler.SslOptions.CertificateChainPolicy.CustomTrustStore.Add(certificate);
            }
            using var source = new RemoteTextSource(handler);
            try
            {
                var result = await source.FetchAsync($"https://{host}/list", ProxyProtocol.Http, timeout.Token);
                if (!expectSuccess || result.Entries.Count != 1) throw new Exception("Unexpected TLS success/result.");
            }
            catch (HttpRequestException) when (!expectSuccess) { }
        }
        finally { listener.Stop(); await server; }
    }
}
