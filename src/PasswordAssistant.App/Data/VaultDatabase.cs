using Microsoft.Data.Sqlite;

namespace PasswordAssistant.App.Data;

public sealed record VaultHeader(byte[] Salt, long OpsLimit, int MemLimit, byte[] WrapNonce, byte[] WrappedKey);

public sealed record EncryptedCredentialRow(
    Guid Id,
    int Version,
    byte[] MetadataNonce,
    byte[] MetadataCiphertext,
    byte[] SecretNonce,
    byte[] SecretCiphertext,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? LastUsedAt);

public sealed record EncryptedSettingRow(string Key, int Version, byte[] Nonce, byte[] Ciphertext);

public sealed class VaultDatabase(string databasePath)
{
    public string DatabasePath { get; } = Path.GetFullPath(databasePath);

    private string ConnectionString => new SqliteConnectionStringBuilder
    {
        DataSource = DatabasePath,
        Mode = SqliteOpenMode.ReadWriteCreate,
        Cache = SqliteCacheMode.Private,
        Pooling = false
    }.ToString();

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(DatabasePath)!);
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            PRAGMA journal_mode = WAL;
            PRAGMA synchronous = FULL;
            PRAGMA foreign_keys = ON;
            CREATE TABLE IF NOT EXISTS vault_header (
                id INTEGER PRIMARY KEY CHECK (id = 1),
                format_version INTEGER NOT NULL,
                kdf_salt BLOB NOT NULL,
                kdf_ops_limit INTEGER NOT NULL,
                kdf_mem_limit INTEGER NOT NULL,
                wrap_nonce BLOB NOT NULL,
                wrapped_key BLOB NOT NULL
            );
            CREATE TABLE IF NOT EXISTS credentials (
                id TEXT PRIMARY KEY,
                version INTEGER NOT NULL,
                metadata_nonce BLOB NOT NULL,
                metadata_ciphertext BLOB NOT NULL,
                secret_nonce BLOB NOT NULL,
                secret_ciphertext BLOB NOT NULL,
                created_at TEXT NOT NULL,
                updated_at TEXT NOT NULL,
                last_used_at TEXT NULL
            );
            CREATE TABLE IF NOT EXISTS encrypted_settings (
                key TEXT PRIMARY KEY,
                version INTEGER NOT NULL,
                nonce BLOB NOT NULL,
                ciphertext BLOB NOT NULL
            );
            """;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<bool> HasHeaderAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT EXISTS(SELECT 1 FROM vault_header WHERE id = 1);";
        return Convert.ToInt64(await command.ExecuteScalarAsync(cancellationToken)) == 1;
    }

    public async Task<VaultHeader?> ReadHeaderAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT kdf_salt, kdf_ops_limit, kdf_mem_limit, wrap_nonce, wrapped_key FROM vault_header WHERE id = 1;";
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return null;
        }

        return new VaultHeader(
            (byte[])reader[0],
            reader.GetInt64(1),
            reader.GetInt32(2),
            (byte[])reader[3],
            (byte[])reader[4]);
    }

    public async Task WriteHeaderAsync(VaultHeader header, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO vault_header(id, format_version, kdf_salt, kdf_ops_limit, kdf_mem_limit, wrap_nonce, wrapped_key)
            VALUES(1, 1, $salt, $ops, $mem, $nonce, $key)
            ON CONFLICT(id) DO UPDATE SET
                format_version = excluded.format_version,
                kdf_salt = excluded.kdf_salt,
                kdf_ops_limit = excluded.kdf_ops_limit,
                kdf_mem_limit = excluded.kdf_mem_limit,
                wrap_nonce = excluded.wrap_nonce,
                wrapped_key = excluded.wrapped_key;
            """;
        command.Parameters.AddWithValue("$salt", header.Salt);
        command.Parameters.AddWithValue("$ops", header.OpsLimit);
        command.Parameters.AddWithValue("$mem", header.MemLimit);
        command.Parameters.AddWithValue("$nonce", header.WrapNonce);
        command.Parameters.AddWithValue("$key", header.WrappedKey);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<EncryptedCredentialRow>> ReadCredentialsAsync(CancellationToken cancellationToken = default)
    {
        var rows = new List<EncryptedCredentialRow>();
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT id, version, metadata_nonce, metadata_ciphertext, secret_nonce, secret_ciphertext, created_at, updated_at, last_used_at FROM credentials;";
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            rows.Add(new EncryptedCredentialRow(
                Guid.Parse(reader.GetString(0)),
                reader.GetInt32(1),
                (byte[])reader[2],
                (byte[])reader[3],
                (byte[])reader[4],
                (byte[])reader[5],
                DateTimeOffset.Parse(reader.GetString(6)),
                DateTimeOffset.Parse(reader.GetString(7)),
                reader.IsDBNull(8) ? null : DateTimeOffset.Parse(reader.GetString(8))));
        }

        return rows;
    }

    public async Task UpsertCredentialAsync(EncryptedCredentialRow row, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO credentials(id, version, metadata_nonce, metadata_ciphertext, secret_nonce, secret_ciphertext, created_at, updated_at, last_used_at)
            VALUES($id, $version, $mn, $mc, $sn, $sc, $created, $updated, $used)
            ON CONFLICT(id) DO UPDATE SET
                version = excluded.version,
                metadata_nonce = excluded.metadata_nonce,
                metadata_ciphertext = excluded.metadata_ciphertext,
                secret_nonce = excluded.secret_nonce,
                secret_ciphertext = excluded.secret_ciphertext,
                updated_at = excluded.updated_at,
                last_used_at = excluded.last_used_at;
            """;
        command.Parameters.AddWithValue("$id", row.Id.ToString("D"));
        command.Parameters.AddWithValue("$version", row.Version);
        command.Parameters.AddWithValue("$mn", row.MetadataNonce);
        command.Parameters.AddWithValue("$mc", row.MetadataCiphertext);
        command.Parameters.AddWithValue("$sn", row.SecretNonce);
        command.Parameters.AddWithValue("$sc", row.SecretCiphertext);
        command.Parameters.AddWithValue("$created", row.CreatedAt.ToString("O"));
        command.Parameters.AddWithValue("$updated", row.UpdatedAt.ToString("O"));
        command.Parameters.AddWithValue("$used", row.LastUsedAt?.ToString("O") ?? (object)DBNull.Value);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task DeleteCredentialAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM credentials WHERE id = $id;";
        command.Parameters.AddWithValue("$id", id.ToString("D"));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task UpdateLastUsedAsync(Guid id, DateTimeOffset value, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "UPDATE credentials SET last_used_at = $used WHERE id = $id;";
        command.Parameters.AddWithValue("$id", id.ToString("D"));
        command.Parameters.AddWithValue("$used", value.ToString("O"));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<EncryptedSettingRow?> ReadSettingAsync(string key, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT version, nonce, ciphertext FROM encrypted_settings WHERE key = $key;";
        command.Parameters.AddWithValue("$key", key);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new EncryptedSettingRow(key, reader.GetInt32(0), (byte[])reader[1], (byte[])reader[2])
            : null;
    }

    public async Task UpsertSettingAsync(EncryptedSettingRow row, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO encrypted_settings(key, version, nonce, ciphertext)
            VALUES($key, $version, $nonce, $ciphertext)
            ON CONFLICT(key) DO UPDATE SET version = excluded.version, nonce = excluded.nonce, ciphertext = excluded.ciphertext;
            """;
        command.Parameters.AddWithValue("$key", row.Key);
        command.Parameters.AddWithValue("$version", row.Version);
        command.Parameters.AddWithValue("$nonce", row.Nonce);
        command.Parameters.AddWithValue("$ciphertext", row.Ciphertext);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task BackupToAsync(string destinationPath, CancellationToken cancellationToken = default)
    {
        var fullDestination = Path.GetFullPath(destinationPath);
        Directory.CreateDirectory(Path.GetDirectoryName(fullDestination)!);
        var temporaryDestination = fullDestination + $".writing-{Guid.NewGuid():N}";
        var destinationConnectionString = new SqliteConnectionStringBuilder
        {
            DataSource = temporaryDestination,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = false
        }.ToString();
        try
        {
            await using (var source = await OpenAsync(cancellationToken))
            await using (var destination = new SqliteConnection(destinationConnectionString))
            {
                await destination.OpenAsync(cancellationToken);
                source.BackupDatabase(destination);
            }

            DeleteSidecar(fullDestination + "-wal");
            DeleteSidecar(fullDestination + "-shm");
            File.Move(temporaryDestination, fullDestination, true);
        }
        finally
        {
            DeleteSidecar(temporaryDestination);
            DeleteSidecar(temporaryDestination + "-wal");
            DeleteSidecar(temporaryDestination + "-shm");
        }
    }

    public async Task ReplaceFromAsync(string sourcePath, CancellationToken cancellationToken = default)
    {
        var temporaryPath = DatabasePath + ".restore";
        var rollbackPath = DatabasePath + ".rollback";
        DeleteSidecar(temporaryPath);

        var source = new VaultDatabase(sourcePath);
        await source.BackupToAsync(temporaryPath, cancellationToken);

        if (File.Exists(DatabasePath))
        {
            await BackupToAsync(rollbackPath, cancellationToken);
            DeleteSidecar(DatabasePath + "-wal");
            DeleteSidecar(DatabasePath + "-shm");
            File.Move(temporaryPath, DatabasePath, true);
        }
        else
        {
            File.Move(temporaryPath, DatabasePath);
        }

        DeleteSidecar(DatabasePath + "-wal");
        DeleteSidecar(DatabasePath + "-shm");
    }

    private async Task<SqliteConnection> OpenAsync(CancellationToken cancellationToken)
    {
        var connection = new SqliteConnection(ConnectionString);
        await connection.OpenAsync(cancellationToken);
        return connection;
    }

    private static void DeleteSidecar(string path)
    {
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }
}
