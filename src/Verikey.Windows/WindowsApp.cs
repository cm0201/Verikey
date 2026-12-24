using System;
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;
using AwAUI;
using AwAUI.Shadcn;
using AwAUI.UI;
using Microsoft.Win32;
using Verikey.App;
using Verikey.Core.Data.Database;
using Verikey.Windows.Services;

namespace Verikey.Windows;

/// <summary>Windows 桌面宿主初始化：注入平台服务、打开数据库、创建主视图。</summary>
public static class WindowsApp
{
    /// <summary>应用数据目录。</summary>
    public static string DataDirectory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Verikey");

    /// <summary>创建主视图并完成全局状态初始化。</summary>
    /// <param name="context">宿主上下文，提供剪贴板与文件选择器等平台服务。</param>
    public static Node CreateMainView(AppHostContext context)
    {
        ShadcnTheme.Register();
        Directory.CreateDirectory(DataDirectory);

        AppStore store = AppStore.Instance;
        WindowsSecureStorage storage = new(Path.Combine(DataDirectory, "secure.dat"));
        store.Storage = storage;
        store.Http = new HttpClient();
        store.Biometric = new WindowsBiometricService(Path.Combine(DataDirectory, "biometric.dat"));
        store.ScreenSecurity = new WindowsScreenSecurityService();
        store.FileStore = new WindowsSafFileStore(context.Platform.StorageProvider!);
        store.ClipboardWriter = text => WriteClipboardAsync(context, text);
        store.ClipboardReader = () => ReadClipboardAsync(context);
        store.ExitApp = () =>
        {
            global::AwAUI.UI.Application? application = global::AwAUI.UI.Application.Current;
            global::AwAUI.UI.ApplicationLifetime? lifetime = application?.Lifetime;
            lifetime?.Shutdown(0);
        };
        store.SetSystemDarkMode(IsSystemDarkMode());

        AppDatabase database = AppDatabase.Open(Path.Combine(DataDirectory, "verikey.db"));
        try
        {
            store.InitializeAsync(database, storage).GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            store.ShowNotice($"初始化失败：{ex.Message}", true);
        }

        return new Verikey.App.Pages.Root();
    }

    /// <summary>写入剪贴板。</summary>
    private static async Task<bool> WriteClipboardAsync(AppHostContext context, string text)
    {
        try
        {
            await context.Platform!.Clipboard!.SetTextAsync(text).ConfigureAwait(false);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>读取剪贴板文本。</summary>
    private static async Task<string?> ReadClipboardAsync(AppHostContext context)
    {
        try
        {
            return await context.Platform!.Clipboard!.GetTextAsync().ConfigureAwait(false);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>读取系统深色偏好（注册表 Personalize\AppsUseLightTheme）。</summary>
    private static bool IsSystemDarkMode()
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            if (key?.GetValue("AppsUseLightTheme") is int light)
            {
                return light == 0;
            }
        }
        catch (Exception)
        {
            // 读取失败时按浅色处理。
        }

        return false;
    }
}
