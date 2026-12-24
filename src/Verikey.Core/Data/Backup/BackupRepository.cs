using System.Text;
using System.Text.Json;
using Verikey.Core.Crypto;
using Verikey.Core.Data.Database;
using Verikey.Core.Data.Models;
using Verikey.Core.Data.Repositories;
using Verikey.Core.Totp;

namespace Verikey.Core.Data.Backup;

/// <summary>
/// 备份仓库：负责备份信封的加解密、条目集合的 set-merge 差分同步。
/// </summary>
public sealed class BackupRepository
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = false,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly EntriesRepository _entries;
    private readonly BackupHistoryDao _history;

    /// <summary>创建仓库。</summary>
    public BackupRepository(EntriesRepository entries, BackupHistoryDao history)
    {
        _entries = entries;
        _history = history;
    }

    /// <summary>把条目集合加密为备份信封 JSON。</summary>
    public string EncryptEntries(IReadOnlyList<TotpEntry> entries, DateTimeOffset createdAt)
    {
        ArgumentNullException.ThrowIfNull(entries);

        BackupPlaintext plaintext = new();
        foreach (TotpEntry entry in entries)
        {
            plaintext.Entries.Add(ToExported(entry));
        }

        string json = JsonSerializer.Serialize(plaintext, JsonOptions);
        byte[] key = BackupKey.Derive();
        try
        {
            Sm4CtrHmacBlob blob = SmAead.Encrypt(key, Encoding.UTF8.GetBytes(json), AadNamespace.BackupV3Bytes);

            BackupEnvelope envelope = new()
            {
                Version = BackupEnvelope.CurrentVersion,
                AppVersion = "2.0.0",
                CreatedAt = createdAt.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fffZ"),
                Cipher = new BackupCipherInfo
                {
                    Algorithm = BackupEnvelope.ExpectedCipherAlgorithm,
                    Nonce = Convert.ToBase64String(blob.Nonce),
                },
                Payload = Convert.ToBase64String(Concat(blob.Ciphertext, blob.Mac)),
            };

            return envelope.ToJson();
        }
        finally
        {
            Array.Clear(key);
        }
    }

    /// <summary>解密备份信封为条目集合。</summary>
    /// <exception cref="FormatException">信封格式或版本不受支持。</exception>
    /// <exception cref="System.Security.Cryptography.CryptographicException">校验失败。</exception>
    public List<ExportedEntry> DecryptEnvelope(string json)
    {
        BackupEnvelope envelope = BackupEnvelope.FromJson(json);

        byte[] nonce = Convert.FromBase64String(envelope.Cipher.Nonce);
        byte[] payload = Convert.FromBase64String(envelope.Payload);
        if (payload.Length < Sm4CtrHmacSm3.MacSize)
        {
            throw new FormatException("备份载荷长度不足");
        }

        byte[] ciphertext = payload[..^Sm4CtrHmacSm3.MacSize];
        byte[] mac = payload[^Sm4CtrHmacSm3.MacSize..];

        byte[] key = BackupKey.Derive();
        try
        {
            byte[] plain = SmAead.Decrypt(key, nonce, ciphertext, mac, AadNamespace.BackupV3Bytes);
            string plainJson = Encoding.UTF8.GetString(plain);

            BackupPlaintext? plaintext = JsonSerializer.Deserialize<BackupPlaintext>(plainJson, JsonOptions);
            return plaintext?.Entries ?? [];
        }
        finally
        {
            Array.Clear(key);
        }
    }

    /// <summary>
    /// 双向 set-merge 同步。遍历本地与远端的 id 并集，逐个判定，
    /// 产出 merged 集合，使「本地 = 远端 = merged」，第二次同步差分为空。
    /// </summary>
    public SyncResult Merge(IReadOnlyList<TotpEntry> localEntries, IReadOnlyList<ExportedEntry> remoteEntries)
    {
        ArgumentNullException.ThrowIfNull(localEntries);
        ArgumentNullException.ThrowIfNull(remoteEntries);

        Dictionary<string, TotpEntry> localById = new(StringComparer.Ordinal);
        foreach (TotpEntry entry in localEntries)
        {
            localById[entry.Id] = entry;
        }

        Dictionary<string, ExportedEntry> remoteById = new(StringComparer.Ordinal);
        foreach (ExportedEntry entry in remoteEntries)
        {
            remoteById[entry.Id] = entry;
        }

        HashSet<string> allIds = new(localById.Keys, StringComparer.Ordinal);
        allIds.UnionWith(remoteById.Keys);

        SyncResult result = new();
        List<TotpEntry> merged = [];

        foreach (string id in allIds)
        {
            localById.TryGetValue(id, out TotpEntry? local);
            remoteById.TryGetValue(id, out ExportedEntry? remote);

            if (local is null && remote is null)
            {
                continue;
            }

            if (local is null)
            {
                if (IsRemoteDeleted(remote!))
                {
                    // 远端 tombstone 且本地无此条目：merged 不包含，远端自然消失。
                    continue;
                }

                result = result with { Added = result.Added + 1 };
                merged.Add(FromExported(remote!));
                continue;
            }

            if (remote is null)
            {
                if (local.IsDeleted)
                {
                    result = result with { LocalDeleted = result.LocalDeleted + 1 };
                }
                else
                {
                    result = result with { LocalUpdated = result.LocalUpdated + 1 };
                }

                merged.Add(local);
                continue;
            }

            bool localDeleted = local.IsDeleted;
            bool remoteDeleted = IsRemoteDeleted(remote);

            if (!localDeleted && !remoteDeleted)
            {
                long localUpdated = ToUnixMilliseconds(local.UpdatedAt);
                long remoteUpdated = ParseTimestamp(remote.UpdatedAt) is DateTimeOffset remoteUpdatedAt
                    ? ToUnixMilliseconds(remoteUpdatedAt)
                    : 0L;

                if (localUpdated == remoteUpdated)
                {
                    result = result with { SameCount = result.SameCount + 1 };
                    merged.Add(local);
                }
                else if (remoteUpdated > localUpdated)
                {
                    result = result with { RemoteUpdated = result.RemoteUpdated + 1 };
                    merged.Add(FromExported(remote));
                }
                else
                {
                    result = result with { LocalUpdated = result.LocalUpdated + 1 };
                    merged.Add(local);
                }

                continue;
            }

            if (!localDeleted && remoteDeleted)
            {
                // 远端删除：采用远端 tombstone 的删除时间。
                result = result with { RemoteDeleted = result.RemoteDeleted + 1 };
                merged.Add(FromExported(remote));
                continue;
            }

            if (localDeleted && !remoteDeleted)
            {
                // 本地删除：保留本地 tombstone 的原始删除时间。
                result = result with { LocalDeleted = result.LocalDeleted + 1 };
                merged.Add(local);
                continue;
            }

            // 双方都是 tombstone
            long localDeletedAt = ToUnixMilliseconds(local.DeletedAt!.Value);
            long remoteTombstoneAt = ParseTimestamp(remote.DeletedAt) is DateTimeOffset remoteTombstone
                ? ToUnixMilliseconds(remoteTombstone)
                : 0L;

            if (localDeletedAt == remoteTombstoneAt)
            {
                result = result with { TombAligned = result.TombAligned + 1 };
                merged.Add(local);
            }
            else if (localDeletedAt > remoteTombstoneAt)
            {
                result = result with { LocalDeleted = result.LocalDeleted + 1 };
                merged.Add(local);
            }
            else
            {
                result = result with { RemoteDeleted = result.RemoteDeleted + 1 };
                merged.Add(FromExported(remote));
            }
        }

        LastMerged = merged;
        return result;
    }

    /// <summary>最近一次 <see cref="Merge"/> 产出的合并集合。</summary>
    public List<TotpEntry> LastMerged { get; private set; } = [];

    /// <summary>把合并集合写回本地（含 tombstone 联动）。</summary>
    public void ApplyMerged(byte[] masterKey, IReadOnlyList<TotpEntry> merged)
    {
        ArgumentNullException.ThrowIfNull(merged);

        foreach (TotpEntry entry in merged)
        {
            if (entry.DeletedAt.HasValue)
            {
                // tombstone 直接落到软删标记上。
                _entries.SoftDelete(entry.Id, entry.DeletedAt.Value);
                continue;
            }

            _entries.Save(masterKey, entry);
        }
    }

    /// <summary>生成备份历史的增删统计。</summary>
    public (int Added, int Removed) CountChanges(IReadOnlyList<TotpEntry> entries, string? previousEntryIdsJson)
    {
        ArgumentNullException.ThrowIfNull(entries);

        HashSet<string> current = new(
            entries.Where(e => !e.IsDeleted).Select(e => e.Id),
            StringComparer.Ordinal);

        HashSet<string> previous = new(
            (previousEntryIdsJson ?? string.Empty)
                .Split(',', StringSplitOptions.RemoveEmptyEntries),
            StringComparer.Ordinal);

        int added = current.Count(id => !previous.Contains(id));
        int removed = previous.Count(id => !current.Contains(id));
        return (added, removed);
    }

    /// <summary>写入一条备份历史。</summary>
    public void RecordHistory(SyncTarget target, string filePath, bool success, string? error, long sizeBytes, string entryIdsJson, int added, int removed)
    {
        BackupRecord record = new()
        {
            Id = Guid.NewGuid().ToString("N"),
            Kind = target.Kind.ToString(),
            TargetRef = target.Target,
            FilePath = filePath,
            Status = success ? "success" : "failed",
            ErrorMessage = error,
            SizeBytes = sizeBytes,
            EntryIdsJson = entryIdsJson,
            AddedCount = added,
            RemovedCount = removed,
            CreatedAt = DateTimeOffset.UtcNow,
        };

        _history.Insert(record);
    }

    /// <summary>把内存条目转换为备份条目。</summary>
    public static ExportedEntry ToExported(TotpEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        return new ExportedEntry
        {
            Id = entry.Id,
            Issuer = entry.Issuer,
            AccountName = entry.AccountName,
            Secret = Base32.Encode(entry.Secret),
            Algorithm = OtpAuthData.AlgorithmLabel(entry.Algorithm),
            Digits = entry.Digits,
            Period = entry.Period,
            Tags = [.. entry.Tags],
            CreatedAt = entry.CreatedAt.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fffZ"),
            UpdatedAt = entry.UpdatedAt.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fffZ"),
            DeletedAt = entry.DeletedAt?.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fffZ"),
            SortOrder = entry.SortOrder,
        };
    }

    /// <summary>把备份条目转换为内存条目。</summary>
    public static TotpEntry FromExported(ExportedEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        return new TotpEntry
        {
            Id = entry.Id,
            Issuer = entry.Issuer,
            AccountName = entry.AccountName,
            Secret = Base32.Decode(entry.Secret),
            Algorithm = OtpAuthData.ParseAlgorithmLabel(entry.Algorithm),
            Digits = entry.Digits,
            Period = entry.Period,
            SortOrder = entry.SortOrder,
            Tags = entry.Tags,
            CreatedAt = ParseTimestamp(entry.CreatedAt) ?? DateTimeOffset.UtcNow,
            UpdatedAt = ParseTimestamp(entry.UpdatedAt) ?? DateTimeOffset.UtcNow,
            DeletedAt = ParseTimestamp(entry.DeletedAt),
        };
    }

    private static bool IsRemoteDeleted(ExportedEntry entry) =>
        !string.IsNullOrEmpty(entry.DeletedAt) && ParseTimestamp(entry.DeletedAt).HasValue;

    private static DateTimeOffset? ParseTimestamp(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return null;
        }

        return DateTimeOffset.TryParse(
            value,
            null,
            System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal,
            out DateTimeOffset parsed)
            ? parsed
            : null;
    }

    private static long ToUnixMilliseconds(DateTimeOffset value) => value.ToUnixTimeMilliseconds();

    private static byte[] Concat(byte[] first, byte[] second)
    {
        byte[] result = new byte[first.Length + second.Length];
        Buffer.BlockCopy(first, 0, result, 0, first.Length);
        Buffer.BlockCopy(second, 0, result, first.Length, second.Length);
        return result;
    }
}
