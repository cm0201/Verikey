using System.Text.Json;
using System.Text.Json.Serialization;
using Verikey.Core.Data.Models;

namespace Verikey.Core.Data.Backup;

/// <summary>同步目标的持久化。</summary>
public static class SyncTargetStore
{
    /// <summary>安全存储中的键名。</summary>
    public const string Key = "backup.targets.v1";

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = false,
        Converters = { new JsonStringEnumConverter() },
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>序列化同步目标列表。</summary>
    public static string Serialize(IReadOnlyList<SyncTarget> targets) =>
        JsonSerializer.Serialize(targets, Options);

    /// <summary>反序列化同步目标列表。</summary>
    public static List<SyncTarget> Deserialize(string json) =>
        JsonSerializer.Deserialize<List<SyncTarget>>(json, Options) ?? [];
}
