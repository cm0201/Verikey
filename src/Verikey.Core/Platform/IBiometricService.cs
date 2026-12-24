namespace Verikey.Core.Platform;

/// <summary>生物识别硬件与录入状态，取值与 Android BiometricPrompt 一致。</summary>
public enum BiometricStatus
{
    /// <summary>成功。</summary>
    Success = 0,

    /// <summary>设备没有生物识别硬件。</summary>
    NoHardware = 11,

    /// <summary>硬件暂不可用。</summary>
    HardwareUnavailable = 12,

    /// <summary>系统未录入生物特征。</summary>
    NoneEnrolled = 14,

    /// <summary>等待系统安全更新。</summary>
    SecurityUpdateRequired = 15,

    /// <summary>未知状态。</summary>
    Unknown = 99,
}

/// <summary>生物识别可用性。</summary>
/// <param name="Available">是否可用。</param>
/// <param name="Enrolled">系统是否已录入生物特征。</param>
/// <param name="Status">状态码。</param>
public sealed record BiometricAvailability(bool Available, bool Enrolled, BiometricStatus Status);

/// <summary>生物识别错误类别。</summary>
public enum BiometricError
{
    /// <summary>无错误。</summary>
    None,

    /// <summary>平台不支持该能力。</summary>
    MissingPlugin,

    /// <summary>密钥因系统安全变更而失效。</summary>
    KeyInvalidated,

    /// <summary>用户取消。</summary>
    UserCanceled,

    /// <summary>用户点击了负向按钮。</summary>
    NegativeButton,

    /// <summary>生物识别被锁定，需先用凭据解锁。</summary>
    Lockout,

    /// <summary>平台返回了非法数据。</summary>
    BadResponse,

    /// <summary>未知错误。</summary>
    Unknown,
}

/// <summary>生物识别相关异常。</summary>
public sealed class BiometricException : Exception
{
    /// <summary>创建异常。</summary>
    public BiometricException(BiometricError error, string message) : base(message)
    {
        Error = error;
    }

    /// <summary>错误类别。</summary>
    public BiometricError Error { get; }
}

/// <summary>
/// 生物识别解锁通道。DEK 由 AndroidKeyStore 中的硬件密钥加密后保存，
/// 解锁时由 BiometricPrompt 授权解密，密码学材料不离开安全区。
/// </summary>
public interface IBiometricService
{
    /// <summary>查询设备生物识别可用性。</summary>
    Task<BiometricAvailability> IsAvailableAsync(CancellationToken cancellationToken = default);

    /// <summary>生物识别解锁通道是否已启用。</summary>
    Task<bool> IsEnabledAsync(CancellationToken cancellationToken = default);

    /// <summary>启用生物识别通道：把 DEK 交给硬件密钥加密并保存。</summary>
    Task EnableAsync(byte[] dek, CancellationToken cancellationToken = default);

    /// <summary>关闭生物识别通道并销毁硬件密钥。</summary>
    Task DisableAsync(CancellationToken cancellationToken = default);

    /// <summary>弹出生物识别提示，成功后返回解密出的 DEK。</summary>
    /// <exception cref="BiometricException">用户取消或平台失败。</exception>
    Task<byte[]> UnlockAsync(CancellationToken cancellationToken = default);
}
