using System.Threading;
using Verikey.Core.Platform;

namespace Verikey.Windows.Services;

/// <summary>
/// Windows 端防截屏控制。桌面系统没有 Android 的 FLAG_SECURE 等价机制
/// （Windows 提供的是 SetWindowDisplayAffinity，需要窗口句柄），
/// 因此这里只记录开关状态，不做实际的窗口标记。
/// </summary>
public sealed class WindowsScreenSecurityService : IScreenSecurityService
{
    private int _enabled;

    /// <summary>当前是否处于开启状态。</summary>
    public bool IsEnabled => _enabled == 1;

    /// <inheritdoc />
    public void Enable()
    {
        Interlocked.Exchange(ref _enabled, 1);
    }

    /// <inheritdoc />
    public void Disable()
    {
        Interlocked.Exchange(ref _enabled, 0);
    }
}
