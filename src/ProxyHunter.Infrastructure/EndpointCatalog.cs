using Microsoft.Data.Sqlite;
using ProxyHunter.Core;

namespace ProxyHunter.Infrastructure;

/// <summary>A small, transactional SQLite catalog. Each operation owns its connection.</summary>
public sealed class EndpointCatalog
{
    private readonly string _connectionString;
    private readonly SemaphoreSlim _writer = new(1, 1);
    private const int SchemaVersion = 1;

    public EndpointCatalog(string databasePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databasePath);
        _connectionString = new SqliteConnectionStringBuilder { DataSource = databasePath, Mode = SqliteOpenMode.ReadWriteCreate, Pooling = false, DefaultTimeout = 10 }.ToString();
    }

    private async Task<SqliteConnection> OpenAsync(CancellationToken cancellationToken)
    {
        var connection = new SqliteConnection(_connectionString);
        try
        {
            await connection.OpenAsync(cancellationToken);
            await using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA foreign_keys=ON; PRAGMA busy_timeout=10000;";
            await command.ExecuteNonQueryAsync(cancellationToken);
            return connection;
        }
        catch { await connection.DisposeAsync(); throw; }
    }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await _writer.WaitAsync(cancellationToken);
        try
        {
            await using var db = await OpenAsync(cancellationToken);
            await using var version = db.CreateCommand();
            version.CommandText = "PRAGMA user_version";
            var current = Convert.ToInt32(await version.ExecuteScalarAsync(cancellationToken));
            if (current > SchemaVersion) throw new InvalidOperationException("The catalog was created by a newer version.");
            if (current == 0)
            {
                await using var tx = db.BeginTransaction();
                await using var create = db.CreateCommand();
                create.Transaction = tx;
                create.CommandText = """
                    CREATE TABLE endpoints (
                      id INTEGER PRIMARY KEY,
                      canonical_id TEXT NOT NULL UNIQUE,
                      protocol INTEGER NOT NULL,
                      host TEXT NOT NULL,
                      port INTEGER NOT NULL CHECK(port BETWEEN 1 AND 65535),
                      discovered_at TEXT NOT NULL,
                      last_seen_at TEXT NOT NULL
                    );
                    CREATE INDEX endpoints_protocol_id ON endpoints(protocol, id);
                    PRAGMA user_version=1;
                    """;
                await create.ExecuteNonQueryAsync(cancellationToken);
                await tx.CommitAsync(cancellationToken);
            }
            await using var wal = db.CreateCommand();
            wal.CommandText = "PRAGMA journal_mode=WAL";
            await wal.ExecuteScalarAsync(cancellationToken);
        }
        finally { _writer.Release(); }
    }

    public async Task<(int Inserted, int Existing)> UpsertAsync(IEnumerable<Endpoint> endpoints, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        await _writer.WaitAsync(cancellationToken);
        try
        {
            await using var db = await OpenAsync(cancellationToken);
            await using var tx = db.BeginTransaction();
            await using var command = db.CreateCommand();
            command.Transaction = tx;
            command.CommandText = "INSERT INTO endpoints(canonical_id,protocol,host,port,discovered_at,last_seen_at) VALUES($id,$protocol,$host,$port,$now,$now) ON CONFLICT(canonical_id) DO NOTHING";
            var id = command.Parameters.Add("$id", SqliteType.Text);
            var protocol = command.Parameters.Add("$protocol", SqliteType.Integer);
            var host = command.Parameters.Add("$host", SqliteType.Text);
            var port = command.Parameters.Add("$port", SqliteType.Integer);
            command.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("O"));
            var inserted = 0; var existing = 0;
            foreach (var endpoint in endpoints)
            {
                cancellationToken.ThrowIfCancellationRequested();
                // Do not allow callers to bypass the canonical parser or persist credentials.
                if (!EndpointParser.TryParse(endpoint.CanonicalId, null, out var parsed) || parsed != endpoint)
                    throw new ArgumentException("Endpoint is not canonical.", nameof(endpoints));
                id.Value = endpoint.CanonicalId; protocol.Value = (int)endpoint.Protocol;
                host.Value = endpoint.Host; port.Value = endpoint.Port;
                if (await command.ExecuteNonQueryAsync(cancellationToken) == 1) inserted++; else existing++;
            }
            await tx.CommitAsync(cancellationToken);
            return (inserted, existing);
        }
        finally { _writer.Release(); }
    }

    public async Task<IReadOnlyList<CatalogEntry>> ReadPageAsync(long afterId, int limit, CancellationToken cancellationToken = default)
    {
        if (afterId < 0 || limit is < 1 or > 500) throw new ArgumentOutOfRangeException(nameof(limit));
        await using var db = await OpenAsync(cancellationToken);
        await using var command = db.CreateCommand();
        command.CommandText = "SELECT id,protocol,host,port FROM endpoints WHERE id > $after ORDER BY id LIMIT $limit";
        command.Parameters.AddWithValue("$after", afterId); command.Parameters.AddWithValue("$limit", limit);
        var result = new List<CatalogEntry>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
            result.Add(new CatalogEntry(reader.GetInt64(0), new Endpoint((ProxyProtocol)reader.GetInt32(1), reader.GetString(2), reader.GetInt32(3))));
        return result;
    }
}

public sealed record CatalogEntry(long Id, Endpoint Endpoint)
{
    public ProxyProtocol Protocol => Endpoint.Protocol;
    public string Address => Endpoint.Address;
}
