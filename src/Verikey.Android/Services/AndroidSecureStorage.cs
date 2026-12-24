using System;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Android.Content;
using Android.Security.Keystore;
using Java.Security;
using Javax.Crypto;
using Javax.Crypto.Spec;
using Verikey.Core.Services;

namespace Verikey.Android.Services;

/// <summary>
/// 基于 AndroidKeyStore 的安全存储实现。
/// 明文先用 Keystore 内的 AES/GCM 密钥加密（GCM 的 IV 每次由系统随机生成），
/// 再以 Base64 形式写入私有 SharedPreferences。
/// 字节值与字符串值使用不同前缀，避免同名冲突。
/// </summary>
public sealed class AndroidSecureStorage : ISecureStorage
{
    private const string PreferencesName = "verikey_secure";
    private const string KeyAlias = "verikey.storage.aes";
    private const string KeyStoreProvider = "AndroidKeyStore";
    private const string ByteKeyPrefix = "b:";
    private const string StringKeyPrefix = "s:";
    private const string Transformation = "AES/GCM/NoPadding";
    private const int GcmTagLengthBits = 128;
    private const int GcmIvLengthBytes = 12;
    private const int AesKeySizeBits = 256;

    private readonly Context _context;

    /// <summary>创建安全存储。</summary>
    /// <param name="context">应用上下文。</param>
    public AndroidSecureStorage(Context context)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
    }

    private ISharedPreferences Preferences =>
        _context.GetSharedPreferences(PreferencesName, FileCreationMode.Private)!;

    /// <inheritdoc />
    public Task<byte[]?> GetBytesAsync(string key, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        cancellationToken.ThrowIfCancellationRequested();

        return Task.FromResult(Read(ByteKeyPrefix + key));
    }

    /// <inheritdoc />
    public Task SetBytesAsync(string key, byte[] value, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        ArgumentNullException.ThrowIfNull(value);
        cancellationToken.ThrowIfCancellationRequested();

        Write(ByteKeyPrefix + key, value);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task<string?> GetStringAsync(string key, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        cancellationToken.ThrowIfCancellationRequested();

        byte[]? plain = Read(StringKeyPrefix + key);
        return Task.FromResult(plain is null ? null : Encoding.UTF8.GetString(plain));
    }

    /// <inheritdoc />
    public Task SetStringAsync(string key, string value, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        ArgumentNullException.ThrowIfNull(value);
        cancellationToken.ThrowIfCancellationRequested();

        Write(StringKeyPrefix + key, Encoding.UTF8.GetBytes(value));
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task RemoveAsync(string key, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        cancellationToken.ThrowIfCancellationRequested();

        // 字节值与字符串值分属两个命名空间，删除时一并清理
        ISharedPreferencesEditor editor = Preferences.Edit()!;
        editor.Remove(ByteKeyPrefix + key);
        editor.Remove(StringKeyPrefix + key);
        editor.Apply();

        return Task.CompletedTask;
    }

    private void Write(string storageKey, byte[] plain)
    {
        using Cipher cipher = Cipher.GetInstance(Transformation)!;

        // 不传入 IV，由系统为 GCM 每次随机生成
        cipher.Init(CipherMode.EncryptMode, GetOrCreateKey());

        byte[] iv = cipher.GetIV()!;
        byte[] cipherText = cipher.DoFinal(plain)!;

        byte[] blob = new byte[iv.Length + cipherText.Length];
        Buffer.BlockCopy(iv, 0, blob, 0, iv.Length);
        Buffer.BlockCopy(cipherText, 0, blob, iv.Length, cipherText.Length);

        ISharedPreferencesEditor editor = Preferences.Edit()!;
        editor.PutString(storageKey, Convert.ToBase64String(blob));
        editor.Apply();
    }

    private byte[]? Read(string storageKey)
    {
        string? encoded = Preferences.GetString(storageKey, null);
        if (string.IsNullOrEmpty(encoded))
        {
            return null;
        }

        try
        {
            byte[] blob = Convert.FromBase64String(encoded);
            if (blob.Length <= GcmIvLengthBytes)
            {
                return null;
            }

            byte[] iv = new byte[GcmIvLengthBytes];
            byte[] cipherText = new byte[blob.Length - GcmIvLengthBytes];
            Buffer.BlockCopy(blob, 0, iv, 0, iv.Length);
            Buffer.BlockCopy(blob, iv.Length, cipherText, 0, cipherText.Length);

            using Cipher cipher = Cipher.GetInstance(Transformation)!;
            cipher.Init(CipherMode.DecryptMode, GetOrCreateKey(), new GCMParameterSpec(GcmTagLengthBits, iv));
            return cipher.DoFinal(cipherText);
        }
        catch (Exception)
        {
            // 密钥失效、数据损坏等情况下按"取不到值"处理，不向上抛异常
            return null;
        }
    }

    private IKey GetOrCreateKey()
    {
        using KeyStore keyStore = KeyStore.GetInstance(KeyStoreProvider)!;
        keyStore.Load(null);

        if (keyStore.ContainsAlias(KeyAlias))
        {
            IKey? existing = keyStore.GetKey(KeyAlias, null);
            if (existing is not null)
            {
                return existing;
            }
        }

        KeyGenParameterSpec spec = new KeyGenParameterSpec.Builder(
                KeyAlias,
                KeyStorePurpose.Encrypt | KeyStorePurpose.Decrypt)
            .SetBlockModes(new[] { KeyProperties.BlockModeGcm })
            .SetEncryptionPaddings(new[] { KeyProperties.EncryptionPaddingNone })
            .SetKeySize(AesKeySizeBits)
            .Build();

        using KeyGenerator generator = KeyGenerator.GetInstance(KeyProperties.KeyAlgorithmAes, KeyStoreProvider)!;
        generator.Init(spec);
        return generator.GenerateKey()!;
    }
}
