using AwAUI.UI;
using Verikey.Core.Data.Backup;
using Verikey.Core.Data.Database;
using Verikey.Core.Data.Models;
using Verikey.Core.Data.Repositories;
using Verikey.Core.Platform;
using Verikey.Core.Services;
using Verikey.Core.Totp;
using Verikey.Core.Utils;
using LockStatus = Verikey.Core.Services.LockState;

namespace Verikey.App;

/// <summary>页面路由。</summary>
public enum AppRoute
{
    /// <summary>首次使用说明。</summary>
    Onboarding,

    /// <summary>设置主密码。</summary>
    Setup,

    /// <summary>解锁。</summary>
    Unlock,

    /// <summary>条目列表。</summary>
    Vault,

    /// <summary>添加条目。</summary>
    AddEntry,

    /// <summary>扫码添加。</summary>
    Scan,

    /// <summary>设置页。</summary>
    Settings,

    /// <summary>同步页。</summary>
    Sync,

    /// <summary>条目二维码页。</summary>
    QrCode,
}

/// <summary>主题模式。</summary>
public enum AppThemeMode
{
    /// <summary>跟随系统。</summary>
    System,

    /// <summary>浅色。</summary>
    Light,

    /// <summary>深色。</summary>
    Dark,
}

/// <summary>
/// 应用状态中枢。持有各项服务与全局响应式状态，
/// 页面通过 <see cref="Instance"/> 读写，避免在 .awaui 标记中层层传参。
/// </summary>
public sealed class AppStore
{
    /// <summary>安全存储中的键名：使用说明是否已完成。</summary>
    public const string KeyOnboardingDone = "onboarding.done.v1";

    /// <summary>安全存储中的键名：是否开启防截屏。</summary>
    public const string KeyScreenSecurity = "settings.screen_security.v1";

    /// <summary>安全存储中的键名：离开应用时是否自动锁定。</summary>
    public const string KeyAutoLock = "settings.auto_lock.v1";

    /// <summary>安全存储中的键名：主题模式。</summary>
    public const string KeyThemeMode = "settings.theme_mode.v1";

    /// <summary>安全存储中的键名：复制后是否自动清空剪贴板。</summary>
    public const string KeyClipboardAutoClear = "settings.clipboard_auto_clear.v1";

    /// <summary>安全存储中的键名：剪贴板自动清空延迟（秒）。</summary>
    public const string KeyClipboardClearSeconds = "settings.clipboard_clear_seconds.v1";

    private static readonly Lazy<AppStore> LazyInstance = new(() => new AppStore());

    /// <summary>全局单例。</summary>
    public static AppStore Instance => LazyInstance.Value;

    /// <summary>解锁状态。</summary>
    public State<LockStatus> LockState { get; } = new(LockStatus.SetupRequired);

    /// <summary>当前路由。</summary>
    public State<AppRoute> Route { get; } = new(AppRoute.Onboarding);

    /// <summary>当前路由的附加参数，例如待编辑的条目 id。</summary>
    public State<string?> RouteParam { get; } = new((string?)null);

    /// <summary>条目列表。</summary>
    public State<IReadOnlyList<EntryItem>> Entries { get; } = new(Array.Empty<EntryItem>());

    /// <summary>搜索关键字。</summary>
    public State<string> SearchText { get; } = new(string.Empty);

    /// <summary>顶部提示信息；null 表示无提示。</summary>
    public State<string?> Notice { get; } = new((string?)null);

    /// <summary>提示的错误级别。</summary>
    public State<bool> NoticeIsError { get; } = new(false);

    /// <summary>是否有正在进行的耗时操作。</summary>
    public State<bool> Busy { get; } = new(false);

    /// <summary>生物识别是否已启用。</summary>
    public State<bool> BiometricEnabled { get; } = new(false);

    /// <summary>生物识别是否可用。</summary>
    public State<bool> BiometricAvailable { get; } = new(false);

    /// <summary>生物识别状态描述。</summary>
    public State<string> BiometricStatusText { get; } = new("未启用");

    /// <summary>冻结剩余秒数。</summary>
    public State<int> LockoutRemaining { get; } = new(0);

    /// <summary>连续解锁失败次数。</summary>
    public State<int> FailedAttempts { get; } = new(0);

    /// <summary>是否开启防截屏。</summary>
    public State<bool> ScreenSecurityEnabled { get; } = new(false);

    /// <summary>离开应用时是否自动锁定。</summary>
    public State<bool> AutoLockEnabled { get; } = new(true);

    /// <summary>是否使用深色主题。</summary>
    public State<bool> DarkMode { get; } = new(false);

    /// <summary>主题模式：跟随系统 / 浅色 / 深色。</summary>
    public State<AppThemeMode> ThemeMode { get; } = new(AppThemeMode.System);

    /// <summary>复制验证码后是否自动清空剪贴板。</summary>
    public State<bool> ClipboardAutoClear { get; } = new(true);

