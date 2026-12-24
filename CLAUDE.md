# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## 项目是什么

Verikey：TOTP 两步验证器。用 C# + [AwAUI](https://awaui.com/docs) 框架重新实现 Flutter 版 Verikey（原项目在 `F:\_VibeCoding\Authenticator`），当前目标是 Android，桌面端为实验性宿主。

核心是**离线优先的加密金库**：条目密钥永不明文落盘，主密码经 Argon2id 派生后只用于包裹一把随机 DEK。

## 构建与测试命令

前置：.NET SDK 11.0.101（`global.json` 已固定）、Android workload（已装）、Android SDK 在 `C:\Android`、JDK 17。

```bash
dotnet build Verikey.slnx                      # 构建解决方案
dotnet test Verikey.slnx                       # 运行全部单元测试（23 项）
dotnet test Verikey.slnx --filter "FullyQualifiedName~QrCodeTests"   # 只跑某个测试类
dotnet test Verikey.slnx --filter "FullyQualifiedName~SmAead_与原版一致"  # 只跑单个测试方法

# Android APK
dotnet build src/Verikey.Android/Verikey.Android.csproj -t:Rebuild
# 产物：src/Verikey.Android/bin/Debug/net10.0-android/com.hugo.verikey-Signed.apk

# Windows 桌面程序（该项目尚未加入 Verikey.slnx，必须单独构建）
dotnet publish src/Verikey.Windows/Verikey.Windows.csproj -c Release -r win-x64
```

注意：

- `src/Verikey.Windows/Verikey.Windows.csproj` **不在** `Verikey.slnx` 里，改动 Windows 端后要单独构建验证。
- `awaui` CLI 本机未安装，`.awaui` 的校验靠编译期诊断：`.awaui` 标记文件在 `dotnet build` 时生成代码并报行列号错误，构建失败即标记有问题。
- Android SDK 路径写在 `src/Verikey.Android/Verikey.Android.csproj` 的 `AndroidSdkDirectory`，换机器只改这一处。
- 无 `awaui check`；官方文档推荐的 `awaui check && dotnet build && dotnet test` 在本机退化为 `dotnet build && dotnet test`。

## 分层架构

四个项目，依赖方向严格单向：`Verikey.Core` ← `Verikey.App` ← {`Verikey.Android`, `Verikey.Windows`}。

| 项目 | 职责 | 关键约束 |
| --- | --- | --- |
| `src/Verikey.Core` | 领域层：国密加密、TOTP、SQLite、备份与同步 | 不引用任何 UI 框架，可被单独单测 |
| `src/Verikey.App` | 共享 UI 层 + 全局状态中枢 `AppStore` | 界面用 `.awaui` 声明式标记写；Android 与 Windows 共用同一套页面 |
| `src/Verikey.Android` | Android 宿主 | KeyStore、生物识别、SAF、相机扫码、截屏检测 |
| `src/Verikey.Windows` | Windows 宿主 | DPAPI、Windows Hello、文件夹选择器 |

`tools/ApiDump` 是反射探测工具，用于离线核实 AwAUI 真实 API（`dotnet run -- <关键字>`，硬编码 NuGet 路径 `E:\_NuGetPackages`）。

### 状态中枢：AppStore

`src/Verikey.App/AppStore.cs` 是唯一的全局单例（`AppStore.Instance`），持有全部服务与 `State<T>` 响应式状态，页面直接读写而不是层层传参。

- 路由是 `AppRoute` 枚举 + `RouteParam`（待编辑条目 id）两个状态，由 `Root.awaui` 的 if/else 链分发页面。
- 平台能力（`IBiometricService`、`IScreenSecurityService`、`IQrScanner`、`ISafFileStore`、`ISecureStorage`、剪贴板读写、退出应用）由宿主在启动时注入，Core 与 App 层只定义接口。
- **每帧状态更新必须不可变**：直接改集合成员不会触发重绘，要整体替换 `State<T>.Value`。
- 倒计时由根页面 `Root.awaui` 的 `UIClock` 每秒推进 `AppStore.AdvanceTick()`，条目卡片自己订阅 `Tick` 事件刷新，不要每 tick 重建整棵组件树。

### 加密模型

- 主密码 → Argon2id → KEEK；KEEK 只用于 wrap/unwrap 32 字节随机 DEK（AAD 命名空间 `WrapV3`）。
- DEK 永不变：改主密码只是重新 wrap 一次，O(1)，不触碰任何条目密文（见 `LockService.ChangeMasterPasswordAsync`）。
- 条目密钥：SM4-CTR + HMAC-SM3 自研 AEAD（AAD 为条目 id，见 `SmAead` / `AadNamespace`）。
- 生物识别通道单独一条：AES-256-GCM，密钥留在 AndroidKeyStore（auth-per-use + `CryptoObject`），只 wrap DEK。
- 解锁失败 5 次后指数冻结（30s×2^(n-5)，上限 300s）。
- 领域层一律用 `Result<T>` 返回成败（`src/Verikey.Core/Utils/Result.cs`），不要用异常表达正常流程。

