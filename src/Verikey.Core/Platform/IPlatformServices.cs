namespace Verikey.Core.Platform;

/// <summary>防截屏控制。开启后系统截屏与录屏将得到空白画面。</summary>
public interface IScreenSecurityService
{
    /// <summary>开启防截屏。</summary>
    void Enable();

    /// <summary>关闭防截屏。</summary>
    void Disable();
}

/// <summary>二维码扫描器。</summary>
public interface IQrScanner
{
    /// <summary>扫描二维码并返回内容；用户取消时返回 null。</summary>
    Task<string?> ScanAsync(CancellationToken cancellationToken = default);
}

/// <summary>扫码失败异常。</summary>
public sealed class QrScanException : Exception
{
    /// <summary>创建异常。</summary>
    /// <param name="message">错误描述。</param>
    /// <param name="permissionDenied">是否因为缺少相机权限而失败。</param>
    public QrScanException(string message, bool permissionDenied = false)
        : base(message)
    {
        PermissionDenied = permissionDenied;
    }

    /// <summary>是否因为缺少相机权限而失败。</summary>
    public bool PermissionDenied { get; }
}
