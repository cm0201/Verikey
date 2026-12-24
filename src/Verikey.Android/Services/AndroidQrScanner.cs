using System;
using System.Threading;
using System.Threading.Tasks;
using Android.App;
using Android.Content;
using Verikey.Core.Platform;

namespace Verikey.Android.Services;

/// <summary>
/// 二维码扫描实现：拉起自建的扫码界面（相机预览 + ZXing 解码），
/// 扫描结果通过回执送回调用方，用户取消时返回 null。
/// </summary>
public sealed class AndroidQrScanner : IQrScanner
{
    private readonly Func<Activity> _activityProvider;

    /// <summary>创建扫码器。</summary>
    /// <param name="activity">宿主 Activity。</param>
    public AndroidQrScanner(Activity activity)
    {
        ArgumentNullException.ThrowIfNull(activity);
        _activityProvider = () => activity;
    }

    /// <summary>创建扫码器。</summary>
    /// <param name="activityProvider">获取当前 Activity 的委托。</param>
    public AndroidQrScanner(Func<Activity> activityProvider)
    {
        ArgumentNullException.ThrowIfNull(activityProvider);
        _activityProvider = activityProvider;
    }

    /// <inheritdoc />
    public async Task<string?> ScanAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        Activity? activity = _activityProvider();
        if (activity is null)
        {
            return null;
        }

        TaskCompletionSource<string?> source = new(TaskCreationOptions.RunContinuationsAsynchronously);
        string relayId = ActivityResultRelay.Register(source);

        Intent intent = new(activity, typeof(QrScanActivity));
        intent.PutExtra(QrScanActivity.ExtraRelayId, relayId);
        activity.StartActivity(intent);

        string? result = await source.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        if (string.Equals(result, QrScanActivity.OutcomePermissionDenied, StringComparison.Ordinal))
        {
            throw new QrScanException("需要相机权限才能扫码", permissionDenied: true);
        }

        return result;
    }
}
