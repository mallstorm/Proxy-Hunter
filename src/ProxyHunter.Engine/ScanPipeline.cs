using System.Threading.Channels;
using ProxyHunter.Core;
namespace ProxyHunter.Engine;
public sealed class ScanPipeline(ProxyChecker checker)
{
    public async Task RunAsync(IAsyncEnumerable<Endpoint> candidates, IReadOnlyList<TestTarget> targets, Func<CheckResult,CancellationToken,Task> save, int workers = 8, CancellationToken token = default)
    {
        if (workers is < 1 or > 48 || targets.Count is < 1 or > 8) throw new ArgumentOutOfRangeException(nameof(workers));
        var healthy = new List<TestTarget>();
        foreach (var target in targets) if (await checker.IsTargetHealthyAsync(target, token)) healthy.Add(target);
        var channel = Channel.CreateBounded<Endpoint>(new BoundedChannelOptions(256) { FullMode = BoundedChannelFullMode.Wait, SingleWriter = true });
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(token);
        var producer = Task.Run(async () =>
        {
            try { await foreach (var endpoint in candidates.WithCancellation(stop.Token)) await channel.Writer.WriteAsync(endpoint, stop.Token); channel.Writer.TryComplete(); }
            catch (Exception e) { channel.Writer.TryComplete(e); stop.Cancel(); throw; }
        }, CancellationToken.None);
        var hostLimits = Enumerable.Range(0, 64).Select(_ => new SemaphoreSlim(2, 2)).ToArray();
        async Task Consume()
        {
            try
            {
                await foreach (var endpoint in channel.Reader.ReadAllAsync(stop.Token))
                {
                    var hostLimit = hostLimits[(StringComparer.OrdinalIgnoreCase.GetHashCode(endpoint.Host) & int.MaxValue) % hostLimits.Length];
                    await hostLimit.WaitAsync(stop.Token);
                    try { await save(await checker.CheckAsync(endpoint, healthy, stop.Token), stop.Token); }
                    finally { hostLimit.Release(); }
                }
            }
            catch { stop.Cancel(); throw; }
        }
        try { await Task.WhenAll(Enumerable.Range(0, workers).Select(_ => Consume()).Append(producer)); }
        finally { foreach (var limit in hostLimits) limit.Dispose(); }
    }
}
