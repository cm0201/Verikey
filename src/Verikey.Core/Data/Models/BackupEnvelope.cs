using System.Text.Json;
using System.Text.Json.Serialization;

namespace Verikey.Core.Data.Models;

/// <summary>备份信封中的加密参数。</summary>
public sealed class BackupCipherInfo
{
    /// <summary>加密算法标识。</summary>
    [JsonPropertyName("algorithm")]
    public string Algorithm { get; set; } = BackupEnvelope.ExpectedCipherAlgorithm;

    /// <summary>nonce（base64）。</summary>
    [JsonPropertyName("nonce")]
    public string Nonce { get; set; } = string.Empty;
}

/// <summary>
/// 备份信封（version 3）。payload 为 <c>base64(ciphertext ‖ mac32)</c>，
/// nonce 单独存放于 <see cref="Cipher"/>。
/// </summary>
public sealed class BackupEnvelope
{
    /// <summary>当前支持的信封版本。</summary>
    public const int CurrentVersion = 3;

    /// <summary>信封内使用的加密算法标识。</summary>
    public const string ExpectedCipherAlgorithm = "sm4-ctr-hmac-sm3";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>信封版本。</summary>
    [JsonPropertyName("version")]
    public int Version { get; set; } = CurrentVersion;

    /// <summary>写入方应用版本。</summary>
    [JsonPropertyName("appVersion")]
    public string AppVersion { get; set; } = "2.0.0";

    /// <summary>生成时间（UTC）。</summary>
    [JsonPropertyName("createdAt")]
    public string CreatedAt { get; set; } = string.Empty;

    /// <summary>加密参数。</summary>
    [JsonPropertyName("cipher")]
    public BackupCipherInfo Cipher { get; set; } = new();

    /// <summary>密文载荷（base64）。</summary>
    [JsonPropertyName("payload")]
    public string Payload { get; set; } = string.Empty;

    /// <summary>序列化为 JSON 文本。</summary>
    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

    /// <summary>解析备份信封。</summary>
    /// <exception cref="FormatException">版本或算法不受支持。</exception>
    public static BackupEnvelope FromJson(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        BackupEnvelope? envelope;
        try
        {
            envelope = JsonSerializer.Deserialize<BackupEnvelope>(json, JsonOptions);
        }
        catch (JsonException ex)
        {
            throw new FormatException("备份文件不是合法的 JSON", ex);
        }

        if (envelope is null)
        {
            throw new FormatException("备份文件内容为空");
        }

        if (envelope.Version != CurrentVersion)
        {
            throw new FormatException($"不支持的备份版本: {envelope.Version}");
        }

        if (!string.Equals(envelope.Cipher.Algorithm, ExpectedCipherAlgorithm, StringComparison.Ordinal))
        {
            throw new FormatException($"不支持的备份加密算法: {envelope.Cipher.Algorithm}");
        }

        return envelope;
    }
}

/// <summary>备份明文中的单个条目。</summary>
public sealed class ExportedEntry
{
    /// <summary>条目唯一标识。</summary>
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    /// <summary>签发方。</summary>
    [JsonPropertyName("issuer")]
    public string Issuer { get; set; } = string.Empty;

    /// <summary>账户名。</summary>
    [JsonPropertyName("accountName")]
    public string AccountName { get; set; } = string.Empty;

    /// <summary>密钥（Base32，无 padding）。</summary>
    [JsonPropertyName("secret")]
    public string Secret { get; set; } = string.Empty;

    /// <summary>算法标签。</summary>
    [JsonPropertyName("algorithm")]
    public string Algorithm { get; set; } = "SHA1";

    /// <summary>验证码位数。</summary>
    [JsonPropertyName("digits")]
    public int Digits { get; set; } = 6;

    /// <summary>周期（秒）。</summary>
    [JsonPropertyName("period")]
    public int Period { get; set; } = 30;

    /// <summary>标签列表。</summary>
    [JsonPropertyName("tags")]
    public List<string> Tags { get; set; } = [];

    /// <summary>创建时间（UTC ISO 8601）。</summary>
    [JsonPropertyName("createdAt")]
    public string? CreatedAt { get; set; }

    /// <summary>更新时间（UTC ISO 8601）。</summary>
    [JsonPropertyName("updatedAt")]
    public string? UpdatedAt { get; set; }

    /// <summary>软删时间（UTC ISO 8601）。</summary>
    [JsonPropertyName("deletedAt")]
    public string? DeletedAt { get; set; }

    /// <summary>排序序号。</summary>
    [JsonPropertyName("sortOrder")]
    public int SortOrder { get; set; }
}

/// <summary>备份明文载荷。</summary>
public sealed class BackupPlaintext
{
    /// <summary>条目列表。</summary>
    [JsonPropertyName("entries")]
    public List<ExportedEntry> Entries { get; set; } = [];
}
