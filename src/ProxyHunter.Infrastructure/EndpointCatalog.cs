using Microsoft.Data.Sqlite;
using ProxyHunter.Core;

namespace ProxyHunter.Infrastructure;

/// <summary>A small, transactional SQLite catalog. Each operation owns its connection.</summary>
public sealed class EndpointCatalog
{
    private readonly string _connectionString;
    private readonly SemaphoreSlim _writer = new(1, 1);
    private const int SchemaVersion = 4;
    private readonly string _databasePath;

    public EndpointCatalog(string databasePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databasePath);
        _databasePath = Path.GetFullPath(databasePath);
        _connectionString = new SqliteConnectionStringBuilder { DataSource = _databasePath, Mode = SqliteOpenMode.ReadWriteCreate, Pooling = false, DefaultTimeout = 10 }.ToString();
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
            if (current <= 1)
            {
                // Back up existing v1 catalogs via SQLite's consistent online backup API.
                // New databases have no user data to preserve yet.
                if (current == 1)
                {
                    var backupPath = _databasePath + ".pre-v2-" + Guid.NewGuid().ToString("N") + ".bak";
                    await using var backup = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = backupPath, Mode = SqliteOpenMode.ReadWriteCreate, Pooling = false }.ToString());
                    await backup.OpenAsync(cancellationToken);
                    db.BackupDatabase(backup);
                }
                await using var tx = db.BeginTransaction();
                await using var migration = db.CreateCommand();
                migration.Transaction = tx;
                migration.CommandText = """
                    CREATE TABLE local_sources (
                        id TEXT PRIMARY KEY,
                        name TEXT NOT NULL,
                        path TEXT NOT NULL,
                        protocol INTEGER NOT NULL,
                        enabled INTEGER NOT NULL CHECK(enabled IN (0,1))
                    );
                    PRAGMA user_version=2;
                    """;
                await migration.ExecuteNonQueryAsync(cancellationToken);
                await tx.CommitAsync(cancellationToken);
            }
            if (current <= 2)
            {
                if (current != 0)
                {
                    var backupPath = _databasePath + ".pre-v3-" + Guid.NewGuid().ToString("N") + ".bak";
                    await using var backup = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = backupPath, Mode = SqliteOpenMode.ReadWriteCreate, Pooling = false }.ToString());
                    await backup.OpenAsync(cancellationToken);
                    db.BackupDatabase(backup);
                }
                await using var tx = db.BeginTransaction();
                await using var migration = db.CreateCommand();
                migration.Transaction = tx;
                migration.CommandText = """
                    CREATE TABLE remote_sources (
                      id TEXT PRIMARY KEY,
                      url TEXT NOT NULL,
                      protocol INTEGER NOT NULL,
                      UNIQUE(url, protocol)
                    );
                    PRAGMA user_version=3;
                    """;
                await migration.ExecuteNonQueryAsync(cancellationToken);
                await tx.CommitAsync(cancellationToken);
            }
            if (current <= 3)
            {
                if (current != 0)
                {
                    var backupPath = _databasePath + ".pre-v4-" + Guid.NewGuid().ToString("N") + ".bak";
                    await using var backup = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = backupPath, Mode = SqliteOpenMode.ReadWriteCreate, Pooling = false }.ToString());
                    await backup.OpenAsync(cancellationToken);
                    db.BackupDatabase(backup);
                }
                await using var tx = db.BeginTransaction();
                await using var migration = db.CreateCommand();
                migration.Transaction = tx;
                migration.CommandText = """
                    ALTER TABLE remote_sources ADD COLUMN last_attempt_at TEXT;
                    ALTER TABLE remote_sources ADD COLUMN last_success_at TEXT;
                    ALTER TABLE remote_sources ADD COLUMN valid_count INTEGER;
                    ALTER TABLE remote_sources ADD COLUMN inserted_count INTEGER;
                    ALTER TABLE remote_sources ADD COLUMN error_code TEXT;
                    PRAGMA user_version=4;
                    """;
                await migration.ExecuteNonQueryAsync(cancellationToken);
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

    public async Task SaveSourceAsync(LocalSource source, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (source.Id == Guid.Empty || string.IsNullOrWhiteSpace(source.Name) || source.Name.Length > 200 ||
            string.IsNullOrWhiteSpace(source.Path) || source.Path.Length > 4096 || !Path.IsPathFullyQualified(source.Path) ||
            !Enum.IsDefined(source.Protocol)) throw new ArgumentException("Invalid local source.", nameof(source));
        await _writer.WaitAsync(cancellationToken);
        try
        {
            await using var db = await OpenAsync(cancellationToken);
            await using var command = db.CreateCommand();
            command.CommandText = """
                INSERT INTO local_sources(id,name,path,protocol,enabled)
                SELECT $id,$name,$path,$protocol,$enabled WHERE EXISTS(SELECT 1 FROM local_sources WHERE id=$id) OR (SELECT COUNT(*) FROM local_sources) < 1000
                ON CONFLICT(id) DO UPDATE SET name=excluded.name,path=excluded.path,protocol=excluded.protocol,enabled=excluded.enabled
                """;
            command.Parameters.AddWithValue("$id", source.Id.ToString("D"));
            command.Parameters.AddWithValue("$name", source.Name.Trim());
            command.Parameters.AddWithValue("$path", source.Path);
            command.Parameters.AddWithValue("$protocol", (int)source.Protocol);
            command.Parameters.AddWithValue("$enabled", source.Enabled ? 1 : 0);
            if (await command.ExecuteNonQueryAsync(cancellationToken) == 0)
                throw new InvalidOperationException("The local source limit of 1000 has been reached.");
        }
        finally { _writer.Release(); }
    }

    public async Task<IReadOnlyList<LocalSource>> ReadSourcesAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await OpenAsync(cancellationToken);
        await using var command = db.CreateCommand();
        command.CommandText = "SELECT id,name,path,protocol,enabled FROM local_sources ORDER BY name,id LIMIT 1001";
        var sources = new List<LocalSource>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
            sources.Add(new LocalSource(Guid.Parse(reader.GetString(0)), reader.GetString(1), reader.GetString(2), (ProxyProtocol)reader.GetInt32(3), reader.GetInt32(4) != 0));
        if (sources.Count > 1000) throw new InvalidOperationException("Too many sources to display.");
        return sources;
    }

    public async Task DeleteSourceAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await _writer.WaitAsync(cancellationToken);
        try
        {
            await using var db = await OpenAsync(cancellationToken);
            await using var command = db.CreateCommand();
            command.CommandText = "DELETE FROM local_sources WHERE id=$id";
            command.Parameters.AddWithValue("$id", id.ToString("D"));
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
        finally { _writer.Release(); }
    }

    public async Task SaveRemoteSourceAsync(RemoteSource source, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (source.Id == Guid.Empty || !Enum.IsDefined(source.Protocol) ||
            !RemoteTextSource.TryValidateUrl(source.Url, allowQuery: false, out var uri))
            throw new ArgumentException("Saved sources require an HTTPS URL without credentials, query or fragment.", nameof(source));
        await _writer.WaitAsync(cancellationToken);
        try
        {
            await using var db = await OpenAsync(cancellationToken);
            await using var command = db.CreateCommand();
            command.CommandText = """
                INSERT INTO remote_sources(id,url,protocol)
                SELECT $id,$url,$protocol WHERE EXISTS(SELECT 1 FROM remote_sources WHERE id=$id)
                    OR (SELECT COUNT(*) FROM remote_sources) < 1000
                ON CONFLICT(id) DO UPDATE SET
                    last_attempt_at=CASE WHEN remote_sources.url=excluded.url AND remote_sources.protocol=excluded.protocol THEN remote_sources.last_attempt_at ELSE NULL END,
                    last_success_at=CASE WHEN remote_sources.url=excluded.url AND remote_sources.protocol=excluded.protocol THEN remote_sources.last_success_at ELSE NULL END,
                    valid_count=CASE WHEN remote_sources.url=excluded.url AND remote_sources.protocol=excluded.protocol THEN remote_sources.valid_count ELSE NULL END,
                    inserted_count=CASE WHEN remote_sources.url=excluded.url AND remote_sources.protocol=excluded.protocol THEN remote_sources.inserted_count ELSE NULL END,
                    error_code=CASE WHEN remote_sources.url=excluded.url AND remote_sources.protocol=excluded.protocol THEN remote_sources.error_code ELSE NULL END,
                    url=excluded.url,protocol=excluded.protocol
                """;
            command.Parameters.AddWithValue("$id", source.Id.ToString("D"));
            command.Parameters.AddWithValue("$url", uri!.AbsoluteUri);
            command.Parameters.AddWithValue("$protocol", (int)source.Protocol);
            if (await command.ExecuteNonQueryAsync(cancellationToken) == 0)
                throw new InvalidOperationException("The remote source limit of 1000 has been reached.");
        }
        finally { _writer.Release(); }
    }

    public async Task<IReadOnlyList<RemoteSource>> ReadRemoteSourcesAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await OpenAsync(cancellationToken);
        await using var command = db.CreateCommand();
        command.CommandText = "SELECT id,url,protocol FROM remote_sources ORDER BY url,protocol LIMIT 1001";
        var sources = new List<RemoteSource>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
            sources.Add(new RemoteSource(Guid.Parse(reader.GetString(0)), reader.GetString(1), (ProxyProtocol)reader.GetInt32(2)));
        if (sources.Count > 1000) throw new InvalidOperationException("Too many remote sources to display.");
        return sources;
    }

    public async Task DeleteRemoteSourceAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await _writer.WaitAsync(cancellationToken);
        try
        {
            await using var db = await OpenAsync(cancellationToken);
            await using var command = db.CreateCommand();
            command.CommandText = "DELETE FROM remote_sources WHERE id=$id";
            command.Parameters.AddWithValue("$id", id.ToString("D"));
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
        finally { _writer.Release(); }
    }

    public async Task RecordRemoteResultAsync(Guid id, DateTimeOffset attemptedAt, int? validCount, int? insertedCount, string? errorCode, CancellationToken cancellationToken = default)
    {
        if (id == Guid.Empty || (errorCode is not null && errorCode is not ("network" or "timeout" or "invalid-data" or "storage")))
            throw new ArgumentException("Invalid source result.");
        bool success = errorCode is null;
        if (success ? validCount is null or < 1 || insertedCount is null or < 0 || insertedCount > validCount : validCount is not null || insertedCount is not null)
            throw new ArgumentException("Invalid source counts.");
        await _writer.WaitAsync(cancellationToken);
        try
        {
            await using var db = await OpenAsync(cancellationToken);
            await using var command = db.CreateCommand();
            command.CommandText = """
                UPDATE remote_sources SET last_attempt_at=$time,
                    last_success_at=CASE WHEN $success=1 THEN $time ELSE last_success_at END,
                    valid_count=CASE WHEN $success=1 THEN $valid ELSE valid_count END,
                    inserted_count=CASE WHEN $success=1 THEN $inserted ELSE inserted_count END,
                    error_code=$error WHERE id=$id
                """;
            command.Parameters.AddWithValue("$id", id.ToString("D"));
            command.Parameters.AddWithValue("$time", attemptedAt.ToUniversalTime().ToString("O"));
            command.Parameters.AddWithValue("$success", success ? 1 : 0);
            command.Parameters.AddWithValue("$valid", (object?)validCount ?? DBNull.Value);
            command.Parameters.AddWithValue("$inserted", (object?)insertedCount ?? DBNull.Value);
            command.Parameters.AddWithValue("$error", (object?)errorCode ?? DBNull.Value);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
        finally { _writer.Release(); }
    }

    public async Task<RemoteSourceResult?> ReadRemoteResultAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var db = await OpenAsync(cancellationToken);
        await using var command = db.CreateCommand();
        command.CommandText = "SELECT last_attempt_at,last_success_at,valid_count,inserted_count,error_code FROM remote_sources WHERE id=$id";
        command.Parameters.AddWithValue("$id", id.ToString("D"));
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken)) return null;
        return new RemoteSourceResult(reader.IsDBNull(0) ? null : DateTimeOffset.Parse(reader.GetString(0)),
            reader.IsDBNull(1) ? null : DateTimeOffset.Parse(reader.GetString(1)),
            reader.IsDBNull(2) ? null : reader.GetInt32(2), reader.IsDBNull(3) ? null : reader.GetInt32(3),
            reader.IsDBNull(4) ? null : reader.GetString(4));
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

public sealed record LocalSource(Guid Id, string Name, string Path, ProxyProtocol Protocol, bool Enabled);

public sealed record RemoteSource(Guid Id, string Url, ProxyProtocol Protocol);

public sealed record RemoteSourceResult(DateTimeOffset? LastAttemptAt, DateTimeOffset? LastSuccessAt, int? ValidCount, int? InsertedCount, string? ErrorCode);