    /// <summary>剪贴板自动清空延迟（秒）。</summary>
    public State<int> ClipboardClearSeconds { get; } = new(30);

    /// <summary>已配置的同步目标。</summary>
    public State<IReadOnlyList<SyncTarget>> SyncTargets { get; } = new(Array.Empty<SyncTarget>());

    /// <summary>选中的同步目标 id。</summary>
    public State<string?> SelectedTargetId { get; } = new((string?)null);

    /// <summary>同步是否正在进行。</summary>
    public State<bool> SyncInProgress { get; } = new(false);

    /// <summary>最近一次同步的结果摘要。</summary>
    public State<string?> SyncSummary { get; } = new((string?)null);

    /// <summary>备份历史记录。</summary>
    public State<IReadOnlyList<BackupRecord>> SyncHistory { get; } = new(Array.Empty<BackupRecord>());

    /// <summary>解锁服务。</summary>
    public LockService? LockService { get; set; }

    /// <summary>条目仓储。</summary>
    public EntriesRepository? EntriesRepository { get; set; }

    /// <summary>备份仓储。</summary>
    public BackupRepository? BackupRepository { get; set; }

    /// <summary>备份历史访问对象。</summary>
    public BackupHistoryDao? HistoryDao { get; set; }

    /// <summary>安全存储。</summary>
    public ISecureStorage? Storage { get; set; }

    /// <summary>生物识别通道。</summary>
    public IBiometricService? Biometric { get; set; }

    /// <summary>防截屏控制。</summary>
    public IScreenSecurityService? ScreenSecurity { get; set; }

    /// <summary>二维码扫描器。</summary>
    public IQrScanner? Scanner { get; set; }

    /// <summary>HTTP 客户端，用于 GitHub / Gitee 同步。</summary>
    public HttpClient? Http { get; set; }

    /// <summary>本地文件目录访问。</summary>
    public ISafFileStore? FileStore { get; set; }

    /// <summary>当前主密钥（DEK）；未解锁时为 null。</summary>
    public byte[]? MasterKey => LockService?.DerivedKey;

    /// <summary>剪贴板写入器，由平台层注入。</summary>
    public Func<string, Task<bool>>? ClipboardWriter { get; set; }

    /// <summary>剪贴板读取器，由平台层注入。</summary>
    public Func<Task<string?>>? ClipboardReader { get; set; }

    /// <summary>退出应用，由平台层注入。</summary>
    public Action? ExitApp { get; set; }

    /// <summary>每秒倒计时推进时触发，供页面订阅。</summary>
    public event Action? Tick;

    /// <summary>主题发生变化时触发，参数为是否使用深色。</summary>
    public event Action<bool>? ThemeChanged;

    private int _suppressPause;
    private Timer? _clipboardTimer;

    /// <summary>当前是否应使用深色主题。</summary>
    public bool IsDark => ThemeMode.Value switch
    {
        AppThemeMode.Dark => true,
        AppThemeMode.Light => false,
        _ => DarkMode.Value,
    };

    /// <summary>抑制一次自动锁定。用于 SAF 选择器、扫码等会触发宿主 Activity 暂停的行为。</summary>
    public void SuppressAutoLock()
    {
        _suppressPause++;
    }

    /// <summary>解除一次自动锁定抑制。</summary>
    public void ResumeAutoLock()
    {
        if (_suppressPause > 0)
        {
            _suppressPause--;
        }
    }

    /// <summary>宿主进入后台时是否应立即锁定。</summary>
    public bool ShouldLockOnPause => _suppressPause == 0 && AutoLockEnabled.Value;

    /// <summary>设置系统级深色状态（跟随系统时生效）。</summary>
    public void SetSystemDarkMode(bool dark)
    {
        if (DarkMode.Value == dark)
        {
            return;
        }

        DarkMode.Value = dark;
        if (ThemeMode.Value == AppThemeMode.System)
        {
            ThemeChanged?.Invoke(dark);
        }
    }

