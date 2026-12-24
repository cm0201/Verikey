using Microsoft.Data.Sqlite;
using Verikey.Core.Data.Models;
using Verikey.Core.Totp;

namespace Verikey.Core.Data.Database;

/// <summary>条目表访问对象。</summary>
public sealed class EntriesDao
{
    private const string SelectColumns = """
        id, issuer, account_name, secret_ciphertext, secret_nonce, secret_mac,
        algorithm, digits, period, sort_order, tags_json, created_at, updated_at, deleted_at
        """;

    private readonly SqliteConnection _connection;

    /// <summary>创建 DAO。</summary>
    public EntriesDao(SqliteConnection connection)
    {
        _connection = connection;
    }

    /// <summary>查询全部存活条目，按 sort_order、created_at 排序。</summary>
    public List<TotpEntryRow> GetAll()
    {
        using SqliteCommand command = _connection.CreateCommand();
        command.CommandText = $"SELECT {SelectColumns} FROM entries WHERE deleted_at IS NULL ORDER BY sort_order ASC, created_at ASC";
        return ReadRows(command);
    }

    /// <summary>查询全部条目（含软删），按 sort_order、created_at 排序。同步算法专用。</summary>
    public List<TotpEntryRow> GetAllIncludingDeleted()
    {
        using SqliteCommand command = _connection.CreateCommand();
        command.CommandText = $"SELECT {SelectColumns} FROM entries ORDER BY sort_order ASC, created_at ASC";
        return ReadRows(command);
    }

    /// <summary>按 id 查询单条。</summary>
    public TotpEntryRow? GetById(string id)
    {
        using SqliteCommand command = _connection.CreateCommand();
        command.CommandText = $"SELECT {SelectColumns} FROM entries WHERE id = $id";
        command.Parameters.AddWithValue("$id", id);

        List<TotpEntryRow> rows = ReadRows(command);
        return rows.Count > 0 ? rows[0] : null;
    }

    /// <summary>按签发方与账户名精确查找（明文字段），返回未解密的行。</summary>
    public TotpEntryRow? FindByIssuerAndAccount(string issuer, string accountName)
    {
        using SqliteCommand command = _connection.CreateCommand();
        command.CommandText = $"SELECT {SelectColumns} FROM entries WHERE issuer = $issuer AND account_name = $account LIMIT 1";
        command.Parameters.AddWithValue("$issuer", issuer);
        command.Parameters.AddWithValue("$account", accountName);

        List<TotpEntryRow> rows = ReadRows(command);
        return rows.Count > 0 ? rows[0] : null;
    }

    /// <summary>
    /// 写入条目。刻意不写 <c>deleted_at</c>，保留数据库中已有的软删标记，
    /// 避免已删除条目被意外复活。
    /// </summary>
    public void Upsert(TotpEntryRow row)
    {
        ArgumentNullException.ThrowIfNull(row);

        using SqliteCommand command = _connection.CreateCommand();
        command.CommandText = """
            INSERT INTO entries (
                id, issuer, account_name, secret_ciphertext, secret_nonce, secret_mac,
                algorithm, digits, period, sort_order, tags_json, created_at, updated_at)
            VALUES (
                $id, $issuer, $account, $cipher, $nonce, $mac,
                $algorithm, $digits, $period, $sortOrder, $tags, $createdAt, $updatedAt)
            ON CONFLICT(id) DO UPDATE SET
                issuer = excluded.issuer,
                account_name = excluded.account_name,
                secret_ciphertext = excluded.secret_ciphertext,
                secret_nonce = excluded.secret_nonce,
                secret_mac = excluded.secret_mac,
                algorithm = excluded.algorithm,
                digits = excluded.digits,
                period = excluded.period,
                sort_order = excluded.sort_order,
                tags_json = excluded.tags_json,
                created_at = excluded.created_at,
                updated_at = excluded.updated_at;
            """;

        BindRowParameters(command, row);
        command.ExecuteNonQuery();
    }

    /// <summary>写入条目并显式更新软删标记。同步 tombstone 联动本地时使用。</summary>
    public void UpsertWithDeletedAt(TotpEntryRow row)
    {
        ArgumentNullException.ThrowIfNull(row);

        using SqliteCommand command = _connection.CreateCommand();
        command.CommandText = """
            INSERT INTO entries (
                id, issuer, account_name, secret_ciphertext, secret_nonce, secret_mac,
                algorithm, digits, period, sort_order, tags_json, created_at, updated_at, deleted_at)
            VALUES (
                $id, $issuer, $account, $cipher, $nonce, $mac,
                $algorithm, $digits, $period, $sortOrder, $tags, $createdAt, $updatedAt, $deletedAt)
            ON CONFLICT(id) DO UPDATE SET
                issuer = excluded.issuer,
                account_name = excluded.account_name,
                secret_ciphertext = excluded.secret_ciphertext,
                secret_nonce = excluded.secret_nonce,
                secret_mac = excluded.secret_mac,
                algorithm = excluded.algorithm,
                digits = excluded.digits,
                period = excluded.period,
                sort_order = excluded.sort_order,
                tags_json = excluded.tags_json,
                created_at = excluded.created_at,
                updated_at = excluded.updated_at,
                deleted_at = excluded.deleted_at;
            """;

        BindRowParameters(command, row);
        command.Parameters.AddWithValue("$deletedAt", row.DeletedAt.HasValue
            ? row.DeletedAt.Value.ToUnixTimeMilliseconds()
            : (object?)null);
        command.ExecuteNonQuery();
    }

