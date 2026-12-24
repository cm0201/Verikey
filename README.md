# Verikey（C# / AwAUI 版）

用 [AwAUI](https://awaui.com/docs) 框架 + C# 重新实现的 TOTP 两步验证器，功能对标 Flutter 版 Verikey（`F:\_VibeCoding\Authenticator`），目标平台为 Android。

## 项目结构

| 路径 | 说明 |
| --- | --- |
| `src/Verikey.Core` | 与平台无关的领域层：SM3/SM4 国密加密、Argon2id、TOTP 生成、SQLite 数据访问、同步与备份逻辑 |
| `src/Verikey.App` | 共享 UI 层与全局状态中枢（`AppStore`），界面用 `.awaui` 声明式标记编写 |
| `src/Verikey.Android` | Android 宿主：主 Activity、KeyStore 安全存储、生物识别、SAF 文件访问、二维码扫码 |
| `src/Verikey.Windows` | Windows 桌面宿主：DPAPI 安全存储、Windows Hello 生物识别、文件夹选择器；UI 与逻辑复用 `Verikey.App` |
| `tests/Verikey.Core.Tests` | 领域层单元测试 |
| `tools/ApiDump` | 反射探测工具，用于核实 AwAUI / Android 绑动的真实 API |

## 功能对照

| 能力 | 说明 |
| --- | --- |
| TOTP 条目 | 扫码导入、手工添加、Base32 密钥、6/8 位、SHA1/256/512、自定义周期；重复条目检测并支持原地替换 |
| 条目二维码 | 每条可生成 otpauth 二维码（ZXing 编码 + AwAUI SVG 渲染），可复制链接与密钥 |
| 主密码 | Argon2id 派生，随机 DEK 包裹；解锁失败计数与递增冻结 |
| 生物识别 | Android 使用 KeyStore AES-GCM（auth-per-use 密钥 + `CryptoObject`）；进入解锁页自动弹窗 |
| 防截屏 | 金库页开启 `FLAG_SECURE`；Android 14+ 监听截屏/录屏并提示 |
| 备份与同步 | GitHub / Gitee / 本机目录三向 set-merge，软删 tombstone；同步目标可测试连接、显示上次同步时间与增删统计 |
| 其他 | 剪贴板自动清空、主题模式、自动锁定、备份历史、关于对话框、引导页滚动门控与「不同意并退出」 |

## 关键设计

- **密钥模型**：主密码经 Argon2id 派生 KEEK，KEEK 只用于包裹 32 字节随机 DEK；修改主密码只重新包裹，DEK 不变。
- **国密**：条目密钥用 SM4-CTR + HMAC-SM3 的 AEAD 模式加密；生物识别通道单独用 AES-256-GCM（密钥留在 AndroidKeyStore）。
- **备份信封**：`{version, appVersion, createdAt, cipher:{algorithm, nonce}, payload}`，版本 3。
- **同步**：GitHub / Gitee / 本机目录三向 set-merge，采用软删（tombstone）传播删除。
- **自动锁定**：宿主 Activity 进入后台立即锁定；SAF 选择器、扫码等系统级弹窗通过抑制计数避免误锁。
- **倒计时**：根页面用 `UIClock` 每秒推进，条目卡片自行订阅 `AppStore.Tick` 更新，不重建整棵组件树。
- **二维码**：Core 层用 ZXing.Net 编码成模块矩阵，再输出单条 path 的 SVG，由 AwAUI 的 `Svg` 元素按 viewBox 缩放绘制。

## 构建

前置条件：

- .NET SDK 11.0.101（`global.json` 已固定；AwAUI 标记源生成器要求 .NET 11 编译器）
- Android workload：`dotnet workload install android`
- Android SDK（`C:\Android`）与 JDK 17

```bash
# 构建全部
dotnet build Verikey.slnx

# 运行测试
dotnet test Verikey.slnx

# 产出 APK
dotnet build src/Verikey.Android/Verikey.Android.csproj -t:Rebuild
# 产物：src/Verikey.Android/bin/Debug/net10.0-android/com.hugo.verikey-Signed.apk

# 产出 Windows 桌面程序
dotnet publish src/Verikey.Windows/Verikey.Windows.csproj -c Release -r win-x64
# 产物：src/Verikey.Windows/bin/Release/net10.0-windows10.0.19041.0/win-x64/publish/
```

Android SDK 路径写在 `src/Verikey.Android/Verikey.Android.csproj` 的 `AndroidSdkDirectory` 属性中，换机器时改这一处即可。

Windows 端的数据目录为 `%LocalAppData%\Verikey`，安全存储用 DPAPI（CurrentUser）加密。

遗留问题见 [TASKS.md](TASKS.md)。