    /// <summary>启动应用：打开数据库、恢复状态、拉取条目并加载设置。</summary>
    public async Task InitializeAsync(
        AppDatabase database,
        ISecureStorage storage,
        CancellationToken cancellationToken = default)
    {
        Storage = storage;
        LockService = new LockService(storage);

        EntriesRepository = new EntriesRepository(new EntriesDao(database.Connection));
        HistoryDao = new BackupHistoryDao(database.Connection);
        BackupRepository = new BackupRepository(EntriesRepository, HistoryDao);

        await LockService.RefreshStateAsync(cancellationToken).ConfigureAwait(false);
        LockState.Value = LockService.State;

        await RefreshBiometricStateAsync(cancellationToken).ConfigureAwait(false);
        await LoadSyncTargetsAsync(cancellationToken).ConfigureAwait(false);
        await LoadSettingsAsync(cancellationToken).ConfigureAwait(false);
        await LoadSyncHistoryAsync(cancellationToken).ConfigureAwait(false);

        bool onboardingDone = await GetBoolAsync(KeyOnboardingDone, false, cancellationToken).ConfigureAwait(false);
        if (!onboardingDone)
        {
            Route.Value = AppRoute.Onboarding;
        }
        else if (LockState.Value == LockStatus.SetupRequired)
        {
            Route.Value = AppRoute.Setup;
        }
        else if (LockState.Value == LockStatus.Locked)
        {
            Route.Value = AppRoute.Unlock;
        }
        else
        {
            Route.Value = AppRoute.Vault;
            await ReloadEntriesAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>推进一秒：刷新验证码、倒计时与冻结剩余时间。</summary>
    public void AdvanceTick()
    {
        long now = TotpGenerator.CurrentUnixSeconds();
        foreach (EntryItem item in Entries.Value)
        {
            item.Refresh(now);
        }

        if (LockoutRemaining.Value > 0)
        {
            LockoutRemaining.Value -= 1;
        }

        Tick?.Invoke();
    }

    /// <summary>重新从数据库加载条目。</summary>
    public async Task ReloadEntriesAsync(CancellationToken cancellationToken = default)
    {
        if (EntriesRepository is null || MasterKey is null)
        {
            return;
        }

        List<Verikey.Core.Data.Models.TotpEntry> rows = EntriesRepository.GetEntries(MasterKey);

        long now = TotpGenerator.CurrentUnixSeconds();
        List<EntryItem> items = [];
        foreach (Verikey.Core.Data.Models.TotpEntry row in rows)
        {
            EntryItem item = new()
            {
                Id = row.Id,
                Title = row.DisplayTitle,
                AccountName = row.AccountName,
                Issuer = row.Issuer,
                Secret = row.Secret,
                Algorithm = row.Algorithm,
                Digits = row.Digits,
                Period = row.Period,
            };

            item.Refresh(now);
            items.Add(item);
        }

        Entries.Value = items;
    }

    /// <summary>按搜索关键字过滤后的条目。</summary>
    public IReadOnlyList<EntryItem> FilteredEntries()
    {
        string keyword = SearchText.Value.Trim();
        if (keyword.Length == 0)
        {
            return Entries.Value;
        }

        return Entries.Value
            .Where(e =>
                e.Title.Contains(keyword, StringComparison.OrdinalIgnoreCase)
                || e.AccountName.Contains(keyword, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }

    /// <summary>显示一条顶部提示。</summary>
    public void ShowNotice(string message, bool isError = false)
    {
        Notice.Value = message;
        NoticeIsError.Value = isError;
    }

    /// <summary>清除提示。</summary>
    public void ClearNotice()
    {
        Notice.Value = null;
    }

    /// <summary>设置主密码并进入保险库。</summary>
    public async Task<Result<bool>> SetupMasterPasswordAsync(string password)
    {
        if (LockService is null)
        {
            return Result<bool>.Fail("服务尚未初始化");
        }

        Result<byte[]> result = await LockService.SetupMasterPasswordAsync(password).ConfigureAwait(false);
        if (!result.IsSuccess)
        {
            return Result<bool>.Fail(result.Error ?? "设置失败");
        }

        LockState.Value = LockStatus.Unlocked;
        FailedAttempts.Value = 0;
        await ReloadEntriesAsync().ConfigureAwait(false);
        Route.Value = AppRoute.Vault;
        return Result<bool>.Ok(true);
    }

    /// <summary>使用主密码解锁。</summary>
    public async Task<Result<bool>> UnlockAsync(string password)
    {
        if (LockService is null)
        {
            return Result<bool>.Fail("服务尚未初始化");
        }

        Result<byte[]> result = await LockService.UnlockWithPasswordAsync(password).ConfigureAwait(false);
        if (!result.IsSuccess)
        {
            FailedAttempts.Value = LockService.FailedAttempts;
            LockoutRemaining.Value = await LockService.GetLockoutRemainingSecondsAsync().ConfigureAwait(false);
            return Result<bool>.Fail(result.Error ?? "解锁失败");
        }

        LockState.Value = LockStatus.Unlocked;
        FailedAttempts.Value = 0;
        LockoutRemaining.Value = 0;
        await ReloadEntriesAsync().ConfigureAwait(false);
        Route.Value = AppRoute.Vault;
        return Result<bool>.Ok(true);
    }

    /// <summary>使用生物识别解锁。</summary>
    public async Task<Result<bool>> UnlockWithBiometricAsync()
    {
        if (LockService is null || Biometric is null)
        {
            return Result<bool>.Fail("生物识别不可用");
        }

        try
        {
            byte[] dek = await Biometric.UnlockAsync().ConfigureAwait(false);
            Result<byte[]> result = await LockService.AcceptExternalDekAsync(dek).ConfigureAwait(false);
            if (!result.IsSuccess)
            {
                return Result<bool>.Fail(result.Error ?? "生物识别解锁失败");
            }

            LockState.Value = LockStatus.Unlocked;
            FailedAttempts.Value = 0;
            await ReloadEntriesAsync().ConfigureAwait(false);
            Route.Value = AppRoute.Vault;
            return Result<bool>.Ok(true);
        }
        catch (BiometricException ex)
        {
            return Result<bool>.Fail(ex.Message);
        }
    }

    /// <summary>立即锁定：清零 DEK、清空条目并回到解锁页。</summary>
    public void LockNow()
    {
        LockService?.Lock();
        LockState.Value = LockStatus.SetupRequired;
        Entries.Value = Array.Empty<EntryItem>();
        SearchText.Value = string.Empty;

        if (LockService is not null && LockService.State != LockStatus.SetupRequired)
        {
            LockState.Value = LockStatus.Locked;
        }

        Route.Value = LockState.Value == LockStatus.SetupRequired ? AppRoute.Setup : AppRoute.Unlock;
    }

    /// <summary>刷新生物识别状态。</summary>
    public async Task RefreshBiometricStateAsync(CancellationToken cancellationToken = default)
    {
        if (Biometric is null)
        {
            BiometricAvailable.Value = false;
            BiometricEnabled.Value = false;
            BiometricStatusText.Value = "指纹不可用";
            return;
        }

        BiometricAvailability availability = await Biometric.IsAvailableAsync(cancellationToken).ConfigureAwait(false);
        BiometricAvailable.Value = availability.Available && availability.Enrolled;

        bool enabled = await Biometric.IsEnabledAsync(cancellationToken).ConfigureAwait(false);
        BiometricEnabled.Value = enabled;

        BiometricStatusText.Value = enabled
            ? "已启用"
            : availability.Status switch
            {
                BiometricStatus.NoHardware => "此设备无指纹硬件",
                BiometricStatus.NoneEnrolled => "系统未录入指纹，请到系统设置录入后再开启",
                BiometricStatus.HardwareUnavailable => "指纹硬件暂不可用",
                BiometricStatus.SecurityUpdateRequired => "等待系统安全更新",
                _ => "未启用",
            };
    }

    /// <summary>开启生物识别通道。</summary>
    public async Task<Result<bool>> EnableBiometricAsync()
    {
        if (Biometric is null)
        {
            return Result<bool>.Fail("生物识别不可用");
        }

        if (MasterKey is null)
        {
            return Result<bool>.Fail("未解锁");
        }

        try
        {
            await Biometric.EnableAsync(MasterKey).ConfigureAwait(false);
        }
        catch (BiometricException ex)
        {
            return Result<bool>.Fail(ex.Message);
        }

        await RefreshBiometricStateAsync().ConfigureAwait(false);
        return Result<bool>.Ok(true);
    }

    /// <summary>关闭生物识别通道。</summary>
    public async Task<Result<bool>> DisableBiometricAsync()
    {
        if (Biometric is null)
        {
            return Result<bool>.Fail("生物识别不可用");
        }

        await Biometric.DisableAsync().ConfigureAwait(false);
        await RefreshBiometricStateAsync().ConfigureAwait(false);
        return Result<bool>.Ok(true);
    }

    /// <summary>修改主密码。</summary>
    public async Task<Result<bool>> ChangePasswordAsync(string newPassword)
    {
        if (LockService is null)
        {
            return Result<bool>.Fail("服务尚未初始化");
        }

        Result<bool> result = await LockService.ChangeMasterPasswordAsync(newPassword).ConfigureAwait(false);
        return result;
    }

    /// <summary>读取已保存的同步目标列表。</summary>
    public async Task LoadSyncTargetsAsync(CancellationToken cancellationToken = default)
    {
        if (Storage is null)
        {
            return;
        }

        string? json = await Storage.GetStringAsync(SyncTargetStore.Key, cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrEmpty(json))
        {
            SyncTargets.Value = Array.Empty<SyncTarget>();
            return;
        }

        try
        {
            SyncTargets.Value = SyncTargetStore.Deserialize(json);
        }
        catch (System.Text.Json.JsonException)
        {
            SyncTargets.Value = Array.Empty<SyncTarget>();
        }
    }

    /// <summary>保存同步目标列表。</summary>
    public async Task SaveSyncTargetsAsync(IReadOnlyList<SyncTarget> targets, CancellationToken cancellationToken = default)
    {
        if (Storage is null)
        {
            return;
        }

        SyncTargets.Value = targets;
        await Storage.SetStringAsync(SyncTargetStore.Key, SyncTargetStore.Serialize(targets), cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>新增一个同步目标。</summary>
    public async Task<Result<bool>> AddSyncTargetAsync(SyncTarget target)
    {
        if (target is null)
        {
            return Result<bool>.Fail("同步目标无效");
        }

        List<SyncTarget> targets = [.. SyncTargets.Value];
        if (targets.Any(t => t.Id == target.Id))
        {
            targets.RemoveAll(t => t.Id == target.Id);
        }

        targets.Add(target);
        await SaveSyncTargetsAsync(targets).ConfigureAwait(false);
        SelectedTargetId.Value = target.Id;
        return Result<bool>.Ok(true);
    }

    /// <summary>删除一个同步目标。</summary>
    public async Task RemoveSyncTargetAsync(string id)
    {
        List<SyncTarget> targets = [.. SyncTargets.Value];
        targets.RemoveAll(t => t.Id == id);
        await SaveSyncTargetsAsync(targets).ConfigureAwait(false);

        if (SelectedTargetId.Value == id)
        {
            SelectedTargetId.Value = targets.Count > 0 ? targets[0].Id : null;
        }
    }

    /// <summary>读取备份历史。</summary>
    public async Task LoadSyncHistoryAsync(CancellationToken cancellationToken = default)
    {
        if (HistoryDao is null)
        {
            return;
        }

        SyncHistory.Value = HistoryDao.GetRecent(50);
    }

    /// <summary>执行一次同步。</summary>
    public async Task<Result<string>> SyncAsync(CancellationToken cancellationToken = default)
    {
        if (SyncInProgress.Value)
        {
            return Result<string>.Fail("同步正在进行中");
        }

        SyncTarget? target = SelectedTarget;
        if (target is null)
        {
            return Result<string>.Fail("未选择同步目标");
        }

        if (MasterKey is null)
        {
            return Result<string>.Fail("未解锁");
        }

        SyncService service = new(BackupRepository!, EntriesRepository!, CreateClient);
        SyncInProgress.Value = true;
        try
        {
            Result<SyncResult> result = await service.SyncAsync(target, MasterKey, cancellationToken).ConfigureAwait(false);
            if (!result.IsSuccess)
            {
                SyncSummary.Value = result.Error;
                await LoadSyncHistoryAsync(cancellationToken).ConfigureAwait(false);
                return Result<string>.Fail(result.Error ?? "同步失败");
            }

            SyncResult summary = result.Value!;
            string text = FormatSyncSummary(summary);
            SyncSummary.Value = text;
            await ReloadEntriesAsync(cancellationToken).ConfigureAwait(false);
            await LoadSyncHistoryAsync(cancellationToken).ConfigureAwait(false);
            return Result<string>.Ok(text);
        }
        finally
        {
            SyncInProgress.Value = false;
        }
    }

    /// <summary>测试指定同步目标的连通性，不改动任何数据。</summary>
    public async Task<Result<string>> TestSyncTargetAsync(SyncTarget target, CancellationToken cancellationToken = default)
    {
        if (target is null)
        {
            return Result<string>.Fail("未选择同步目标");
        }

        ISyncTargetClient client;
        try
        {
            client = CreateClient(target);
        }
        catch (SyncException ex)
        {
            return Result<string>.Fail(ex.Message);
        }

        try
        {
            SyncConnectionResult result = await client.TestConnectionAsync(target, cancellationToken).ConfigureAwait(false);
            return result.Success
                ? Result<string>.Ok(result.Message)
                : Result<string>.Fail(result.Message);
        }
        catch (HttpRequestException ex)
        {
            return Result<string>.Fail($"网络请求失败: {ex.Message}");
        }
        catch (TaskCanceledException)
        {
            return Result<string>.Fail("网络超时");
        }
    }

    /// <summary>把同步差分格式化为界面文案。</summary>
    public static string FormatSyncSummary(SyncResult result)
    {
        return $"同步成功：下载新增 {result.Added} / 下载覆盖 {result.RemoteUpdated} / 远端删除 {result.RemoteDeleted} / 本地删除 {result.LocalDeleted} / 上传 {result.LocalUpdated}";
    }

    /// <summary>当前选中的同步目标。</summary>
    public SyncTarget? SelectedTarget =>
        SyncTargets.Value.FirstOrDefault(t => t.Id == SelectedTargetId.Value)
        ?? SyncTargets.Value.FirstOrDefault();

    /// <summary>添加条目前的重复检查结果。</summary>
    public enum DuplicateCheck
    {
        /// <summary>没有重复。</summary>
        None,

        /// <summary>已存在同名条目且密钥完全相同。</summary>
        SameNameSameSecret,

        /// <summary>已存在同名条目但密钥不同，可以选择替换。</summary>
        SameNameDifferentSecret,

        /// <summary>相同密钥已被其他条目占用。</summary>
        SecretUsedElsewhere,
    }

    /// <summary>检查待添加条目是否与已有条目重复。</summary>
    /// <param name="issuer">签发方。</param>
    /// <param name="accountName">账户名。</param>
    /// <param name="secretBase32">Base32 密钥。</param>
    /// <param name="ignoreId">需要忽略的条目 ID（编辑自身时传入）。</param>
    /// <returns>重复检查结果。</returns>
    public DuplicateCheck CheckDuplicate(
        string issuer,
        string accountName,
        string secretBase32,
        string? ignoreId = null)
    {
        byte[] secret;
        try
        {
            secret = Verikey.Core.Crypto.Base32.Decode(secretBase32);
        }
        catch (FormatException)
        {
            return DuplicateCheck.None;
        }

        string issuerKey = issuer.Trim();
        string accountKey = accountName.Trim();

        EntryItem? sameName = null;
        EntryItem? sameSecret = null;

        foreach (EntryItem item in Entries.Value)
        {
            if (ignoreId is not null && item.Id == ignoreId)
            {
                continue;
            }

            bool nameMatches = string.Equals(item.Title, issuerKey, StringComparison.OrdinalIgnoreCase)
                && string.Equals(item.AccountName, accountKey, StringComparison.OrdinalIgnoreCase);

            if (nameMatches && sameName is null)
            {
                sameName = item;
            }

            if (sameSecret is null && item.Secret.AsSpan().SequenceEqual(secret))
            {
                sameSecret = item;
            }
        }

        if (sameName is not null)
        {
            return sameName.Secret.AsSpan().SequenceEqual(secret)
                ? DuplicateCheck.SameNameSameSecret
                : DuplicateCheck.SameNameDifferentSecret;
        }

        return sameSecret is not null ? DuplicateCheck.SecretUsedElsewhere : DuplicateCheck.None;
    }

    /// <summary>查找与给定签发方、账户名相同的已有条目。</summary>
    /// <param name="issuer">签发方。</param>
    /// <param name="accountName">账户名。</param>
    /// <param name="ignoreId">需要忽略的条目 ID。</param>
    /// <returns>命中的条目；没有则返回 null。</returns>
    public EntryItem? FindSameNameEntry(string issuer, string accountName, string? ignoreId = null)
    {
        string issuerKey = issuer.Trim();
        string accountKey = accountName.Trim();

        foreach (EntryItem item in Entries.Value)
        {
            if (ignoreId is not null && item.Id == ignoreId)
            {
                continue;
            }

            if (string.Equals(item.Title, issuerKey, StringComparison.OrdinalIgnoreCase)
                && string.Equals(item.AccountName, accountKey, StringComparison.OrdinalIgnoreCase))
            {
                return item;
            }
        }

        return null;
    }

    /// <summary>把重复检查结果翻译成提示文案。</summary>
    /// <param name="check">检查结果。</param>
    /// <param name="issuer">签发方。</param>
    /// <param name="accountName">账户名。</param>
    /// <returns>提示文案。</returns>
    public static string DescribeDuplicate(DuplicateCheck check, string issuer, string accountName)
    {
        string label = $"{issuer.Trim()}・{accountName.Trim()}";
        return check switch
        {
            DuplicateCheck.SameNameSameSecret => $"已存在同名条目（{label}），且密钥相同，未添加",
            DuplicateCheck.SameNameDifferentSecret => $"已存在同名条目（{label}），请改用编辑功能替换其密钥",
            DuplicateCheck.SecretUsedElsewhere => "相同密钥已存在于其他条目，未添加",
            _ => string.Empty,
        };
    }

    /// <summary>新增条目。</summary>
    public async Task<Result<bool>> AddEntryAsync(
        string issuer,
        string accountName,
        string secretBase32,
        TotpAlgorithm algorithm,
        int digits,
        int period,
        CancellationToken cancellationToken = default)
    {
        if (EntriesRepository is null || MasterKey is null)
        {
            return Result<bool>.Fail("未解锁");
        }

        byte[] secret;
        try
        {
            secret = Verikey.Core.Crypto.Base32.Decode(secretBase32);
        }
        catch (FormatException ex)
        {
            return Result<bool>.Fail(ex.Message);
        }

        if (secret.Length == 0)
        {
            return Result<bool>.Fail("密钥不能为空");
        }

        // 兜底的重复检查：防止扫码导入等路径写入重复条目。
        DuplicateCheck duplicate = CheckDuplicate(issuer, accountName, secretBase32);
        if (duplicate != DuplicateCheck.None)
        {
            return Result<bool>.Fail(DescribeDuplicate(duplicate, issuer, accountName));
        }

        DateTimeOffset now = DateTimeOffset.UtcNow;
        Verikey.Core.Data.Models.TotpEntry entry = new()
        {
            Id = EntriesRepository.NewEntryId(),
            Issuer = issuer.Trim(),
            AccountName = accountName.Trim(),
            Secret = secret,
            Algorithm = algorithm,
            Digits = digits,
            Period = period,
            SortOrder = Entries.Value.Count,
            CreatedAt = now,
            UpdatedAt = now,
        };

        EntriesRepository.Save(MasterKey, entry);
        await ReloadEntriesAsync(cancellationToken).ConfigureAwait(false);
        return Result<bool>.Ok(true);
    }

    /// <summary>更新已有条目的元信息与密钥。</summary>
    public async Task<Result<bool>> UpdateEntryAsync(
        string id,
        string issuer,
        string accountName,
        string secretBase32,
        TotpAlgorithm algorithm,
        int digits,
        int period,
        CancellationToken cancellationToken = default)
    {
        if (EntriesRepository is null || MasterKey is null)
        {
            return Result<bool>.Fail("未解锁");
        }

        List<Verikey.Core.Data.Models.TotpEntry> rows = EntriesRepository.GetEntries(MasterKey);
        Verikey.Core.Data.Models.TotpEntry? existing = rows.FirstOrDefault(e => e.Id == id);
        if (existing is null)
        {
            return Result<bool>.Fail("条目不存在");
        }

        byte[] secret;
        try
        {
            secret = Verikey.Core.Crypto.Base32.Decode(secretBase32);
        }
        catch (FormatException ex)
        {
            return Result<bool>.Fail(ex.Message);
        }

        if (secret.Length == 0)
        {
            return Result<bool>.Fail("密钥不能为空");
        }

        Verikey.Core.Data.Models.TotpEntry updated = new()
        {
            Id = existing.Id,
            Issuer = issuer.Trim(),
            AccountName = accountName.Trim(),
            Secret = secret,
            Algorithm = algorithm,
            Digits = digits,
            Period = period,
            SortOrder = existing.SortOrder,
            Tags = existing.Tags,
            CreatedAt = existing.CreatedAt,
            UpdatedAt = DateTimeOffset.UtcNow,
            DeletedAt = existing.DeletedAt,
        };

        EntriesRepository.Save(MasterKey, updated);
        await ReloadEntriesAsync(cancellationToken).ConfigureAwait(false);
        return Result<bool>.Ok(true);
    }

    /// <summary>从 otpauth:// 链接导入条目。</summary>
    public async Task<Result<bool>> ImportFromOtpAuthAsync(string uri, CancellationToken cancellationToken = default)
    {
        OtpAuthData data;
        try
        {
            data = OtpAuthUri.Parse(uri);
        }
        catch (FormatException ex)
        {
            return Result<bool>.Fail(ex.Message);
        }

        if (data.Type != OtpType.Totp)
        {
            return Result<bool>.Fail("暂只支持 TOTP 类型");
        }

        return await AddEntryAsync(
            data.Issuer,
            data.AccountName,
            Verikey.Core.Crypto.Base32.Encode(data.Secret),
            data.Algorithm,
            data.Digits,
            data.Period,
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>删除条目（软删）。</summary>
    public async Task DeleteEntryAsync(string id, CancellationToken cancellationToken = default)
    {
        if (EntriesRepository is null || MasterKey is null)
        {
            return;
        }

        EntriesRepository.SoftDelete(id, DateTimeOffset.UtcNow);
        await ReloadEntriesAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>按给定顺序重排条目。</summary>
    public async Task ReorderEntriesAsync(IReadOnlyList<string> idsInOrder, CancellationToken cancellationToken = default)
    {
        if (EntriesRepository is null || MasterKey is null)
        {
            return;
        }

        EntriesRepository.Reorder(idsInOrder, DateTimeOffset.UtcNow);
        await ReloadEntriesAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>把条目上移或下移一位。offset 为 -1 表示上移，1 表示下移。</summary>
    public async Task MoveEntryAsync(string id, int offset, CancellationToken cancellationToken = default)
    {
        List<string> ids = Entries.Value.Select(item => item.Id).ToList();
        int index = ids.FindIndex(x => x == id);
        int target = index + offset;
        if (index < 0 || target < 0 || target >= ids.Count)
        {
            return;
        }

        ids.RemoveAt(index);
        ids.Insert(target, id);
        await ReorderEntriesAsync(ids, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>打开条目编辑页。</summary>
    public void OpenEdit(string id)
    {
        RouteParam.Value = id;
        Route.Value = AppRoute.AddEntry;
    }

    /// <summary>打开指定条目的二维码页。</summary>
    public void OpenQrCode(string id)
    {
        RouteParam.Value = id;
        Route.Value = AppRoute.QrCode;
    }

    /// <summary>设置防截屏开关。</summary>
    public async Task SetScreenSecurityAsync(bool enabled, CancellationToken cancellationToken = default)
    {
        ScreenSecurityEnabled.Value = enabled;
        if (enabled)
        {
            ScreenSecurity?.Enable();
        }
        else
        {
            ScreenSecurity?.Disable();
        }

        await SetBoolAsync(KeyScreenSecurity, enabled, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>设置离开应用自动锁定。</summary>
    public async Task SetAutoLockAsync(bool enabled, CancellationToken cancellationToken = default)
    {
        AutoLockEnabled.Value = enabled;
        await SetBoolAsync(KeyAutoLock, enabled, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>标记使用说明已完成。</summary>
    public async Task CompleteOnboardingAsync(CancellationToken cancellationToken = default)
    {
        await SetBoolAsync(KeyOnboardingDone, true, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>设置主题模式。</summary>
    public async Task SetThemeModeAsync(AppThemeMode mode, CancellationToken cancellationToken = default)
    {
        ThemeMode.Value = mode;
        await SetStringAsync(KeyThemeMode, mode.ToString(), cancellationToken).ConfigureAwait(false);
        ThemeChanged?.Invoke(IsDark);
    }

    /// <summary>设置复制后是否自动清空剪贴板。</summary>
    public async Task SetClipboardAutoClearAsync(bool enabled, CancellationToken cancellationToken = default)
    {
        ClipboardAutoClear.Value = enabled;
        await SetBoolAsync(KeyClipboardAutoClear, enabled, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>设置剪贴板自动清空延迟（秒）。</summary>
    public async Task SetClipboardClearSecondsAsync(int seconds, CancellationToken cancellationToken = default)
    {
        ClipboardClearSeconds.Value = Math.Clamp(seconds, 5, 300);
        await SetStringAsync(KeyClipboardClearSeconds, ClipboardClearSeconds.Value.ToString(), cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>复制验证码到剪贴板，并按设置自动清空。</summary>
    public async Task<bool> CopyCodeAsync(string code)
    {
        if (ClipboardWriter is null || string.IsNullOrEmpty(code))
        {
            return false;
        }

        bool ok = await ClipboardWriter(code).ConfigureAwait(false);
        if (!ok || !ClipboardAutoClear.Value)
        {
            return ok;
        }

        _clipboardTimer?.Dispose();
        int delay = Math.Max(1, ClipboardClearSeconds.Value);
        _clipboardTimer = new Timer(
            _ => _ = ClearClipboardAsync(code),
            null,
            TimeSpan.FromSeconds(delay),
            Timeout.InfiniteTimeSpan);
        return ok;
    }

    /// <summary>剪贴板内容仍是被复制的验证码时才清空，避免误删用户后来复制的内容。</summary>
    private async Task ClearClipboardAsync(string code)
    {
        if (ClipboardReader is null)
        {
            return;
        }

        try
        {
            string? current = await ClipboardReader().ConfigureAwait(false);
            if (current == code && ClipboardWriter is not null)
            {
                await ClipboardWriter(string.Empty).ConfigureAwait(false);
            }
        }
        catch (Exception)
        {
            // 清空剪贴板失败不影响主流程。
        }
    }

    /// <summary>读取持久化开关。</summary>
    public async Task LoadSettingsAsync(CancellationToken cancellationToken = default)
    {
        ScreenSecurityEnabled.Value = await GetBoolAsync(KeyScreenSecurity, false, cancellationToken).ConfigureAwait(false);
        AutoLockEnabled.Value = await GetBoolAsync(KeyAutoLock, true, cancellationToken).ConfigureAwait(false);
        ClipboardAutoClear.Value = await GetBoolAsync(KeyClipboardAutoClear, true, cancellationToken).ConfigureAwait(false);

        if (Storage is not null)
        {
            string? theme = await Storage.GetStringAsync(KeyThemeMode, cancellationToken).ConfigureAwait(false);
            ThemeMode.Value = Enum.TryParse(theme, out AppThemeMode parsed) ? parsed : AppThemeMode.System;

            string? clearSeconds = await Storage.GetStringAsync(KeyClipboardClearSeconds, cancellationToken).ConfigureAwait(false);
            if (int.TryParse(clearSeconds, out int seconds))
            {
                ClipboardClearSeconds.Value = Math.Clamp(seconds, 5, 300);
            }
        }

        if (ScreenSecurityEnabled.Value)
        {
            ScreenSecurity?.Enable();
        }
    }

    private ISyncTargetClient CreateClient(SyncTarget target)
    {
        return target.Kind switch
        {
            SyncTargetKind.GitHub => new GitHubClient(Http ?? new HttpClient()),
            SyncTargetKind.Gitee => new GiteeClient(Http ?? new HttpClient()),
            SyncTargetKind.LocalFile => new LocalFileClient(FileStore!),
            _ => throw new SyncException("不支持的同步目标类型"),
        };
    }

    private async Task<bool> GetBoolAsync(string key, bool defaultValue, CancellationToken cancellationToken)
    {
        if (Storage is null)
        {
            return defaultValue;
        }

        string? text = await Storage.GetStringAsync(key, cancellationToken).ConfigureAwait(false);
        return bool.TryParse(text, out bool value) ? value : defaultValue;
    }

    private async Task SetBoolAsync(string key, bool value, CancellationToken cancellationToken)
    {
        if (Storage is null)
        {
            return;
        }

        await Storage.SetStringAsync(key, value ? "true" : "false", cancellationToken).ConfigureAwait(false);
    }

    /// <summary>写入字符串型设置项。</summary>
    private async Task SetStringAsync(string key, string value, CancellationToken cancellationToken)
    {
        if (Storage is null)
        {
            return;
        }

        await Storage.SetStringAsync(key, value, cancellationToken).ConfigureAwait(false);
    }
}
