namespace ProxyHunter.Core;
public enum CheckStatus { Verified, Slow, Failed, Inconclusive }
public sealed record TestTarget(Uri Url, string ExpectedBody);
public sealed record CheckResult(Endpoint Endpoint, CheckStatus Status, double? LatencyMs, string Reason)
{
    // A single failure must not make an endpoint permanently dead.
    public int? Score => Status switch { CheckStatus.Verified or CheckStatus.Slow => (int)Math.Clamp(100 - (LatencyMs ?? 0) / 100, 1, 100), CheckStatus.Failed => 0, _ => null };
    public string Anonymity => "Unknown";
}
