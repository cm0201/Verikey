using System.Security.Cryptography;
using Verikey.Core.Crypto;
using Verikey.Core.Utils;

namespace Verikey.Core.Services;

/// <summary>解锁状态。</summary>
public enum LockState
{
    /// <summary>尚未设置主密码。</summary>
    SetupRequired,

    /// <summary>已锁定，等待解锁。</summary>
    Locked,

    /// <summary>已解锁，DEK 驻留内存。</summary>
    Unlocked,
}

/// <summary>
/// 主密码解锁服务。
/// 密钥模型：主密码 → Argon2id → KEEK（仅用于 wrap/unwrap DEK）；
/// DEK 为 32 字节随机且永久不变，条目加密全部使用 DEK。
/// 修改主密码只重新 wrap 一次 DEK，不触碰任何条目密文。
/// </summary>
public sealed class LockService
{
    /// <summary>主密码最小长度。</summary>
    public const int MinPasswordLength = 6;

    /// <summary>安全存储中的键名。</summary>
    public static class Keys
    {
        /// <summary>Argon2 salt。</summary>
        public const string MasterSalt = "master.salt.v3";

        /// <summary>Argon2 参数。</summary>
        public const string MasterKdf = "master.kdf.v3";

        /// <summary>KEEK wrap 的 DEK。</summary>
        public const string MasterWrappedDek = "master.wrapped_dek.v3";

        /// <summary>DEK 校验 token。</summary>
        public const string MasterVerifier = "master.verifier.v2";

        /// <summary>生物识别通道 wrap 的 DEK（AES-GCM 布局）。</summary>
        public const string BiometricWrappedDek = "biometric.wrapped_dek.v2";

        /// <summary>debug 通道 wrap 的 DEK。</summary>
        public const string DebugWrappedDek = "debug.wrapped_dek.v1";

        /// <summary>失败次数计数。</summary>
        public const string FailedAttempts = "lock.failed_attempts.v1";

        /// <summary>冻结截止时间（Unix 毫秒）。</summary>
        public const string LockoutUntil = "lock.until_ms.v1";
    }

    private readonly ISecureStorage _storage;
    private byte[]? _derivedKey;

    /// <summary>创建服务。</summary>
    public LockService(ISecureStorage storage)
    {
        _storage = storage;
    }

    /// <summary>当前解锁状态。</summary>
    public LockState State { get; private set; } = LockState.SetupRequired;

    /// <summary>连续解锁失败次数。</summary>
    public int FailedAttempts { get; private set; }

    /// <summary>当前 DEK（解锁后可用，锁定时为 null）。</summary>
    public byte[]? DerivedKey => _derivedKey;

    /// <summary>冻结剩余秒数。</summary>
    public async Task<int> GetLockoutRemainingSecondsAsync(CancellationToken cancellationToken = default)
    {
        string? untilText = await _storage.GetStringAsync(Keys.LockoutUntil, cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrEmpty(untilText) || !long.TryParse(untilText, out long untilMs))
        {
            return 0;
        }

        long remaining = untilMs - DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        return remaining <= 0 ? 0 : (int)(remaining / 1000);
    }

    /// <summary>检测是否已初始化（存在 salt 与 wrapped DEK）。</summary>
    public async Task<bool> IsInitializedAsync(CancellationToken cancellationToken = default)
    {
        byte[]? salt = await _storage.GetBytesAsync(Keys.MasterSalt, cancellationToken).ConfigureAwait(false);
        byte[]? wrapped = await _storage.GetBytesAsync(Keys.MasterWrappedDek, cancellationToken).ConfigureAwait(false);
        return salt is not null && wrapped is not null;
    }

    /// <summary>初始化：设置主密码，产出 DEK 并分别以密码通道与（可选）debug 通道 wrap。</summary>
    public async Task<Result<byte[]>> SetupMasterPasswordAsync(string password, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(password) || password.Length < MinPasswordLength)
        {
            return Result<byte[]>.Fail($"主密码至少 {MinPasswordLength} 位");
        }

        byte[] salt = SecureRandom.Bytes(16);
        byte[] dek = SecureRandom.Bytes(32);
        Argon2Params parameters = Argon2Params.Default;

