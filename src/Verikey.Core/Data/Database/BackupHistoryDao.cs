using Microsoft.Data.Sqlite;
using Verikey.Core.Data.Models;

namespace Verikey.Core.Data.Database;

/// <summary>备份历史表访问对象。</summary>
public sealed class BackupHistoryDao
{
    private readonly SqliteConnection _connection;

    /// <summary>创建 DAO。</summary>
    public BackupHistoryDao(SqliteConnection connection)
    {
        _connection = connection;
    }

    /// <summary>追加一条备份历史。</summary>
    public void Insert(BackupRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);

        using SqliteCommand command = _connection.CreateCommand();
        command.CommandText = """
            INSERT INTO backup_history (
                id, kind, target_ref, file_path, status, error_message,
                size_bytes, entry_ids_json, added_count, removed_count, created_at)
            VALUES (
                $id, $kind, $target, $path, $status, $error,
                $size, $entryIds, $added, $removed, $createdAt);
            """;

        command.Parameters.AddWithValue("$id", record.Id);
        command.Parameters.AddWithValue("$kind", record.Kind);
        command.Parameters.AddWithValue("$target", record.TargetRef);
        command.Parameters.AddWithValue("$path", record.FilePath);
        command.Parameters.AddWithValue("$status", record.Status);
        command.Parameters.AddWithValue("$error", (object?)record.ErrorMessage);
        command.Parameters.AddWithValue("$size", record.SizeBytes);
        command.Parameters.AddWithValue("$entryIds", record.EntryIdsJson);
        command.Parameters.AddWithValue("$added", record.AddedCount);
        command.Parameters.AddWithValue("$removed", record.RemovedCount);
        command.Parameters.AddWithValue("$createdAt", record.CreatedAt.ToUnixTimeMilliseconds());
        command.ExecuteNonQuery();
    }

    /// <summary>按时间倒序查询历史记录。</summary>
    public List<BackupRecord> GetRecent(int limit = 50)
    {
        using SqliteCommand command = _connection.CreateCommand();
        command.CommandText = """
            SELECT id, kind, target_ref, file_path, status, error_message,
                   size_bytes, entry_ids_json, added_count, removed_count, created_at
            FROM backup_history
            ORDER BY created_at DESC
            LIMIT $limit;
            """;
        command.Parameters.AddWithValue("$limit", limit);

        List<BackupRecord> records = [];
        using SqliteDataReader reader = command.ExecuteReader();
        while (reader.Read())
        {
            records.Add(new BackupRecord
            {
                Id = reader.GetString(0),
                Kind = reader.GetString(1),
                TargetRef = reader.GetString(2),
                FilePath = reader.GetString(3),
                Status = reader.GetString(4),
                ErrorMessage = reader.IsDBNull(5) ? null : reader.GetString(5),
                SizeBytes = reader.GetInt64(6),
                EntryIdsJson = reader.GetString(7),
                AddedCount = reader.GetInt32(8),
                RemovedCount = reader.GetInt32(9),
                CreatedAt = DateTimeOffset.FromUnixTimeMilliseconds(reader.GetInt64(10)),
            });
        }

        return records;
    }

    /// <summary>查询指定目标最近一次成功的备份记录。</summary>
    public BackupRecord? GetLastSuccessful(string targetRef)
    {
        using SqliteCommand command = _connection.CreateCommand();
        command.CommandText = """
            SELECT id, kind, target_ref, file_path, status, error_message,
                   size_bytes, entry_ids_json, added_count, removed_count, created_at
            FROM backup_history
            WHERE target_ref = $target AND status = 'success'
            ORDER BY created_at DESC
            LIMIT 1;
            """;
        command.Parameters.AddWithValue("$target", targetRef);

        List<BackupRecord> records = [];
        using SqliteDataReader reader = command.ExecuteReader();
        while (reader.Read())
        {
            records.Add(new BackupRecord
            {
                Id = reader.GetString(0),
                Kind = reader.GetString(1),
                TargetRef = reader.GetString(2),
                FilePath = reader.GetString(3),
                Status = reader.GetString(4),
                ErrorMessage = reader.IsDBNull(5) ? null : reader.GetString(5),
                SizeBytes = reader.GetInt64(6),
                EntryIdsJson = reader.GetString(7),
                AddedCount = reader.GetInt32(8),
                RemovedCount = reader.GetInt32(9),
                CreatedAt = DateTimeOffset.FromUnixTimeMilliseconds(reader.GetInt64(10)),
            });
        }

        return records.Count > 0 ? records[0] : null;
    }
}
