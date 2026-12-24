using System;
using AwAUI;
using AwAUI.Desktop;
using AwAUI.Platform;

namespace Verikey.Windows;

/// <summary>Windows 桌面宿主入口。UI 与逻辑全部复用 Verikey.App，这里只负责起窗口。</summary>
public static class Program
{
    /// <summary>程序入口。</summary>
    /// <param name="args">命令行参数。</param>
    /// <returns>进程退出码。</returns>
    public static int Main(string[] args)
    {
        return AwAppBuilder.Create()
            .UseAppId("com.hugo.verikey")
            .Run(args, WindowsApp.CreateMainView, options =>
            {
                options.Title = "Verikey";
                options.Size = new Size(460, 900);
                options.Resizable = true;
                options.MinWidth = 380;
                options.MinHeight = 560;
                options.StartupLocation = WindowStartupLocation.CenterScreen;
            });
    }
}
