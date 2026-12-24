using System;
using System.Net.Http;
using System.Threading.Tasks;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Runtime;
using Android.Views;
using Android.Widget;
using AwAUI;
using AwAUI.Android;
using AwAUI.Platform;
using AwAUI.Shadcn;
using AwAUI.UI;
using Verikey.Android.Services;
using Verikey.Core.Data.Database;

namespace Verikey.Android;

/// <summary>
/// Android 主入口 Activity。<see cref="AwAUIActivity"/> 负责生命周期转发、
/// 边到边布局、返回键与安全区，页面由共享的 Verikey.App 库提供。
/// </summary>
[Activity(
    Label = "Verikey",
    MainLauncher = true,
    Exported = true,
    // 锁定竖屏：扫码与验证码列表都按竖屏排版，横屏下布局会错乱。
    ScreenOrientation = ScreenOrientation.Portrait,
    WindowSoftInputMode = global::Android.Views.SoftInput.AdjustResize,
    ConfigurationChanges = ConfigChanges.Orientation
        | ConfigChanges.ScreenSize
        | ConfigChanges.KeyboardHidden
        | ConfigChanges.SmallestScreenSize
        | ConfigChanges.ScreenLayout
        | ConfigChanges.UiMode
        | ConfigChanges.FontScale)]
public sealed class MainActivity : AwAUIActivity
{
    private AppDatabase? _database;
    private bool _initialized;

    /// <inheritdoc />
    protected override Node CreateMainView(AppHostContext context)
    {
        ShadcnTheme.Register();
        InitializeStore();
        return new Verikey.App.Pages.Root();
    }

    /// <inheritdoc />
    protected override void Configure(AndroidAppBuilder builder)
    {
        // AwAUI 的 Android 宿主不提供开发工具面板开关，保持默认配置。
    }

    /// <inheritdoc />
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        ApplySystemDarkMode();
        ApplySafeAreaLayout();
        RegisterScreenCaptureWatcher();
    }

    /// <inheritdoc />
    protected override void OnPause()
    {
        base.OnPause();
        if (_initialized && Verikey.App.AppStore.Instance.ShouldLockOnPause)
        {
            Verikey.App.AppStore.Instance.LockNow();
        }
    }

    /// <inheritdoc />
    protected override void OnResume()
    {
        base.OnResume();
        ApplySystemDarkMode();
        ApplySafeAreaLayout();
    }

    /// <summary>
    /// 让内容避开状态栏与导航栏：边到边布局下页面底部的按钮会被导航栏遮住而无法点击，
    /// 这里改回由系统裁剪内容区域。
    /// </summary>
    private void ApplySafeAreaLayout()
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(30))
        {
            return;
        }

#pragma warning disable CA1422
        Window?.SetDecorFitsSystemWindows(true);
#pragma warning restore CA1422
    }

    /// <inheritdoc />
    protected override void OnDestroy()
    {
        _database?.Dispose();
        _database = null;
        base.OnDestroy();
    }

    /// <summary>初始化全局状态中枢：打开数据库、注入平台服务、恢复锁定状态。</summary>
    private void InitializeStore()
    {
        Verikey.App.AppStore store = Verikey.App.AppStore.Instance;

        store.Biometric = new AndroidBiometricService(this);
        store.ScreenSecurity = new AndroidScreenSecurityService(this);
        store.Scanner = new AndroidQrScanner(this);
        store.FileStore = new AndroidSafFileStore(this);
        store.Http = new HttpClient();
        store.ClipboardWriter = WriteClipboardAsync;
        store.ClipboardReader = ReadClipboardAsync;
        store.ExitApp = ExitApplication;

        string databasePath = System.IO.Path.Combine(
            System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData),
            "verikey.db");
        _database = AppDatabase.Open(databasePath);

        try
        {
            store.InitializeAsync(_database, new AndroidSecureStorage(this)).GetAwaiter().GetResult();
            _initialized = true;
        }
        catch (Exception ex)
        {
            store.ShowNotice($"初始化失败：{ex.Message}", true);
        }
    }

    /// <summary>把系统深色状态同步给状态中枢（仅「跟随系统」模式下生效）。</summary>
    private void ApplySystemDarkMode()
    {
        global::Android.Content.Res.UiMode uiMode = Resources?.Configuration?.UiMode
            ?? global::Android.Content.Res.UiMode.NightUndefined;
        bool dark = (uiMode & global::Android.Content.Res.UiMode.NightMask)
            == global::Android.Content.Res.UiMode.NightYes;
        Verikey.App.AppStore.Instance.SetSystemDarkMode(dark);
    }

    /// <summary>
    /// Android 14 起可以感知截屏与录屏行为，这里注册回调并在发生时提示用户。
    /// </summary>
    private void RegisterScreenCaptureWatcher()
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(34))
        {
            return;
        }

        try
        {
            RegisterScreenCaptureCallback(
                new MainThreadExecutor(),
                new ScreenCaptureCallback(this));
        }
        catch (Exception)
        {
            // 部分设备或厂商系统不支持该回调，忽略即可。
        }
    }

    /// <summary>关闭当前 Activity 并结束进程。</summary>
    private void ExitApplication()
    {
        Finish();
        global::Android.OS.Process.KillProcess(global::Android.OS.Process.MyPid());
    }

    /// <summary>写入剪贴板。</summary>
    private Task<bool> WriteClipboardAsync(string text)
    {
        try
        {
            ClipboardManager? manager = (ClipboardManager?)GetSystemService(global::Android.Content.Context.ClipboardService);
            if (manager is null)
            {
                return Task.FromResult(false);
            }

            manager.PrimaryClip = ClipData.NewPlainText("Verikey", text);
            return Task.FromResult(true);
        }
        catch (Exception)
        {
            return Task.FromResult(false);
        }
    }

    /// <summary>读取剪贴板文本。</summary>
    private Task<string?> ReadClipboardAsync()
    {
        try
        {
            ClipboardManager? manager = (ClipboardManager?)GetSystemService(global::Android.Content.Context.ClipboardService);
            ClipData? clip = manager?.PrimaryClip;
            if (clip is null || clip.ItemCount == 0)
            {
                return Task.FromResult<string?>(null);
            }

            global::Android.Content.ClipData.Item? item = clip.GetItemAt(0);
            return Task.FromResult<string?>(item?.CoerceToText(this)?.ToString());
        }
        catch (Exception)
        {
            return Task.FromResult<string?>(null);
        }
    }

    /// <summary>把回调投递到当前（主）线程执行。</summary>
    private sealed class MainThreadExecutor : Java.Lang.Object, Java.Util.Concurrent.IExecutor
    {
        public void Execute(Java.Lang.IRunnable? command)
        {
            command?.Run();
        }
    }

    /// <summary>截屏与录屏回调，转交给宿主提示用户。</summary>
    private sealed class ScreenCaptureCallback : Java.Lang.Object, Activity.IScreenCaptureCallback
    {
        private readonly MainActivity _activity;

        public ScreenCaptureCallback(MainActivity activity)
        {
            _activity = activity;
        }

        public void OnScreenCaptured()
        {
            _activity.RunOnUiThread(() =>
            {
                try
                {
                    Toast.MakeText(
                        _activity,
                        "检测到截屏或录屏，请注意保护验证码",
                        ToastLength.Long)?.Show();
                }
                catch (Exception)
                {
                    // 提示失败不影响主流程。
                }
            });
        }
    }
}