### 数据层

- SQLite，schema 版本 5（`AppDatabase`）。迁移靠 `PRAGMA user_version` 逐版本推进，缺列用 `ALTER TABLE` 幂等补齐。
- 表：`entries`（含 `deleted_at` 软删标记）、`backup_history`。
- 删除一律软删（tombstone），删除信息靠同步传播。
- 备份信封：`{version, appVersion, createdAt, cipher:{algorithm, nonce}, payload}`，version 3。
- 同步是三向 set-merge（GitHub / Gitee / 本机目录），拉远端 → 差分 → 写本地 → 推合并结果；无变更时不写不推。实现见 `SyncService` 与 `BackupRepository`。

## AwAUI 标记规范（重要）

本项目用 AwAUI 0.3.10 的 `.awaui` 标记语法写 UI。以下规则踩过坑，必须遵守：

- 内置元素只有 `div, text, span, img, input, textarea, svg`；没有 `p`、`h1`、原生 `button`。
- 内置元素用小写 `class`；C# 组件与 `.awaui` 组件用 PascalCase `Class`（`<Card Class="p-4">`）。两者不可互换。
- 图标：`<Icon Document="@LucideIcons.Plus" Size="16px" />`。没有 `LucideIcon` 组件，也不接受字符串图标名。
- `@foreach` 必须给 `@key`，否则重排时焦点/状态会丢（见 `Vault.awaui` 的 `<OtpCard @key="item.Id">`）。
- 样式写在页面底部的 `<style>` 块内（scoped CSS），不要外链 CSS 文件。
- `@using` 集中在 `src/Verikey.App/_Imports.awaui`；页面顶部用 `@namespace Verikey.App.Pages`。
- 页面组件名由 `Verikey.App.csproj` 的 `AwAUIMarkupNamespaces` 决定（`Verikey.App.Components;Verikey.App.Pages`）。
- 平台无关代码不要用 `TopLevel`，平台能力走注入。

### 需要框架文档时

AwAUI 提供了给 AI 用的上下文端点，按需取用（**不要用 `curl ... -o CLAUDE.md`，那会覆盖本文件**）：

- 规则总纲（约 6K token）：`https://awaui.com/llms/rules.txt`
- 专题包：`/llms/quickstart.txt`、`/llms/csharp.txt`、`/llms/platforms.txt`、`/llms/shadcn.txt`
- 任意文档页加 `.md` 后缀即得 markdown
- 中文内容在 URL 后加 `?locale=zh-CN`
- 机器可读接口：`/api/v1/ai/packs`、`/api/v1/components`、`/api/v1/docs/search?q=`

用 WebFetch 抓取上述地址即可，不要把 `/llms-full.txt`（约 26 万 token）整体读进来。

## 本机验证能力的边界

改动完成后通常只能做到「构建 + 单元测试 + 静态审查」，理由如下：

- 没有 Android 真机，`C:\Android` 下没有 system-images，BIOS 未开虚拟化 → Android 端改动无法运行验证。
- 桌面窗口抓不到画面（截屏只得壁纸）→ 桌面端 UI 改动没有可视证据。
- 因此 `.awaui` 页面的排版与交互效果必须交由人工在设备/桌面端确认；不要声称"已验证 UI"。
- `.awaui` 只能做编译期校验，`@onscroll` / `@ref` 之类只保证能编译，不保证行为正确。

已知遗留问题集中在 `TASKS.md`（滚动容器布局、真机回归清单、发布验证等），改动前先看该文件。

## 测试

`tests/Verikey.Core.Tests` 只覆盖领域层（xunit）。`tools/vectors.json` 是由 Dart 原版生成的权威跨语言互操作向量，测试直接断言与原版一致——改动加密、Base32、TOTP、Argon2id、SM3/SM4 时必须让这些测试继续通过，不要用"新实现也对"绕过。

测试方法名与注释用中文。

## 代码风格

- 所有注释、XML 文档、异常与日志文案用中文；标识符用英文。
- 公开成员需要 XML 文档注释（`<summary>` / `<param>` / `<returns>`），项目已启用 `Nullable` 与 `TreatWarningsAsErrors=false`。
- 文件头用 `using` 显式引入；`Verikey.Core` / `Verikey.App` 启用了 `ImplicitUsings`，Android 与 Windows 宿主项目则显式关闭了它。
