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
    var remoteEntry = new ProxyHunter.Infrastructure.RemoteSource(Guid.NewGuid(), "https://source.example/list.txt", ProxyProtocol.Http);
    await catalog.SaveRemoteSourceAsync(remoteEntry);
    if ((await reopened.ReadRemoteSourcesAsync()).Single() != remoteEntry) throw new Exception("Remote source persistence failed.");
    await catalog.SaveRemoteSourceAsync(remoteEntry with { Protocol = ProxyProtocol.Socks5 });
    if ((await reopened.ReadRemoteSourcesAsync()).Single().Protocol != ProxyProtocol.Socks5) throw new Exception("Remote source update failed.");
    try { await catalog.SaveRemoteSourceAsync(new(Guid.NewGuid(), "https://source.example/list?token=secret", ProxyProtocol.Http)); throw new Exception("Secret-bearing query accepted."); }
    catch (ArgumentException) { }
    try { await catalog.SaveRemoteSourceAsync(new(Guid.NewGuid(), "https://source.example/list.txt", ProxyProtocol.Socks5)); throw new Exception("Duplicate source accepted."); }
    catch (Microsoft.Data.Sqlite.SqliteException) { }
    var firstAttempt = new DateTimeOffset(2026, 1, 1, 10, 0, 0, TimeSpan.Zero);
    await catalog.RecordRemoteResultAsync(remoteEntry.Id, firstAttempt, 3, 2, null);
    var firstResult = await reopened.ReadRemoteResultAsync(remoteEntry.Id);
    if (firstResult is null || firstResult.LastSuccessAt != firstAttempt || firstResult.ValidCount != 3 || firstResult.InsertedCount != 2) throw new Exception("Source success tracking failed.");
    var secondAttempt = firstAttempt.AddMinutes(1);
    await catalog.RecordRemoteResultAsync(remoteEntry.Id, secondAttempt, null, null, "network");
    var failure = await reopened.ReadRemoteResultAsync(remoteEntry.Id);
    if (failure is null || failure.LastAttemptAt != secondAttempt || failure.LastSuccessAt != firstAttempt || failure.ValidCount != 3 || failure.ErrorCode != "network") throw new Exception("Source failure tracking failed.");
    try { await catalog.RecordRemoteResultAsync(remoteEntry.Id, secondAttempt, 1, 2, null); throw new Exception("Invalid result accepted."); }
    catch (ArgumentException) { }
    try { await catalog.RecordRemoteResultAsync(remoteEntry.Id, secondAttempt, null, null, "secret"); throw new Exception("Unrecognized error accepted."); }
    catch (ArgumentException) { }
    await catalog.SaveRemoteSourceAsync(remoteEntry with { Protocol = ProxyProtocol.Http });
    var changedResult = await reopened.ReadRemoteResultAsync(remoteEntry.Id);
    if (changedResult is null || changedResult.LastAttemptAt is not null || changedResult.LastSuccessAt is not null || changedResult.ErrorCode is not null) throw new Exception("Changing source retained stale statistics.");
    await catalog.DeleteRemoteSourceAsync(remoteEntry.Id);
    if ((await reopened.ReadRemoteSourcesAsync()).Count != 0) throw new Exception("Remote source deletion failed.");
    var v2Path = Path.Combine(testDirectory, "v2.db");
    var v2Catalog = new ProxyHunter.Infrastructure.EndpointCatalog(v2Path);
    await v2Catalog.InitializeAsync();
    await v2Catalog.UpsertAsync([a]);
    await using (var db = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={v2Path};Pooling=False"))
    {
        await db.OpenAsync();
        await using var cmd = db.CreateCommand(); cmd.CommandText = "DROP TABLE remote_sources; PRAGMA user_version=2;";
        await cmd.ExecuteNonQueryAsync();
    }
    await v2Catalog.InitializeAsync();
    if ((await v2Catalog.ReadPageAsync(0, 10)).Single().Endpoint != a || Directory.GetFiles(testDirectory, "v2.db.pre-v3-*.bak").Length != 1)
        throw new Exception("v2 migration or backup failed.");
    Console.WriteLine("PASS: remote source CRUD, duplicate/query rejection, v2 migration and backup");
    var v3Path = Path.Combine(testDirectory, "v3.db");
    var v3Catalog = new ProxyHunter.Infrastructure.EndpointCatalog(v3Path);
    await v3Catalog.InitializeAsync();
    await v3Catalog.SaveRemoteSourceAsync(remoteEntry);
    await using (var db = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={v3Path};Pooling=False"))
    {
        await db.OpenAsync();
        await using var cmd = db.CreateCommand();
        cmd.CommandText = "ALTER TABLE remote_sources DROP COLUMN last_attempt_at; ALTER TABLE remote_sources DROP COLUMN last_success_at; ALTER TABLE remote_sources DROP COLUMN valid_count; ALTER TABLE remote_sources DROP COLUMN inserted_count; ALTER TABLE remote_sources DROP COLUMN error_code; PRAGMA user_version=3;";
        await cmd.ExecuteNonQueryAsync();
    }
    await v3Catalog.InitializeAsync();
    if ((await v3Catalog.ReadRemoteSourcesAsync()).Count != 1 || Directory.GetFiles(testDirectory, "v3.db.pre-v4-*.bak").Length != 1) throw new Exception("v3 migration or backup failed.");
    Console.WriteLine("PASS: source result tracking, v3 migration and backup");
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

var addressCases = new (string Address, bool Allowed)[] {
    ("8.8.8.8", true), ("1.1.1.1", true), ("127.0.0.1", false), ("10.1.2.3", false),
    ("172.16.0.1", false), ("192.168.1.1", false), ("169.254.169.254", false),
    ("100.64.0.1", false), ("192.0.2.1", false), ("198.18.0.1", false),
    ("198.51.100.1", false), ("203.0.113.1", false), ("224.0.0.1", false),
    ("::1", false), ("::ffff:127.0.0.1", false)
};
foreach (var test in addressCases)
    if (ProxyHunter.Infrastructure.RemoteTextSource.IsPublicIPv4(System.Net.IPAddress.Parse(test.Address)) != test.Allowed)
        throw new Exception($"Address policy failed: {test.Address}");
using (var remote = new ProxyHunter.Infrastructure.RemoteTextSource())
{
    foreach (var url in new[] { "http://example.com/a", "https://user:password@example.com/a", "https://example.com:444/a", "https://example.com/#fragment" })
    {
        try { await remote.FetchAsync(url, ProxyProtocol.Http); throw new Exception("Unsafe URL accepted."); }
        catch (ArgumentException) { }
    }
}
Console.WriteLine("PASS: public IPv4 policy and HTTPS URL restrictions");

using (var source = new ProxyHunter.Infrastructure.RemoteTextSource(new FixtureHandler(() => new System.Net.Http.HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new System.Net.Http.StringContent("example.com:80\nexample.com:80\ninvalid\n") })))
{
    var result = await source.FetchAsync("https://source.example/list", ProxyProtocol.Http);
    if (result.Entries.Count != 1 || result.Duplicates != 1 || result.Invalid != 1) throw new Exception("Remote TXT parsing failed.");
}
using (var source = new ProxyHunter.Infrastructure.RemoteTextSource(new FixtureHandler(() => new System.Net.Http.HttpResponseMessage(System.Net.HttpStatusCode.Found))))
{
    try { await source.FetchAsync("https://source.example/list", ProxyProtocol.Http); throw new Exception("Redirect accepted."); }
    catch (System.Net.Http.HttpRequestException) { }
}
using (var source = new ProxyHunter.Infrastructure.RemoteTextSource(new FixtureHandler(() => new System.Net.Http.HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new System.Net.Http.ByteArrayContent(new byte[4 * 1024 * 1024 + 1]) })))
{
    try { await source.FetchAsync("https://source.example/list", ProxyProtocol.Http); throw new Exception("Oversized response accepted."); }
    catch (InvalidDataException) { }
}
using (var source = new ProxyHunter.Infrastructure.RemoteTextSource(new FixtureHandler(() => new System.Net.Http.HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new System.Net.Http.StringContent("not a list") })))
{
    try { await source.FetchAsync("https://source.example/list", ProxyProtocol.Http); throw new Exception("Invalid response accepted."); }
    catch (InvalidDataException) { }
}
Console.WriteLine("PASS: remote TXT parsing, redirect rejection, size and empty-list checks (fixture handler)");

var leasePath = Path.Combine(Path.GetTempPath(), "proxy-hunter-lease-" + Guid.NewGuid().ToString("N"));
try
{
    using (var lease = new ProxyHunter.Infrastructure.ProfileLease(leasePath))
    {
        try { using var second = new ProxyHunter.Infrastructure.ProfileLease(leasePath); throw new Exception("Duplicate profile ownership allowed."); }
        catch (IOException) { }
    }
    using var reopenedLease = new ProxyHunter.Infrastructure.ProfileLease(leasePath);
}
finally { Directory.Delete(leasePath, true); }
Console.WriteLine("PASS: profile lease exclusion and release");
await RemoteTlsTests.RunAsync();
await ScannerTests.RunAsync();

sealed class FixtureHandler(Func<System.Net.Http.HttpResponseMessage> response) : System.Net.Http.HttpMessageHandler
{
    protected override Task<System.Net.Http.HttpResponseMessage> SendAsync(System.Net.Http.HttpRequestMessage request, CancellationToken cancellationToken)
        => Task.FromResult(response());
}
