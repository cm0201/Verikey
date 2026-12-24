using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Verikey.Core.Platform;
using Windows.Security.Credentials.UI;

namespace Verikey.Windows.Services;

/// <summary>
/// Windows 端生物识别通道。用 Windows Hello 做用户在场性验证，
/// 用 DPAPI（CurrentUser）保护 DEK 密文。
///
/// 与 Android 端的差别：Android 用 AndroidKeyStore 硬件密钥，密钥材料不出安全区；
/// Windows 上 DPAPI 只提供用户级隔离，因此这里把「必须通过 Windows Hello 验证」
/// 作为唯一的内容访问门槛。
/// </summary>
public sealed class WindowsBiometricService : IBiometricService
{
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("Verikey.Biometric.v1");

    private readonly string _blobPath;

    /// <summary>创建生物识别通道。</summary>
    /// <param name="blobPath">DEK 密文文件路径。</param>
    public WindowsBiometricService(string blobPath)
    {
        _blobPath = blobPath;
        string? directory = Path.GetDirectoryName(blobPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }
    }

    /// <inheritdoc />
    public async Task<BiometricAvailability> IsAvailableAsync(CancellationToken cancellationToken = default)
    {
        UserConsentVerifierAvailability availability = await UserConsentVerifier.CheckAvailabilityAsync();
        return availability switch
        {
            UserConsentVerifierAvailability.Available => new BiometricAvailability(true, true, BiometricStatus.Success),
            UserConsentVerifierAvailability.DeviceNotPresent => new BiometricAvailability(false, false, BiometricStatus.NoHardware),
            UserConsentVerifierAvailability.NotConfiguredForUser => new BiometricAvailability(true, false, BiometricStatus.NoneEnrolled),
            UserConsentVerifierAvailability.DisabledByPolicy => new BiometricAvailability(false, false, BiometricStatus.HardwareUnavailable),
            UserConsentVerifierAvailability.DeviceBusy => new BiometricAvailability(false, false, BiometricStatus.HardwareUnavailable),
            _ => new BiometricAvailability(false, false, BiometricStatus.Unknown),
        };
    }

    /// <inheritdoc />
    public Task<bool> IsEnabledAsync(CancellationToken cancellationToken = default)
    {
        return Task.FromResult(File.Exists(_blobPath));
    }

    /// <inheritdoc />
    public async Task EnableAsync(byte[] dek, CancellationToken cancellationToken = default)
    {
        BiometricAvailability availability = await IsAvailableAsync(cancellationToken).ConfigureAwait(false);
        if (!availability.Enrolled)
        {
            throw new BiometricException(BiometricError.MissingPlugin, "设备未录入生物特征");
        }

        byte[] cipher = ProtectedData.Protect(dek, Entropy, DataProtectionScope.CurrentUser);
        File.WriteAllBytes(_blobPath, cipher);
    }

    /// <inheritdoc />
    public Task DisableAsync(CancellationToken cancellationToken = default)
    {
        if (File.Exists(_blobPath))
        {
            File.Delete(_blobPath);
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task<byte[]> UnlockAsync(CancellationToken cancellationToken = default)
    {
        if (!File.Exists(_blobPath))
        {
            throw new BiometricException(BiometricError.MissingPlugin, "生物识别通道未启用");
        }

        UserConsentVerificationResult result =
            await UserConsentVerifier.RequestVerificationAsync("解锁 Verikey");
        if (result != UserConsentVerificationResult.Verified)
        {
            throw new BiometricException(BiometricError.UserCanceled, "用户取消了验证");
        }

        try
        {
            return ProtectedData.Unprotect(File.ReadAllBytes(_blobPath), Entropy, DataProtectionScope.CurrentUser);
        }
        catch (CryptographicException ex)
        {
            throw new BiometricException(BiometricError.KeyInvalidated, "密钥已失效，请重新启用生物识别：" + ex.Message);
        }
    }
}
