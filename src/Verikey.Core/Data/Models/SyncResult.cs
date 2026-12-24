namespace Verikey.Core.Data.Models;

/// <summary>一次同步的差分统计。</summary>
public sealed record SyncResult
{
    /// <summary>远端新增、本地没有的条目数。</summary>
    public int Added { get; init; }

    /// <summary>远端更新的条目数。</summary>
    public int RemoteUpdated { get; init; }

    /// <summary>本地更新的条目数。</summary>
    public int LocalUpdated { get; init; }

    /// <summary>远端删除（远端为 tombstone）的条目数。</summary>
    public int RemoteDeleted { get; init; }

    /// <summary>本地删除的条目数。</summary>
    public int LocalDeleted { get; init; }

    /// <summary>双方完全一致的条目数。</summary>
    public int SameCount { get; init; }

    /// <summary>双方 tombstone 时间一致的条目数（不计入 <see cref="SameCount"/>）。</summary>
    public int TombAligned { get; init; }

    /// <summary>是否没有任何变更。tombstone 对齐不算变更。</summary>
    public bool NoChanges =>
        Added == 0
        && RemoteUpdated == 0
        && LocalUpdated == 0
        && RemoteDeleted == 0
        && LocalDeleted == 0
        && SameCount == 0
        && TombAligned == 0;

    /// <summary>生成用于界面展示的摘要。</summary>
    public string Summary()
    {
        if (NoChanges)
        {
            return "没有变更";
        }

        List<string> parts = [];
        if (Added > 0)
        {
            parts.Add($"新增 {Added}");
        }

        if (RemoteUpdated > 0)
        {
            parts.Add($"远端更新 {RemoteUpdated}");
        }

        if (LocalUpdated > 0)
        {
            parts.Add($"本地更新 {LocalUpdated}");
        }

        if (RemoteDeleted > 0)
        {
            parts.Add($"远端删除 {RemoteDeleted}");
        }

        if (LocalDeleted > 0)
        {
            parts.Add($"本地删除 {LocalDeleted}");
        }

        return string.Join("，", parts);
    }
}
