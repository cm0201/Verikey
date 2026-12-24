using System;
using System.Collections.Concurrent;
using System.Threading.Tasks;

namespace Verikey.Android.Services;

/// <summary>
/// 跨 Activity 的结果回传中枢。
/// 选目录、扫码、生物识别这三类系统界面都必须由 Activity 承载，
/// 而宿主 Activity（<c>AwAUIAndroidActivity</c>）不是平台自带的回调宿主，
/// 因此这里用一次性回执 ID 把结果送回调用方，避免依赖宿主的 OnActivityResult。
/// </summary>
internal static class ActivityResultRelay
{
    private static readonly ConcurrentDictionary<string, TaskCompletionSource<string?>> Pending =
        new(StringComparer.Ordinal);

    /// <summary>登记一个待回传的结果，返回回执 ID。</summary>
    public static string Register(TaskCompletionSource<string?> source)
    {
        ArgumentNullException.ThrowIfNull(source);

        string id = Guid.NewGuid().ToString("N");
        Pending[id] = source;
        return id;
    }

    /// <summary>按回执 ID 回传结果；回执不存在时直接忽略（可重复调用）。</summary>
    public static void Complete(string? id, string? value)
    {
        if (string.IsNullOrEmpty(id))
        {
            return;
        }

        if (Pending.TryRemove(id, out TaskCompletionSource<string?>? source))
        {
            source.TrySetResult(value);
        }
    }
}
