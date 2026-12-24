using System;
using Android.Content;
using Android.Security.Keystore;
using Java.Security;
using Javax.Crypto;
using Javax.Crypto.Spec;

namespace Verikey.Android.Services;

/// <summary>
/// 生物识别通道的密钥与密文存储。
/// 密钥始终留在 AndroidKeyStore 中（不导出），DEK 密文以 iv(12) ‖ 密文‖标签 的形式存在私有偏好里。
/// 密钥要求每次使用都通过用户认证（auth-per-use），因此加解密必须在
/// <see cref="BiometricPromptActivity"/> 的认证回调里用同一个 <see cref="Cipher"/> 完成。
/// </summary>
internal static class BiometricKeyStore
{
    /// <summary>私有偏好文件名。</summary>
    internal const string PreferencesName = "verikey_biometric";

    /// <summary>存放 DEK 密文的偏好键。</summary>
    internal const string BlobKey = "dek_blob";

    /// <summary>KeyStore 中的密钥别名。</summary>
    internal const string KeyAlias = "verikey.biometric.aes";

    /// <summary>算法与填充。</summary>
    internal const string Transformation = "AES/GCM/NoPadding";

    /// <summary>GCM 标签长度（位）。</summary>
    internal const int GcmTagLengthBits = 128;

    /// <summary>GCM 随机向量长度（字节）。</summary>
    internal const int GcmIvLengthBytes = 12;

    /// <summary>DEK 长度（字节）。</summary>
    internal const int DekLength = 32;

    /// <summary>密文布局总长度：iv(12) ‖ 密文(32) ‖ 标签(16)。</summary>
    internal const int BlobLength = 60;

    private const int AesKeySizeBits = 256;

    /// <summary>有效期设为 -1，表示"设备解锁即生效"，即每次使用都必须通过用户认证。</summary>
    private const int UserAuthenticationValiditySeconds = -1;

    /// <summary>应用上下文。</summary>
    internal static Context ResolveContext() => global::Android.App.Application.Context;

    /// <summary>私有偏好。</summary>
    internal static ISharedPreferences Preferences =>
        ResolveContext().GetSharedPreferences(PreferencesName, FileCreationMode.Private)!;

    /// <summary>读取 DEK 密文；不存在或长度异常时返回 null。</summary>
    internal static byte[]? LoadBlob()
    {
        string? encoded = Preferences.GetString(BlobKey, null);
        if (string.IsNullOrEmpty(encoded))
        {
            return null;
        }

        try
        {
            byte[] blob = Convert.FromBase64String(encoded);
            return blob.Length == BlobLength ? blob : null;
        }
        catch (FormatException)
        {
            return null;
        }
    }

    /// <summary>写入 DEK 密文。</summary>
    internal static void SaveBlob(byte[] blob)
    {
        ArgumentNullException.ThrowIfNull(blob);
        if (blob.Length != BlobLength)
        {
            throw new ArgumentException($"生物识别密文长度必须为 {BlobLength} 字节。", nameof(blob));
        }

        ISharedPreferencesEditor editor = Preferences.Edit()!;
        editor.PutString(BlobKey, Convert.ToBase64String(blob));
        editor.Apply();
    }

    /// <summary>清除 DEK 密文与 KeyStore 密钥。</summary>
    internal static void Clear()
    {
        ISharedPreferencesEditor editor = Preferences.Edit()!;
        editor.Remove(BlobKey);
        editor.Apply();

        try
        {
            using KeyStore keyStore = KeyStore.GetInstance("AndroidKeyStore")!;
            keyStore.Load(null);
            if (keyStore.ContainsAlias(KeyAlias))
            {
                keyStore.DeleteEntry(KeyAlias);
            }
        }
        catch (Exception)
        {
            // 删除密钥失败不影响通道关闭的结果
        }
    }

