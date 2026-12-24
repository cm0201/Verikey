using Microsoft.Data.Sqlite;

namespace Verikey.Core.Data.Database;

/// <summary>
/// SQLite 数据库入口。表结构与 Flutter 原版（schemaVersion 5）对齐，
/// 便于备份/恢复与后续双向同步。
/// </summary>
public sealed class AppDatabase : IDisposable
{
    /// <summary>当前 schema 版本。</summary>
    public const int SchemaVersion = 5;

    private readonly SqliteConnection _connection;
    private bool _disposed;

    private AppDatabase(SqliteConnection connection)
    {
        _connection = connection;
    }

    /// <summary>数据库连接。</summary>
    public SqliteConnection Connection => _connection;

    /// <summary>打开数据库并完成建表与迁移。</summary>
    public static AppDatabase Open(string databasePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databasePath);

        string? directory = Path.GetDirectoryName(databasePath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        SqliteConnectionStringBuilder builder = new()
        {
            DataSource = databasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Default,
        };

        SqliteConnection connection = new(builder.ToString());
        connection.Open();

        AppDatabase database = new(connection);
        database.Initialize();
        return database;
    }

    /// <summary>建表并迁移到当前 schema 版本。</summary>
    private void Initialize()
    {
        using SqliteCommand command = _connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS entries (
                id                TEXT    PRIMARY KEY NOT NULL,
                issuer            TEXT    NOT NULL DEFAULT '',
                account_name      TEXT    NOT NULL DEFAULT '',
                secret_ciphertext BLOB    NOT NULL,
                secret_nonce      BLOB    NOT NULL,
                secret_mac        BLOB    NOT NULL,
                algorithm         TEXT    NOT NULL DEFAULT 'SHA1',
                digits            INTEGER NOT NULL DEFAULT 6,
                period            INTEGER NOT NULL DEFAULT 30,
                sort_order        INTEGER NOT NULL DEFAULT 0,
                tags_json         TEXT    NOT NULL DEFAULT '',
                created_at        INTEGER NOT NULL,
                updated_at        INTEGER NOT NULL,
                deleted_at        INTEGER NULL
            );

            CREATE TABLE IF NOT EXISTS backup_history (
                id              TEXT    PRIMARY KEY NOT NULL,
                kind            TEXT    NOT NULL DEFAULT '',
                target_ref      TEXT    NOT NULL DEFAULT '',
                file_path       TEXT    NOT NULL DEFAULT '',
                status          TEXT    NOT NULL DEFAULT '',
                error_message   TEXT    NULL,
                size_bytes      INTEGER NOT NULL DEFAULT 0,
                entry_ids_json  TEXT    NOT NULL DEFAULT '',
                added_count     INTEGER NOT NULL DEFAULT 0,
                removed_count   INTEGER NOT NULL DEFAULT 0,
                created_at      INTEGER NOT NULL
            );
            """;

        command.ExecuteNonQuery();

        // 迁移：逐版本推进 user_version，缺失的列用 ALTER TABLE 补齐。
        long current = GetUserVersion();
        for (long version = current + 1; version <= SchemaVersion; version++)
        {
            ApplyMigration(command, version);
            SetUserVersion(version);
        }
    }

    private static void ApplyMigration(SqliteCommand command, long version)
    {
        switch (version)
        {
            case 2:
                // v1 → v2：删除 backup_history.target_label。
                TryExecute(command, "ALTER TABLE backup_history DROP COLUMN target_label");
                break;

            case 3:
                // v2 → v3：备份历史增加条目集合与增删计数。逐条执行，避免中途失败影响后续语句。
                TryExecute(command, "ALTER TABLE backup_history ADD COLUMN entry_ids_json TEXT NOT NULL DEFAULT ''");
                TryExecute(command, "ALTER TABLE backup_history ADD COLUMN added_count INTEGER NOT NULL DEFAULT 0");
                TryExecute(command, "ALTER TABLE backup_history ADD COLUMN removed_count INTEGER NOT NULL DEFAULT 0");
                break;

            case 4:
                // v3 → v4：entries 增加软删标记。
                TryExecute(command, "ALTER TABLE entries ADD COLUMN deleted_at INTEGER NULL");
                break;

            case 5:
                // v4 → v5：secret_mac 由 16B（AES-GCM tag）改为 32B（HMAC-SM3），
                // BLOB 无固定长度，无需改表结构；旧密文无法解密，靠备份恢复。
                break;

            default:
                break;
        }
    }

    private static void TryExecute(SqliteCommand command, string sql)
    {
        command.CommandText = sql;
        try
        {
            command.ExecuteNonQuery();
        }
        catch (SqliteException)
        {
            // 列已存在等情况忽略，保证迁移幂等。
        }
    }

    private long GetUserVersion()
    {
        using SqliteCommand command = _connection.CreateCommand();
        command.CommandText = "PRAGMA user_version";
        object? value = command.ExecuteScalar();
        return value is null ? 0 : Convert.ToInt64(value);
    }

    private void SetUserVersion(long version)
    {
        using SqliteCommand command = _connection.CreateCommand();
        command.CommandText = $"PRAGMA user_version = {version}";
        command.ExecuteNonQuery();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _connection.Dispose();
    }
}
