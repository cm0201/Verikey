# 待办任务记录

## Android 端（`src/Verikey.Android`）

当前状态：Android 端功能已按 Flutter 版补齐，解决方案构建 0 警告 0 错误，领域层单元测试 23 项全部通过。本机没有 Android 设备，也没有可用的模拟器镜像（`C:\Android` 无 system-images，BIOS 未开启虚拟化），因此下列改动只经过「构建 + 静态审查 + 单元测试」验证，需要真机回归。

已完成的补齐项：

- 生物识别改为 auth-per-use 密钥 + `BiometricPrompt.CryptoObject`（加密与解密两套流程），修复真机必然触发的 `UserNotAuthenticatedException`；启用状态不再靠解密探测。
- 添加条目的两级重复检测（同名同密钥 / 同名不同密钥 / 密钥被占用），同名不同密钥时支持原地替换。
- 扫码页：相机权限被拒时引导用户到系统设置；补充手电筒开关与前后摄像头切换。
- Android 14+ 截屏与录屏检测（`DETECT_SCREEN_CAPTURE` 权限 + `RegisterScreenCaptureCallback`），命中时提示用户。
- 引导页补齐滚动门控、「不同意并退出」与二次确认对话框。
- 同步页补齐「上次同步时间」、备份历史的增删统计与「测试连接」。
- 条目二维码、关于对话框、指纹解锁自动弹窗、防截屏仅在金库页生效。

遗留项：

1. **真机回归（高优先级）**：生物识别启用与解锁、相机扫码与手电筒/切换摄像头、SAF 目录选择与备份写入、Android 14 截屏提示、防截屏 `FLAG_SECURE` 的开关与页面切换，均需在真机上逐项验证。
2. **引导页滚动门控未经运行验证**：`@onscroll` 与 `@ref` 只通过了标记编译期校验，滚到底才放行的判定逻辑需要在真机上确认（内容装得下时是否直接放行）。
3. **二维码页未经运行验证**：二维码编码与 SVG 解析已由单元测试覆盖（可解码回原文、AwAUI 解析 0 诊断），但页面实际绘制效果未在设备上确认。

## Windows 桌面端（`src/Verikey.Windows`）

当前状态：桌面宿主已打通，编译 0 警告 0 错误，窗口可启动，SQLite 库与 DPAPI 存储目录正常创建。以下为遗留项。

1. **滚动容器把底部按钮顶出可视范围（高优先级）**
   - 现象：引导页底部的按钮在多数情况下被裁到窗口外，用户无法点击；同一份二进制不同次启动表现不一致（有时可见、有时被裁）。
   - 已尝试：在 `Onboarding.awaui` 的 `.page`、`.scroll` 上加 `min-height: 0`（改动已保留），只能部分缓解，未根治。
   - 推测原因：AwAUI 的 flex 布局在长文本完成测量后没有重新收缩 flex item，滚动容器高度仍按内容高度计算，`overflow: auto` 未把内容裁到视口内。
   - 后续：核实 AwAUI 布局引擎对 `overflow: auto` 容器的最小尺寸规则与重排触发时机；必要时放弃 flex 撑开写法，改用显式高度 + 引擎滚动，或采用 AwAUI 官方推荐的滚动容器写法。
   - 注：引导页已改为「滚动到底才能同意」的双按钮结构，该问题需要在新结构上重新复核。

2. **未加入解决方案**：`src/Verikey.Windows/Verikey.Windows.csproj` 尚未加入 `Verikey.slnx`，暂以独立项目构建。

3. **系统主题变化未实时监听**：当前只在启动时读一次注册表 `Software\Microsoft\Windows\CurrentVersion\Themes\Personalize\AppsUseLightTheme`，需接入 `IAppearancePreference.PrefersDarkChanged`。

4. **Release 发布未验证**：目前只有 Debug 跑通，需验证 `dotnet publish src/Verikey.Windows -c Release -r win-x64`（含裁剪/AOT 兼容性）。

5. **二维码扫码在 Windows 端无平台实现**：`AppStore.Scanner` 为 null，扫码页已有空值保护，用户可改为手动粘贴 otpauth 链接。若要补齐，需实现摄像头采集 + ZXing.Net 解码。

6. **防截屏在 Windows 端无等价机制**：没有 `FLAG_SECURE` 对应能力，目前仅记录开关状态，不实际阻止截屏。

7. **其余页面的滚动区待复核**：`Vault` 列表、`Settings`、`SyncPage`、`AddEntry`、`Scan` 与引导页同构（`.page` + flex:1 + `overflow: auto`），引导页的布局问题定位清楚后需一并复核。

## 通用

8. 三个平台的明文主密码派生（Argon2id 参数）与条目密钥轮换策略尚未提供设置入口。
9. **UI 变更缺少可视验证手段**：当前会话无法抓取桌面窗口画面（截屏只得到壁纸），因此本轮 UI 改动（引导页结构、二维码页、关于对话框）只经过编译与代码审查，需人工在设备或桌面端确认排版与交互。
