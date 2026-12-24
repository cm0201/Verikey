using System;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Provider;

namespace Verikey.Android.Services;

/// <summary>
/// 承载系统目录选择器的透明 Activity。
/// 选择结果通过回执 ID 送回调用方，避免依赖宿主 Activity 的 OnActivityResult。
/// </summary>
[Activity(
    Label = "选择备份目录",
    Theme = "@android:style/Theme.Translucent.NoTitleBar",
    ExcludeFromRecents = true,
    NoHistory = true,
    ConfigurationChanges = ConfigChanges.Orientation
        | ConfigChanges.ScreenSize
        | ConfigChanges.KeyboardHidden
        | ConfigChanges.SmallestScreenSize
        | ConfigChanges.ScreenLayout
        | ConfigChanges.UiMode)]
public sealed class SafPickerActivity : Activity
{
    /// <summary>回执 ID 的 Intent 参数名。</summary>
    public const string ExtraRelayId = "relay_id";

    private const int RequestTreeUri = 0x5AF;
    private string _relayId = string.Empty;

    /// <inheritdoc />
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);

        _relayId = Intent?.GetStringExtra(ExtraRelayId) ?? string.Empty;
        if (string.IsNullOrEmpty(_relayId))
        {
            Finish();
            return;
        }

        Intent intent = new(Intent.ActionOpenDocumentTree);
        intent.AddFlags(
            ActivityFlags.GrantReadUriPermission
            | ActivityFlags.GrantWriteUriPermission
            | ActivityFlags.GrantPersistableUriPermission);

        try
        {
            StartActivityForResult(intent, RequestTreeUri);
        }
        catch (Exception)
        {
            // 设备上没有可用的目录选择器时按"用户取消"处理
            ActivityResultRelay.Complete(_relayId, null);
            Finish();
        }
    }

    /// <inheritdoc />
    protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);

        if (requestCode != RequestTreeUri)
        {
            return;
        }

        global::Android.Net.Uri? uri = resultCode == Result.Ok ? data?.Data : null;
        if (uri is not null)
        {
            TakePersistablePermission(uri);
        }

        ActivityResultRelay.Complete(_relayId, uri?.ToString());
        Finish();
    }

    /// <inheritdoc />
    protected override void OnDestroy()
    {
        ActivityResultRelay.Complete(_relayId, null);
        base.OnDestroy();
    }

    private void TakePersistablePermission(global::Android.Net.Uri uri)
    {
        try
        {
            ContentResolver!.TakePersistableUriPermission(
                uri,
                ActivityFlags.GrantReadUriPermission | ActivityFlags.GrantWriteUriPermission);
        }
        catch (Exception)
        {
            // 部分提供方不支持持久化授权，忽略即可
        }
    }
}
