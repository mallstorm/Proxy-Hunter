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

var testDirectory = Path.Combine(Path.GetTempPath(), "proxy-hunter-tests-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(testDirectory);
try
{
    var path = Path.Combine(testDirectory, "catalog.db");
    var catalog = new ProxyHunter.Infrastructure.EndpointCatalog(path);
    await catalog.InitializeAsync();
    await catalog.InitializeAsync();
    var a = new Endpoint(ProxyProtocol.Http, "example.com", 80);
    var b = new Endpoint(ProxyProtocol.Socks5, "example.com", 1080);
    var inserted = await catalog.UpsertAsync([a, b, a]);
    if (inserted != (2, 1)) throw new Exception("Unexpected deduplication counts.");
    var page1 = await catalog.ReadPageAsync(0, 1);
    var page2 = await catalog.ReadPageAsync(page1[0].Id, 1);
    if (page1.Count != 1 || page2.Count != 1 || page1[0].Endpoint != a || page2[0].Endpoint != b) throw new Exception("Pagination failed.");
    var reopened = new ProxyHunter.Infrastructure.EndpointCatalog(path);
    await reopened.InitializeAsync();
    if ((await reopened.ReadPageAsync(0, 100)).Count != 2) throw new Exception("Persistence failed.");
    try { await catalog.UpsertAsync([new Endpoint(ProxyProtocol.Http, "other.example", 81), new Endpoint(ProxyProtocol.Http, "BAD HOST", 80)]); throw new Exception("Invalid input accepted."); }
    catch (ArgumentException) { }
    if ((await reopened.ReadPageAsync(0, 100)).Count != 2) throw new Exception("Transaction did not roll back.");
    using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
    try { await catalog.UpsertAsync([a], cancelled.Token); throw new Exception("Cancellation ignored."); }
    catch (OperationCanceledException) { }
    var source = new ProxyHunter.Infrastructure.LocalSource(Guid.NewGuid(), "Fixture", Path.Combine(testDirectory, "source.txt"), ProxyProtocol.Socks5, true);
    await catalog.SaveSourceAsync(source);
    if ((await reopened.ReadSourcesAsync()).Single() != source) throw new Exception("Source persistence failed.");
    await catalog.SaveSourceAsync(source with { Name = "Updated", Enabled = false });
    var updated = (await reopened.ReadSourcesAsync()).Single();
    if (updated.Name != "Updated" || updated.Enabled) throw new Exception("Source update failed.");
    await catalog.DeleteSourceAsync(source.Id);
    if ((await reopened.ReadSourcesAsync()).Count != 0) throw new Exception("Source deletion failed.");
    var legacyPath = Path.Combine(testDirectory, "v1.db");
    await using (var db = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={legacyPath};Pooling=False"))
    {
        await db.OpenAsync();
        await using var cmd = db.CreateCommand();
        cmd.CommandText = "CREATE TABLE endpoints(id INTEGER PRIMARY KEY, canonical_id TEXT NOT NULL UNIQUE, protocol INTEGER NOT NULL, host TEXT NOT NULL, port INTEGER NOT NULL, discovered_at TEXT NOT NULL, last_seen_at TEXT NOT NULL); INSERT INTO endpoints VALUES(1,'http://legacy.example:80',0,'legacy.example',80,'old','old'); PRAGMA user_version=1;";
        await cmd.ExecuteNonQueryAsync();
    }
    var migrated = new ProxyHunter.Infrastructure.EndpointCatalog(legacyPath);
    await migrated.InitializeAsync();
    if ((await migrated.ReadPageAsync(0, 10)).Single().Endpoint.Host != "legacy.example") throw new Exception("Migration lost data.");
    var backups = Directory.GetFiles(testDirectory, "v1.db.pre-v2-*.bak");
    if (backups.Length != 1) throw new Exception("Migration backup missing.");
    await using (var backup = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={backups[0]};Mode=ReadOnly;Pooling=False"))
    {
        await backup.OpenAsync();
        await using var cmd = backup.CreateCommand(); cmd.CommandText = "PRAGMA user_version";
        if (Convert.ToInt32(await cmd.ExecuteScalarAsync()) != 1) throw new Exception("Backup version mismatch.");
    }
    Console.WriteLine("PASS: local source CRUD, v1 migration, pre-migration backup");
    var big = new ProxyHunter.Infrastructure.EndpointCatalog(Path.Combine(testDirectory, "large.db"));
    await big.InitializeAsync();
    var count = await big.UpsertAsync(Enumerable.Range(0, 100_000).Select(i => new Endpoint(ProxyProtocol.Http, $"host-{i}.example", 8080)));
    if (count.Inserted != 100_000) throw new Exception("Large import failed.");
    long cursor = 0; int total = 0;
    while (true)
    {
        var page = await big.ReadPageAsync(cursor, 500);
        if (page.Count == 0) break;
        total += page.Count; cursor = page[^1].Id;
    }
    if (total != 100_000) throw new Exception("Large pagination failed.");
    Console.WriteLine("PASS: SQLite initialization, deduplication, pagination, persistence, rollback, cancellation and 100,000-row catalog");
}
finally { Directory.Delete(testDirectory, true); }