    /// <summary>判断密钥与密文是否都在位（不触发解密，避免无认证时抛异常）。</summary>
    internal static bool IsProvisioned()
    {
        if (LoadBlob() is null)
        {
            return false;
        }

        try
        {
            using KeyStore keyStore = KeyStore.GetInstance("AndroidKeyStore")!;
            keyStore.Load(null);
            return keyStore.ContainsAlias(KeyAlias);
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>创建加密用的 Cipher（尚未经过用户认证，认证通过后才能 doFinal）。</summary>
    internal static Cipher CreateEncryptCipher()
    {
        Cipher cipher = Cipher.GetInstance(Transformation)!;
        cipher.Init(CipherMode.EncryptMode, GetOrCreateKey());
        return cipher;
    }

    /// <summary>创建解密用的 Cipher（用密文中的随机向量初始化）。</summary>
    internal static Cipher CreateDecryptCipher(byte[] blob)
    {
        ArgumentNullException.ThrowIfNull(blob);
        if (blob.Length < GcmIvLengthBytes + 16)
        {
            throw new ArgumentException("生物识别密文长度不足，无法解密。", nameof(blob));
        }

        byte[] iv = new byte[GcmIvLengthBytes];
        Buffer.BlockCopy(blob, 0, iv, 0, iv.Length);

        Cipher cipher = Cipher.GetInstance(Transformation)!;
        cipher.Init(CipherMode.DecryptMode, GetExistingKey(), new GCMParameterSpec(GcmTagLengthBits, iv));
        return cipher;
    }

    /// <summary>取出密文中的密文部分（去掉随机向量）。</summary>
    internal static byte[] ExtractCipherText(byte[] blob)
    {
        byte[] cipherText = new byte[blob.Length - GcmIvLengthBytes];
        Buffer.BlockCopy(blob, GcmIvLengthBytes, cipherText, 0, cipherText.Length);
        return cipherText;
    }

    /// <summary>取出密文中的随机向量。</summary>
    internal static byte[] ExtractIv(byte[] blob)
    {
        byte[] iv = new byte[GcmIvLengthBytes];
        Buffer.BlockCopy(blob, 0, iv, 0, iv.Length);
        return iv;
    }

    /// <summary>获取或创建 KeyStore 密钥。</summary>
    internal static IKey GetOrCreateKey()
    {
        using KeyStore keyStore = KeyStore.GetInstance("AndroidKeyStore")!;
        keyStore.Load(null);

        if (keyStore.ContainsAlias(KeyAlias))
        {
            IKey? existing = keyStore.GetKey(KeyAlias, null);
            if (existing is not null)
            {
                return existing;
            }
        }

        // 说明：有效期设为 -1 表示"设备处于解锁状态时可用"，
        // 该方法在 Android 11 起被标记为过时（推荐改用 SetUserAuthenticationParameters），
        // 但新方法要求 API 30 以上且只能配合设备凭据类型，会让密钥不再随生物特征录入变化而作废，
        // 因此这里保留旧方法以兼容全版本并保持"录入新生物特征即作废密钥"的语义。
#pragma warning disable CA1422
        KeyGenParameterSpec spec = new KeyGenParameterSpec.Builder(
                KeyAlias,
                KeyStorePurpose.Encrypt | KeyStorePurpose.Decrypt)
            .SetBlockModes(new[] { KeyProperties.BlockModeGcm })
            .SetEncryptionPaddings(new[] { KeyProperties.EncryptionPaddingNone })
            .SetKeySize(AesKeySizeBits)
            .SetUserAuthenticationRequired(true)
            .SetUserAuthenticationValidityDurationSeconds(UserAuthenticationValiditySeconds)
            .SetInvalidatedByBiometricEnrollment(true)
            .Build();
#pragma warning restore CA1422

        using KeyGenerator generator = KeyGenerator.GetInstance(KeyProperties.KeyAlgorithmAes, "AndroidKeyStore")!;
        generator.Init(spec);
        return generator.GenerateKey()!;
    }

    /// <summary>获取已存在的 KeyStore 密钥。</summary>
    internal static IKey GetExistingKey()
    {
        using KeyStore keyStore = KeyStore.GetInstance("AndroidKeyStore")!;
        keyStore.Load(null);

        if (!keyStore.ContainsAlias(KeyAlias))
        {
            throw new KeyStoreException("生物识别密钥不存在");
        }

        IKey? key = keyStore.GetKey(KeyAlias, null);
        if (key is null)
        {
            throw new KeyStoreException("生物识别密钥不可用");
        }

        return key;
    }
}
