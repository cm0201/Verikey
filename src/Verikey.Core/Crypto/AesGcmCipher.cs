using System.Security.Cryptography;

namespace Verikey.Core.Crypto;

/// <summary>
/// AES-256-GCM 封装，仅用于生物识别通道（AndroidKeyStore 只提供 AES）。
/// 序列化格式与 SM 通道不同：<c>nonce(12B) ‖ ciphertext ‖ tag(16B)</c>。
/// </summary>
public static class AesGcmCipher
{
    /// <summary>nonce 长度（字节）。</summary>
    public const int NonceSize = 12;

    /// <summary>认证标签长度（字节）。</summary>
    public const int TagSize = 16;

    /// <summary>密钥长度（字节）。</summary>
    public const int KeySize = 32;

    /// <summary>加密，返回 <c>nonce ‖ ciphertext ‖ tag</c>。</summary>
    public static byte[] Encrypt(byte[] key, byte[] plaintext, byte[]? aad = null, byte[]? nonce = null)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(plaintext);
        ValidateKey(key);

        byte[] actualNonce = nonce ?? SecureRandom.Bytes(NonceSize);
        if (actualNonce.Length != NonceSize)
        {
            throw new ArgumentException($"nonce 长度必须是 {NonceSize} 字节，实际 {actualNonce.Length}", nameof(nonce));
        }

        byte[] ciphertext = new byte[plaintext.Length];
        byte[] tag = new byte[TagSize];

        using AesGcm aes = new(key, TagSize);
        aes.Encrypt(actualNonce, plaintext, ciphertext, tag, aad);

        byte[] result = new byte[actualNonce.Length + ciphertext.Length + tag.Length];
        int offset = 0;
        Buffer.BlockCopy(actualNonce, 0, result, offset, actualNonce.Length);
        offset += actualNonce.Length;
        Buffer.BlockCopy(ciphertext, 0, result, offset, ciphertext.Length);
        offset += ciphertext.Length;
        Buffer.BlockCopy(tag, 0, result, offset, tag.Length);
        return result;
    }

    /// <summary>解密，输入为 <c>nonce ‖ ciphertext ‖ tag</c>。</summary>
    public static byte[] Decrypt(byte[] key, byte[] blob, byte[]? aad = null)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(blob);
        ValidateKey(key);

        if (blob.Length < NonceSize + TagSize)
        {
            throw new CryptographicException("密文长度不足，无法拆分 nonce/tag");
        }

        byte[] nonce = blob[..NonceSize];
        byte[] tag = blob[^TagSize..];
        byte[] ciphertext = blob[NonceSize..^TagSize];

        byte[] plaintext = new byte[ciphertext.Length];
        using AesGcm aes = new(key, TagSize);
        aes.Decrypt(nonce, ciphertext, tag, plaintext, aad);
        return plaintext;
    }

    private static void ValidateKey(byte[] key)
    {
        if (key.Length != KeySize)
        {
            throw new ArgumentException($"AES-GCM 密钥长度必须是 {KeySize} 字节，实际 {key.Length}", nameof(key));
        }
    }
}