        try
        {
            byte[] kek = await Task.Run(
                () => Argon2Id.Derive(System.Text.Encoding.UTF8.GetBytes(password), salt, parameters),
                cancellationToken).ConfigureAwait(false);

            try
            {
                byte[] wrappedDek = SmAead.Encrypt(kek, dek, AadNamespace.WrapV3Bytes).Concatenate();
                byte[] verifier = SmAead.Encrypt(dek, SecureRandom.Bytes(16), AadNamespace.VerifierV2Bytes).Concatenate();

                await _storage.SetBytesAsync(Keys.MasterSalt, salt, cancellationToken).ConfigureAwait(false);
                await _storage.SetStringAsync(Keys.MasterKdf, parameters.Encode(), cancellationToken).ConfigureAwait(false);
                await _storage.SetBytesAsync(Keys.MasterWrappedDek, wrappedDek, cancellationToken).ConfigureAwait(false);
                await _storage.SetBytesAsync(Keys.MasterVerifier, verifier, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                Array.Clear(kek);
            }

            _derivedKey = dek;
            State = LockState.Unlocked;
            await ClearFailedAttemptsAsync(cancellationToken).ConfigureAwait(false);
            return Result<byte[]>.Ok(dek);
        }
        catch (Exception ex)
        {
            Array.Clear(dek);
            return Result<byte[]>.Fail($"设置主密码失败: {ex.Message}");
        }
    }

    /// <summary>使用主密码解锁。</summary>
    public async Task<Result<byte[]>> UnlockWithPasswordAsync(string password, CancellationToken cancellationToken = default)
    {
        int remaining = await GetLockoutRemainingSecondsAsync(cancellationToken).ConfigureAwait(false);
        if (remaining > 0)
        {
            // 冻结期间仍然累计失败次数，让指数升级继续推进。
            await RecordFailedAttemptAsync(cancellationToken).ConfigureAwait(false);
            return Result<byte[]>.Fail($"已锁定，请 {remaining} 秒后再试");
        }

        byte[]? salt = await _storage.GetBytesAsync(Keys.MasterSalt, cancellationToken).ConfigureAwait(false);
        byte[]? wrappedDek = await _storage.GetBytesAsync(Keys.MasterWrappedDek, cancellationToken).ConfigureAwait(false);
        if (salt is null || wrappedDek is null)
        {
            return Result<byte[]>.Fail("未初始化");
        }

        Argon2Params parameters = await ReadParametersAsync(cancellationToken).ConfigureAwait(false);

        byte[] kek = await Task.Run(
            () => Argon2Id.Derive(System.Text.Encoding.UTF8.GetBytes(password ?? string.Empty), salt, parameters),
            cancellationToken).ConfigureAwait(false);

        try
        {
            byte[] dek = SmAead.Decrypt(kek, wrappedDek, AadNamespace.WrapV3Bytes);
            _derivedKey = dek;
            State = LockState.Unlocked;
            await ClearFailedAttemptsAsync(cancellationToken).ConfigureAwait(false);
            return Result<byte[]>.Ok(dek);
        }
        catch (CryptographicException)
        {
            await RecordFailedAttemptAsync(cancellationToken).ConfigureAwait(false);
            return Result<byte[]>.Fail($"主密码错误（已失败 {FailedAttempts} 次）");
        }
        finally
        {
            Array.Clear(kek);
        }
    }

    /// <summary>
    /// 接收来自生物识别通道的 DEK。仅生物识别通道需要用 verifier 校验，
    /// 密码通道的 KEK 派生成功即等价于 DEK 正确。
    /// </summary>
    public async Task<Result<byte[]>> AcceptExternalDekAsync(byte[] dek, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dek);

        if (dek.Length != 32)
        {
            Array.Clear(dek);
            return Result<byte[]>.Fail("DEK 长度错误");
        }

        int remaining = await GetLockoutRemainingSecondsAsync(cancellationToken).ConfigureAwait(false);
        if (remaining > 0)
        {
            Array.Clear(dek);
            return Result<byte[]>.Fail($"已锁定，请 {remaining} 秒后再试");
        }

        byte[]? verifier = await _storage.GetBytesAsync(Keys.MasterVerifier, cancellationToken).ConfigureAwait(false);
        if (verifier is null)
        {
            Array.Clear(dek);
            return Result<byte[]>.Fail("verifier 缺失");
        }

        // 复制一份可变副本，原地清零调用方数组会抛异常。
        byte[] owned = (byte[])dek.Clone();

