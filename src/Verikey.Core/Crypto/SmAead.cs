namespace Verikey.Core.Crypto;

/// <summary>
/// 业务层统一的国密 AEAD 入口：用 HKDF-SM3 从主密钥拆出 (encKey=16B, macKey=32B)，
/// 再委托 <see cref="Sm4CtrHmacSm3"/> 完成加密。
/// </summary>
public static class SmAead
{
    /// <summary>子密钥派生使用的固定 salt（32 字节全 0，主密钥本身已随机）。</summary>
    private static readonly byte[] Salt = new byte[32];

    /// <summary>AAD 密文封装（nonce 12B + ciphertext + mac 32B）。</summary>
    public static Sm4CtrHmacBlob Encrypt(byte[] masterKey, byte[] plaintext, byte[] aadNamespace, byte[]? nonce = null)
    {
        ArgumentNullException.ThrowIfNull(masterKey);
        ArgumentNullException.ThrowIfNull(plaintext);
        ArgumentNullException.ThrowIfNull(aadNamespace);

        (byte[] encKey, byte[] macKey) = DeriveSubkeys(masterKey, aadNamespace);
        try
        {
            return Sm4CtrHmacSm3.Encrypt(encKey, macKey, plaintext, aadNamespace, nonce);
        }
        finally
        {
            Array.Clear(encKey);
            Array.Clear(macKey);
        }
    }

    /// <summary>解密密文封装。</summary>
    /// <exception cref="System.Security.Cryptography.CryptographicException">MAC 校验失败。</exception>
    public static byte[] Decrypt(byte[] masterKey, byte[] nonce, byte[] ciphertext, byte[] mac, byte[] aadNamespace)
    {
        ArgumentNullException.ThrowIfNull(masterKey);
        ArgumentNullException.ThrowIfNull(nonce);
        ArgumentNullException.ThrowIfNull(ciphertext);
        ArgumentNullException.ThrowIfNull(mac);
        ArgumentNullException.ThrowIfNull(aadNamespace);

        (byte[] encKey, byte[] macKey) = DeriveSubkeys(masterKey, aadNamespace);
        try
        {
            return Sm4CtrHmacSm3.Decrypt(encKey, macKey, nonce, ciphertext, mac, aadNamespace);
        }
        finally
        {
            Array.Clear(encKey);
            Array.Clear(macKey);
        }
    }

    /// <summary>解密密文字节串（格式 <c>nonce ‖ ciphertext ‖ mac</c>）。</summary>
    public static byte[] Decrypt(byte[] masterKey, byte[] blob, byte[] aadNamespace)
    {
        ArgumentNullException.ThrowIfNull(blob);

        if (blob.Length < Sm4CtrHmacSm3.NonceSize + Sm4CtrHmacSm3.MacSize)
        {
            throw new System.Security.Cryptography.CryptographicException("密文长度不足，无法拆分 nonce/mac");
        }

        byte[] nonce = blob[..Sm4CtrHmacSm3.NonceSize];
        byte[] mac = blob[^Sm4CtrHmacSm3.MacSize..];
        byte[] ciphertext = blob[Sm4CtrHmacSm3.NonceSize..^Sm4CtrHmacSm3.MacSize];

        return Decrypt(masterKey, nonce, ciphertext, mac, aadNamespace);
    }

    /// <summary>从主密钥与 AAD 命名空间派生 (encKey, macKey)。</summary>
    private static (byte[] EncKey, byte[] MacKey) DeriveSubkeys(byte[] masterKey, byte[] aadNamespace)
    {
        byte[] infoEnc = new byte[3 + aadNamespace.Length];
        byte[] infoMac = new byte[3 + aadNamespace.Length];
        "enc"u8.CopyTo(infoEnc);
        "mac"u8.CopyTo(infoMac);
        Buffer.BlockCopy(aadNamespace, 0, infoEnc, 3, aadNamespace.Length);
        Buffer.BlockCopy(aadNamespace, 0, infoMac, 3, aadNamespace.Length);

        byte[] encKey = HkdfSm3.Derive(masterKey, Salt, infoEnc, 16);
        byte[] macKey = HkdfSm3.Derive(masterKey, Salt, infoMac, 32);
        return (encKey, macKey);
    }
}
