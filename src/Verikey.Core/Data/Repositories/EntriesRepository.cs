using System.Security.Cryptography;
using Verikey.Core.Crypto;
using Verikey.Core.Data.Database;
using Verikey.Core.Data.Models;
using Verikey.Core.Totp;

namespace Verikey.Core.Data.Repositories;

/// <summary>条目仓储：负责条目的加密落库、解密读取与排序。</summary>
public sealed class EntriesRepository
{
    private readonly EntriesDao _dao;

    /// <summary>创建仓储。</summary>
    public EntriesRepository(EntriesDao dao)
    {
        _dao = dao;
    }

    /// <summary>读取全部存活条目并解密。解密失败的条目会被跳过，不影响其余条目。</summary>
    public List<TotpEntry> GetEntries(byte[] masterKey)
    {
        List<TotpEntry> entries = [];
        foreach (TotpEntryRow row in _dao.GetAll())
        {
            if (TryDecryptRow(masterKey, row, out TotpEntry? entry) && entry is not null)
            {
                entries.Add(entry);
            }
        }

        return entries;
    }

    /// <summary>读取全部条目（含软删）并解密。同步算法专用。</summary>
    public List<TotpEntry> GetEntriesIncludingDeleted(byte[] masterKey)
    {
        List<TotpEntry> entries = [];
        foreach (TotpEntryRow row in _dao.GetAllIncludingDeleted())
        {
            if (TryDecryptRow(masterKey, row, out TotpEntry? entry) && entry is not null)
            {
                entries.Add(entry);
            }
        }

        return entries;
    }

    /// <summary>写入或更新条目。密钥以 SM4-CTR + HMAC-SM3 加密，AAD 为条目 id。</summary>
    public void Save(byte[] masterKey, TotpEntry entry)
    {
        ArgumentNullException.ThrowIfNull(masterKey);
        ArgumentNullException.ThrowIfNull(entry);

        byte[] aad = AadNamespace.EntryId(entry.Id);
        Sm4CtrHmacBlob blob = SmAead.Encrypt(masterKey, entry.Secret, aad);

        TotpEntryRow row = new()
        {
            Id = entry.Id,
            Issuer = entry.Issuer,
            AccountName = entry.AccountName,
            SecretCiphertext = blob.Ciphertext,
            SecretNonce = blob.Nonce,
            SecretMac = blob.Mac,
            Algorithm = OtpAuthData.AlgorithmLabel(entry.Algorithm),
            Digits = entry.Digits,
            Period = entry.Period,
            SortOrder = entry.SortOrder,
            TagsJson = string.Join(',', entry.Tags),
            CreatedAt = entry.CreatedAt,
            UpdatedAt = entry.UpdatedAt,
            DeletedAt = entry.DeletedAt,
        };

        if (entry.DeletedAt.HasValue)
        {
            _dao.UpsertWithDeletedAt(row);
        }
        else
        {
            // 不带 deletedAt 的写入不会复活已软删条目。
            _dao.Upsert(row);
        }
    }

    /// <summary>软删除条目。</summary>
    public void SoftDelete(string id, DateTimeOffset deletedAt) => _dao.SoftDeleteById(id, deletedAt);

    /// <summary>物理清除已软删条目。</summary>
    public int PurgeDeleted() => _dao.PurgeDeleted();

    /// <summary>按给定顺序重排。</summary>
    public void Reorder(IReadOnlyList<string> idsInOrder, DateTimeOffset updatedAt) =>
        _dao.Reorder(idsInOrder, updatedAt);

    /// <summary>按密钥明文查找条目（密文无法直接比较，需要逐条解密比对）。</summary>
    public TotpEntry? FindBySecret(byte[] masterKey, byte[] secret)
    {
        foreach (TotpEntry entry in GetEntries(masterKey))
        {
            if (CryptographicOperations.FixedTimeEquals(entry.Secret, secret))
            {
                return entry;
            }
        }

        return null;
    }

    /// <summary>生成新的条目 id（UUID v4 形状，带连字符）。</summary>
    public static string NewEntryId()
    {
        byte[] bytes = SecureRandom.Bytes(16);
        bytes[6] = (byte)((bytes[6] & 0x0F) | 0x40);
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);

        string hex = Hex.ToHex(bytes);
        return $"{hex[..8]}-{hex[8..12]}-{hex[12..16]}-{hex[16..20]}-{hex[20..]}";
    }

    private bool TryDecryptRow(byte[] masterKey, TotpEntryRow row, out TotpEntry? entry)
    {
        entry = null;

        try
        {
            byte[] secret = SmAead.Decrypt(
                masterKey,
                row.SecretNonce,
                row.SecretCiphertext,
                row.SecretMac,
                AadNamespace.EntryId(row.Id));

            entry = new TotpEntry
            {
                Id = row.Id,
                Issuer = row.Issuer,
                AccountName = row.AccountName,
                Secret = secret,
                Algorithm = OtpAuthData.ParseAlgorithmLabel(row.Algorithm),
                Digits = row.Digits,
                Period = row.Period,
                SortOrder = row.SortOrder,
                Tags = SplitTags(row.TagsJson),
                CreatedAt = row.CreatedAt,
                UpdatedAt = row.UpdatedAt,
                DeletedAt = row.DeletedAt,
            };

            return true;
        }
        catch (CryptographicException)
        {
            // 解密失败（密码变更或数据库损坏）时跳过该条目。
            return false;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private static IReadOnlyList<string> SplitTags(string tagsJson) =>
        string.IsNullOrEmpty(tagsJson)
            ? []
            : tagsJson.Split(',', StringSplitOptions.RemoveEmptyEntries);
}