        try
        {
            SmAead.Decrypt(owned, verifier, AadNamespace.VerifierV2Bytes);
        }
        catch (CryptographicException)
        {
            Array.Clear(owned);
            await RecordFailedAttemptAsync(cancellationToken).ConfigureAwait(false);
            return Result<byte[]>.Fail("生物识别解锁失败");
        }

        _derivedKey = owned;
        State = LockState.Unlocked;
        await ClearFailedAttemptsAsync(cancellationToken).ConfigureAwait(false);
        return Result<byte[]>.Ok(owned);
    }

    /// <summary>
    /// 修改主密码。仅重新 wrap 一次 DEK：DEK 与所有条目密文完全不动，O(1) 操作。
    /// </summary>
    public async Task<Result<bool>> ChangeMasterPasswordAsync(string newPassword, CancellationToken cancellationToken = default)
    {
        if (State != LockState.Unlocked || _derivedKey is null)
        {
            return Result<bool>.Fail("当前未解锁");
        }

        if (string.IsNullOrEmpty(newPassword) || newPassword.Length < MinPasswordLength)
        {
            return Result<bool>.Fail($"主密码至少 {MinPasswordLength} 位");
        }

        byte[]? salt = await _storage.GetBytesAsync(Keys.MasterSalt, cancellationToken).ConfigureAwait(false);
        if (salt is null)
        {
            return Result<bool>.Fail("未初始化");
        }

        Argon2Params parameters = await ReadParametersAsync(cancellationToken).ConfigureAwait(false);

        byte[] kek = await Task.Run(
            () => Argon2Id.Derive(System.Text.Encoding.UTF8.GetBytes(newPassword), salt, parameters),
            cancellationToken).ConfigureAwait(false);

        try
        {
            byte[] wrappedDek = SmAead.Encrypt(kek, _derivedKey, AadNamespace.WrapV3Bytes).Concatenate();
            await _storage.SetBytesAsync(Keys.MasterWrappedDek, wrappedDek, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            Array.Clear(kek);
        }

        await ClearFailedAttemptsAsync(cancellationToken).ConfigureAwait(false);
        return Result<bool>.Ok(true);
    }

    /// <summary>锁定：清零 DEK 并置为已锁定状态。</summary>
    public void Lock()
    {
        if (_derivedKey is not null)
        {
            Array.Clear(_derivedKey);
            _derivedKey = null;
        }

        if (State != LockState.SetupRequired)
        {
            State = LockState.Locked;
        }
    }

    /// <summary>根据存储内容刷新状态。</summary>
    public async Task RefreshStateAsync(CancellationToken cancellationToken = default)
    {
        bool initialized = await IsInitializedAsync(cancellationToken).ConfigureAwait(false);
        if (!initialized)
        {
            State = LockState.SetupRequired;
            return;
        }

        if (State != LockState.Unlocked)
        {
            State = LockState.Locked;
        }
    }

    /// <summary>记录一次失败并按指数规则计算冻结时间。</summary>
    private async Task RecordFailedAttemptAsync(CancellationToken cancellationToken)
    {
        FailedAttempts++;
        await _storage.SetStringAsync(Keys.FailedAttempts, FailedAttempts.ToString(), cancellationToken).ConfigureAwait(false);

        if (FailedAttempts >= 5)
        {
            int seconds = 30 * (1 << (FailedAttempts - 5));
            if (seconds >= 300)
            {
                seconds = 300;
            }

            long until = DateTimeOffset.UtcNow.AddSeconds(seconds).ToUnixTimeMilliseconds();
            await _storage.SetStringAsync(Keys.LockoutUntil, until.ToString(), cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>清零失败计数与冻结时间。</summary>
    private async Task ClearFailedAttemptsAsync(CancellationToken cancellationToken)
    {
        FailedAttempts = 0;
        await _storage.RemoveAsync(Keys.FailedAttempts, cancellationToken).ConfigureAwait(false);
        await _storage.RemoveAsync(Keys.LockoutUntil, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>读取 KDF 参数，缺失时回落到默认参数。</summary>
    private async Task<Argon2Params> ReadParametersAsync(CancellationToken cancellationToken)
    {
        string? encoded = await _storage.GetStringAsync(Keys.MasterKdf, cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrEmpty(encoded))
        {
            return Argon2Params.Default;
        }

        try
        {
            return Argon2Params.Decode(encoded);
        }
        catch (FormatException)
        {
            return Argon2Params.Default;
        }
    }
}