    /// <summary>软删除：写入删除时间戳。重复调用会刷新时间，便于把最新删除时间同步到远端。</summary>
    public void SoftDeleteById(string id, DateTimeOffset deletedAt)
    {
        using SqliteCommand command = _connection.CreateCommand();
        command.CommandText = "UPDATE entries SET deleted_at = $deletedAt WHERE id = $id";
        command.Parameters.AddWithValue("$deletedAt", deletedAt.ToUnixTimeMilliseconds());
        command.Parameters.AddWithValue("$id", id);
        command.ExecuteNonQuery();
    }

    /// <summary>物理删除所有已软删的行。</summary>
    public int PurgeDeleted()
    {
        using SqliteCommand command = _connection.CreateCommand();
        command.CommandText = "DELETE FROM entries WHERE deleted_at IS NOT NULL";
        return command.ExecuteNonQuery();
    }

    /// <summary>物理删除单条。</summary>
    public void DeleteById(string id)
    {
        using SqliteCommand command = _connection.CreateCommand();
        command.CommandText = "DELETE FROM entries WHERE id = $id";
        command.Parameters.AddWithValue("$id", id);
        command.ExecuteNonQuery();
    }

    /// <summary>
    /// 按给定顺序重排。排序视为内容修改，同时刷新 <c>updated_at</c>，
    /// 让排序意图通过 updatedAt 胜出传播到所有同步源。
    /// </summary>
    public void Reorder(IReadOnlyList<string> idsInOrder, DateTimeOffset updatedAt)
    {
        ArgumentNullException.ThrowIfNull(idsInOrder);

        using SqliteTransaction transaction = _connection.BeginTransaction();
        try
        {
            for (int i = 0; i < idsInOrder.Count; i++)
            {
                using SqliteCommand command = _connection.CreateCommand();
                command.Transaction = transaction;
                command.CommandText = "UPDATE entries SET sort_order = $sort, updated_at = $updated WHERE id = $id";
                command.Parameters.AddWithValue("$sort", i);
                command.Parameters.AddWithValue("$updated", updatedAt.ToUnixTimeMilliseconds());
                command.Parameters.AddWithValue("$id", idsInOrder[i]);
                command.ExecuteNonQuery();
            }

            transaction.Commit();
        }
        catch
        {
            transaction.Rollback();
            throw;
        }
    }

    private static void BindRowParameters(SqliteCommand command, TotpEntryRow row)
    {
        command.Parameters.AddWithValue("$id", row.Id);
        command.Parameters.AddWithValue("$issuer", row.Issuer);
        command.Parameters.AddWithValue("$account", row.AccountName);
        command.Parameters.AddWithValue("$cipher", row.SecretCiphertext);
        command.Parameters.AddWithValue("$nonce", row.SecretNonce);
        command.Parameters.AddWithValue("$mac", row.SecretMac);
        command.Parameters.AddWithValue("$algorithm", row.Algorithm);
        command.Parameters.AddWithValue("$digits", row.Digits);
        command.Parameters.AddWithValue("$period", row.Period);
        command.Parameters.AddWithValue("$sortOrder", row.SortOrder);
        command.Parameters.AddWithValue("$tags", row.TagsJson);
        command.Parameters.AddWithValue("$createdAt", row.CreatedAt.ToUnixTimeMilliseconds());
        command.Parameters.AddWithValue("$updatedAt", row.UpdatedAt.ToUnixTimeMilliseconds());
    }

    private static List<TotpEntryRow> ReadRows(SqliteCommand command)
    {
        List<TotpEntryRow> rows = [];
        using SqliteDataReader reader = command.ExecuteReader();
        while (reader.Read())
        {
            rows.Add(new TotpEntryRow
            {
                Id = reader.GetString(0),
                Issuer = reader.GetString(1),
                AccountName = reader.GetString(2),
                SecretCiphertext = ReadBlob(reader, 3),
                SecretNonce = ReadBlob(reader, 4),
                SecretMac = ReadBlob(reader, 5),
                Algorithm = reader.GetString(6),
                Digits = reader.GetInt32(7),
                Period = reader.GetInt32(8),
                SortOrder = reader.GetInt32(9),
                TagsJson = reader.GetString(10),
                CreatedAt = FromTimestamp(reader.GetInt64(11)),
                UpdatedAt = FromTimestamp(reader.GetInt64(12)),
                DeletedAt = reader.IsDBNull(13) ? null : FromTimestamp(reader.GetInt64(13)),
            });
        }

        return rows;
    }

    private static byte[] ReadBlob(SqliteDataReader reader, int ordinal)
    {
        byte[] buffer = (byte[])reader[ordinal];
        return buffer;
    }

    private static DateTimeOffset FromTimestamp(long milliseconds) =>
        DateTimeOffset.FromUnixTimeMilliseconds(milliseconds);
}
