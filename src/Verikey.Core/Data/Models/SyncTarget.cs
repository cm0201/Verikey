using System.Text.Json.Serialization;

namespace Verikey.Core.Data.Models;

/// <summary>同步目标类型。</summary>
public enum SyncTargetKind
{
    /// <summary>GitHub 仓库。</summary>
    GitHub,

    /// <summary>Gitee 仓库。</summary>
    Gitee,

    /// <summary>本地目录（SAF）。</summary>
    LocalFile,
}

/// <summary>同步目标配置。</summary>
public sealed class SyncTarget
{
    /// <summary>目标唯一标识。</summary>
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    /// <summary>目标类型。</summary>
    [JsonPropertyName("kind")]
    public SyncTargetKind Kind { get; set; }

    /// <summary>展示名称。</summary>
    [JsonPropertyName("label")]
    public string Label { get; set; } = string.Empty;

    /// <summary>仓库/目录标识（GitHub 为 owner/repo，Gitee 同理，本地为 tree URI）。</summary>
    [JsonPropertyName("target")]
    public string Target { get; set; } = string.Empty;

    /// <summary>访问令牌。</summary>
    [JsonPropertyName("token")]
    public string Token { get; set; } = string.Empty;

    /// <summary>目标内的文件路径。</summary>
    [JsonPropertyName("filePath")]
    public string FilePath { get; set; } = "verikey-backup.json";

    /// <summary>上次同步时间（UTC）。</summary>
    [JsonPropertyName("lastSyncedAt")]
    public DateTimeOffset? LastSyncedAt { get; set; }
}

/// <summary>备份历史记录。</summary>
public sealed class BackupRecord
{
    /// <summary>记录唯一标识。</summary>
    public required string Id { get; init; }

    /// <summary>目标类型标签。</summary>
    public string Kind { get; init; } = string.Empty;

    /// <summary>目标引用。</summary>
    public string TargetRef { get; init; } = string.Empty;

    /// <summary>文件路径或 URL。</summary>
    public string FilePath { get; init; } = string.Empty;

    /// <summary>状态（success / failed 等）。</summary>
    public string Status { get; init; } = string.Empty;

    /// <summary>错误信息。</summary>
    public string? ErrorMessage { get; init; }

    /// <summary>文件大小（字节）。</summary>
    public long SizeBytes { get; init; }

    /// <summary>本次备份包含的活条目 id（逗号分隔）。</summary>
    public string EntryIdsJson { get; init; } = string.Empty;

    /// <summary>相比上次新增的条目数。</summary>
    public int AddedCount { get; init; }

    /// <summary>相比上次移除的条目数。</summary>
    public int RemovedCount { get; init; }

    /// <summary>记录时间（UTC）。</summary>
    public DateTimeOffset CreatedAt { get; init; }
}
