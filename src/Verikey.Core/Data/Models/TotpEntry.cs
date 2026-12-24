using Verikey.Core.Totp;

namespace Verikey.Core.Data.Models;

/// <summary>内存中的 TOTP 条目（明文模型，仅在解锁状态下存在）。</summary>
public sealed class TotpEntry
{
    /// <summary>条目唯一标识，同时作为加密 AAD。</summary>
    public required string Id { get; init; }

    /// <summary>签发方。</summary>
    public string Issuer { get; init; } = string.Empty;

    /// <summary>账户名。</summary>
    public string AccountName { get; init; } = string.Empty;

    /// <summary>Base32 解码后的密钥明文。</summary>
    public required byte[] Secret { get; init; }

    /// <summary>哈希算法。</summary>
    public TotpAlgorithm Algorithm { get; init; } = TotpAlgorithm.Sha1;

    /// <summary>验证码位数。</summary>
    public int Digits { get; init; } = TotpGenerator.DefaultDigits;

    /// <summary>周期（秒）。</summary>
    public int Period { get; init; } = TotpGenerator.DefaultPeriod;

    /// <summary>排序序号。</summary>
    public int SortOrder { get; init; }

    /// <summary>标签列表。</summary>
    public IReadOnlyList<string> Tags { get; init; } = [];

    /// <summary>创建时间（UTC）。</summary>
    public DateTimeOffset CreatedAt { get; init; }

    /// <summary>最后更新时间（UTC）。</summary>
    public DateTimeOffset UpdatedAt { get; init; }

    /// <summary>软删时间（UTC）；null 表示条目存活。</summary>
    public DateTimeOffset? DeletedAt { get; init; }

    /// <summary>展示标题：优先签发方，其次账户名。</summary>
    public string DisplayTitle => string.IsNullOrEmpty(Issuer) ? AccountName : Issuer;

    /// <summary>是否已被软删。</summary>
    public bool IsDeleted => DeletedAt.HasValue;
}

/// <summary>数据库中的条目行。密钥始终为密文。</summary>
public sealed class TotpEntryRow
{
    /// <summary>条目唯一标识。</summary>
    public required string Id { get; init; }

    /// <summary>签发方（明文）。</summary>
    public string Issuer { get; init; } = string.Empty;

    /// <summary>账户名（明文）。</summary>
    public string AccountName { get; init; } = string.Empty;

    /// <summary>密钥密文。</summary>
    public required byte[] SecretCiphertext { get; init; }

    /// <summary>密钥 nonce（12 字节）。</summary>
    public required byte[] SecretNonce { get; init; }

    /// <summary>密钥 MAC（32 字节）。</summary>
    public required byte[] SecretMac { get; init; }

    /// <summary>哈希算法标签（SHA1/SHA256/SHA512）。</summary>
    public string Algorithm { get; init; } = "SHA1";

    /// <summary>验证码位数。</summary>
    public int Digits { get; init; } = TotpGenerator.DefaultDigits;

    /// <summary>周期（秒）。</summary>
    public int Period { get; init; } = TotpGenerator.DefaultPeriod;

    /// <summary>排序序号。</summary>
    public int SortOrder { get; init; }

    /// <summary>标签（逗号分隔的原始字符串）。</summary>
    public string TagsJson { get; init; } = string.Empty;

    /// <summary>创建时间（UTC）。</summary>
    public DateTimeOffset CreatedAt { get; init; }

    /// <summary>最后更新时间（UTC）。</summary>
    public DateTimeOffset UpdatedAt { get; init; }

    /// <summary>软删时间（UTC）。</summary>
    public DateTimeOffset? DeletedAt { get; init; }
}
