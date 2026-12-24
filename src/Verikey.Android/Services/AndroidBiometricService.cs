using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Android.App;
using Android.Content;
using AndroidX.Biometric;
using Verikey.Core.Platform;

namespace Verikey.Android.Services;

/// <summary>
/// 生物识别解锁通道实现。
/// DEK 用 AndroidKeyStore 中的 AES/GCM 硬件密钥加密后保存（布局固定为 iv(12) ‖ 密文(32) ‖ 标签(16) 共 60 字节），
/// 解锁时先弹出系统生物识别提示，验证通过后再用密钥解密 DEK，密码学材料不离开安全区。
///
/// 密钥要求每次使用都通过用户认证，因此加解密都由 <see cref="BiometricPromptActivity"/>
/// 在认证回调里用同一个 Cipher 完成，见该类的说明。
/// </summary>
public sealed class AndroidBiometricService : IBiometricService
{
    private readonly Func<Activity> _activityProvider;

    /// <summary>创建生物识别服务。</summary>
    /// <param name="activity">宿主 Activity。</param>
    public AndroidBiometricService(Activity activity)
    {
        ArgumentNullException.ThrowIfNull(activity);
        _activityProvider = () => activity;
    }

    /// <summary>创建生物识别服务。</summary>
    /// <param name="activityProvider">获取当前 Activity 的委托。</param>
    public AndroidBiometricService(Func<Activity> activityProvider)
    {
        ArgumentNullException.ThrowIfNull(activityProvider);
        _activityProvider = activityProvider;
    }

    /// <inheritdoc />
    public Task<BiometricAvailability> IsAvailableAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        BiometricManager manager = BiometricManager.From(BiometricKeyStore.ResolveContext());
        int code = manager.CanAuthenticate(BiometricManager.Authenticators.BiometricStrong);
        BiometricStatus status = MapStatus(code);

        // 硬件存在即视为"可用"，是否已录入生物特征单独由 Enrolled 表示
        bool available = status != BiometricStatus.NoHardware;
        bool enrolled = code == BiometricManager.BiometricSuccess;

