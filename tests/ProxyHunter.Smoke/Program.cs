using ProxyHunter.Core;

var cases = new (string Input, ProxyProtocol? Hint, string? Expected)[] {
    ("http://Example.COM:8080", null, "http://example.com:8080"),
    ("socks5://[2001:db8::1]:1080", null, "socks5://[2001:db8::1]:1080"),
    ("пример.рф:80", ProxyProtocol.Http, "http://xn--e1afmkfd.xn--p1ai:80"),
    ("example.com:80", null, null), ("http://user:pass@example.com:80", null, null),
    ("http://example.com:0", null, null), ("http://example.com:65536", null, null),
    ("http://example.com:80/path", null, null), ("socks9://example.com:80", null, null),
    ("http://[fe80::1%1]:80", null, null), ("2001:db8::1:80", ProxyProtocol.Http, null),
    ("http://example.com:80\nfoo", null, null)
};
foreach (var test in cases)
{
    var ok = EndpointParser.TryParse(test.Input, test.Hint, out var endpoint);
    if (ok != (test.Expected is not null) || endpoint?.CanonicalId != test.Expected)
        throw new Exception($"Failed: {test.Input} => {endpoint?.CanonicalId ?? "rejected"}");
}
Console.WriteLine($"PASS: {cases.Length} parser cases");
