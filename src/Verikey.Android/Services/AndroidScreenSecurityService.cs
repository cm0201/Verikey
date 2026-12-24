using System;
using Android.App;
using Android.Views;
using Verikey.Core.Platform;

namespace Verikey.Android.Services;

/// <summary>
/// 防截屏实现：给宿主 Activity 的窗口加上 <see cref="WindowManagerFlags.Secure"/> 标记，
/// 系统截屏与录屏将得到空白画面。
/// </summary>
public sealed class AndroidScreenSecurityService : IScreenSecurityService
{
    private readonly Func<Activity> _activityProvider;

    /// <summary>创建防截屏服务。</summary>
    /// <param name="activity">宿主 Activity。</param>
    public AndroidScreenSecurityService(Activity activity)
    {
        ArgumentNullException.ThrowIfNull(activity);
        _activityProvider = () => activity;
    }

    /// <summary>创建防截屏服务。</summary>
    /// <param name="activityProvider">获取当前 Activity 的委托。</param>
    public AndroidScreenSecurityService(Func<Activity> activityProvider)
    {
        ArgumentNullException.ThrowIfNull(activityProvider);
        _activityProvider = activityProvider;
    }

    /// <inheritdoc />
    public void Enable()
    {
        _activityProvider()?.Window?.AddFlags(WindowManagerFlags.Secure);
    }

    /// <inheritdoc />
    public void Disable()
    {
        _activityProvider()?.Window?.ClearFlags(WindowManagerFlags.Secure);
    }
}