        return Task.FromResult(new BiometricAvailability(available, enrolled, status));
    }

    /// <inheritdoc />
    public async Task EnableAsync(byte[] dek, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dek);
        if (dek.Length != BiometricKeyStore.DekLength)
        {
            throw new ArgumentException($"DEK 长度必须为 {BiometricKeyStore.DekLength} 字节。", nameof(dek));
        }

        BiometricAvailability availability = await IsAvailableAsync(cancellationToken).ConfigureAwait(false);
        if (!availability.Enrolled)
        {
            throw new BiometricException(BiometricError.MissingPlugin, "设备未录入生物特征");
        }

        try
        {
            string outcome = await BiometricPromptActivity.RequestAsync(
                _activityProvider,
                BiometricPromptActivity.ModeEncrypt,
                Convert.ToBase64String(dek),
                cancellationToken).ConfigureAwait(false);

            if (outcome.StartsWith(BiometricPromptActivity.OutcomeErrorPrefix, StringComparison.Ordinal))
            {
                throw PromptError(outcome);
            }

            byte[] blob = BiometricPromptActivity.DecodeData(outcome);
            if (blob.Length != BiometricKeyStore.BlobLength)
            {
                throw new BiometricException(BiometricError.BadResponse, "生物识别数据长度不符合约定");
            }

            BiometricKeyStore.SaveBlob(blob);
        }
        catch (BiometricException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new BiometricException(BiometricError.MissingPlugin, "无法启用生物识别通道：" + ex.Message);
        }
    }

    /// <inheritdoc />
    public Task<bool> IsEnabledAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // 只检查密文与密钥是否在位；密钥要求每次使用都通过用户认证，
        // 此处不能尝试解密，否则在未认证时会直接失败并把状态误判为"未启用"。
        return Task.FromResult(BiometricKeyStore.IsProvisioned());
    }

    /// <inheritdoc />
    public Task DisableAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        BiometricKeyStore.Clear();
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task<byte[]> UnlockAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (BiometricKeyStore.LoadBlob() is null)
        {
            throw new BiometricException(BiometricError.KeyInvalidated, "生物识别通道尚未启用");
        }

        // 先完成生物识别验证，验证通过后再解密 DEK
        string outcome = await BiometricPromptActivity.RequestAsync(
            _activityProvider,
            BiometricPromptActivity.ModeDecrypt,
            string.Empty,
            cancellationToken).ConfigureAwait(false);

        if (outcome.StartsWith(BiometricPromptActivity.OutcomeErrorPrefix, StringComparison.Ordinal))
        {
            throw PromptError(outcome);
        }

        byte[] dek;
        try
        {
            dek = BiometricPromptActivity.DecodeData(outcome);
        }
        catch (BiometricException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new BiometricException(BiometricError.BadResponse, "生物识别数据解密失败：" + ex.Message);
        }

        if (dek.Length != BiometricKeyStore.DekLength)
        {
            throw new BiometricException(BiometricError.BadResponse, "生物识别数据格式错误");
        }

        return dek;
    }

    /// <summary>把回执里的平台错误码翻译成业务异常。</summary>
    private static BiometricException PromptError(string outcome)
    {
        int code = int.TryParse(
            outcome.Substring(BiometricPromptActivity.OutcomeErrorPrefix.Length),
            NumberStyles.Integer,
            CultureInfo.InvariantCulture,
            out int parsed)
            ? parsed
            : 0;

        return new BiometricException(MapPromptError(code), DescribePromptError(code));
    }

    private static BiometricStatus MapStatus(int code) => code switch
    {
        BiometricManager.BiometricSuccess => BiometricStatus.Success,
        BiometricManager.BiometricErrorNoHardware => BiometricStatus.NoHardware,
        BiometricManager.BiometricErrorHwUnavailable => BiometricStatus.HardwareUnavailable,
        BiometricManager.BiometricErrorNoneEnrolled => BiometricStatus.NoneEnrolled,
        BiometricManager.BiometricErrorSecurityUpdateRequired => BiometricStatus.SecurityUpdateRequired,
        _ => BiometricStatus.Unknown,
    };

    private static BiometricError MapPromptError(int code) => code switch
    {
        BiometricPrompt.ErrorUserCanceled => BiometricError.UserCanceled,
        BiometricPrompt.ErrorCanceled => BiometricError.UserCanceled,
        BiometricPrompt.ErrorNegativeButton => BiometricError.NegativeButton,
        BiometricPrompt.ErrorLockout => BiometricError.Lockout,
        BiometricPrompt.ErrorLockoutPermanent => BiometricError.Lockout,
        _ => BiometricError.Unknown,
    };

    private static string DescribePromptError(int code) => code switch
    {
        BiometricPrompt.ErrorUserCanceled => "用户取消了生物识别验证",
        BiometricPrompt.ErrorCanceled => "用户取消了生物识别验证",
        BiometricPrompt.ErrorNegativeButton => "用户点击了取消按钮",
        BiometricPrompt.ErrorLockout => "生物识别已锁定，请先用设备凭据解锁",
        BiometricPrompt.ErrorLockoutPermanent => "生物识别已永久锁定，请先用设备凭据解锁",
        BiometricPrompt.ErrorNoBiometrics => "设备未录入生物特征",
        BiometricPrompt.ErrorHwNotPresent => "设备没有生物识别硬件",
        BiometricPrompt.ErrorHwUnavailable => "生物识别硬件暂不可用",
        BiometricPrompt.ErrorTimeout => "生物识别验证超时",
        BiometricPrompt.ErrorUnableToProcess => "无法处理生物识别数据",
        BiometricPrompt.ErrorSecurityUpdateRequired => "系统需要安全更新后才能使用生物识别",
        _ => "生物识别验证失败",
    };
}
