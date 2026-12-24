using System.Buffers.Binary;
using System.Security.Cryptography;

namespace Verikey.Core.Crypto;

/// <summary>SM4-CTR + HMAC-SM3 的密文封装，序列化格式为 <c>nonce ‖ ciphertext ‖ mac</c>。</summary>
public sealed class Sm4CtrHmacBlob
{
    /// <summary>创建密文封装。</summary>
    public Sm4CtrHmacBlob(byte[] nonce, byte[] ciphertext, byte[] mac)
    {
        Nonce = nonce;
        Ciphertext = ciphertext;
        Mac = mac;
    }

    /// <summary>12 字节 nonce。</summary>
    public byte[] Nonce { get; }

    /// <summary>密文（与明文等长，CTR 模式）。</summary>
    public byte[] Ciphertext { get; }

    /// <summary>32 字节 HMAC-SM3 标签。</summary>
    public byte[] Mac { get; }

    /// <summary>拼接为 <c>nonce ‖ ciphertext ‖ mac</c>。</summary>
    public byte[] Concatenate()
    {
        byte[] result = new byte[Nonce.Length + Ciphertext.Length + Mac.Length];
        int offset = 0;
        Buffer.BlockCopy(Nonce, 0, result, offset, Nonce.Length);
        offset += Nonce.Length;
        Buffer.BlockCopy(Ciphertext, 0, result, offset, Ciphertext.Length);
        offset += Ciphertext.Length;
        Buffer.BlockCopy(Mac, 0, result, offset, Mac.Length);
        return result;
    }

    /// <summary>给定密文长度时的总长度。</summary>
    public static int ExpectedTotalLength(int ciphertextLength) => 12 + ciphertextLength + 32;
}

/// <summary>
/// 国密 AEAD 原语：SM4-CTR 加密 + HMAC-SM3 验签（encrypt-then-MAC）。
/// 关键约定：
///   - 计数器块 = nonce(12B) ‖ ctr32(大端)，计数器从 1 开始；
///   - MAC 输入 = nonce ‖ ciphertext ‖ aad（AAD 追加在密文之后，非 GCM 的前置语义）；
///   - 解密先验签再解密，验签失败不吐任何明文。
/// </summary>
public static class Sm4CtrHmacSm3
{
    /// <summary>nonce 长度（字节）。</summary>
    public const int NonceSize = 12;

    /// <summary>MAC 长度（字节）。</summary>
    public const int MacSize = 32;

    /// <summary>加密密钥长度（字节）。</summary>
    public const int KeySize = 16;

    /// <summary>MAC 密钥长度（字节）。</summary>
    public const int MacKeySize = 32;

    /// <summary>加密。</summary>
    /// <param name="key">16 字节加密密钥。</param>
    /// <param name="macKey">32 字节 MAC 密钥。</param>
    /// <param name="plaintext">明文。</param>
    /// <param name="aad">附加认证数据，可为空。</param>
    /// <param name="nonce">12 字节 nonce；为空时随机生成。</param>
    public static Sm4CtrHmacBlob Encrypt(byte[] key, byte[] macKey, byte[] plaintext, byte[]? aad = null, byte[]? nonce = null)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(macKey);
        ArgumentNullException.ThrowIfNull(plaintext);

        if (key.Length != KeySize)
        {
            throw new ArgumentException($"加密密钥长度必须是 {KeySize} 字节，实际 {key.Length}", nameof(key));
        }

        if (macKey.Length != MacKeySize)
        {
            throw new ArgumentException($"MAC 密钥长度必须是 {MacKeySize} 字节，实际 {macKey.Length}", nameof(macKey));
        }

        byte[] actualNonce = nonce ?? SecureRandom.Bytes(NonceSize);
        if (actualNonce.Length != NonceSize)
        {
            throw new ArgumentException($"nonce 长度必须是 {NonceSize} 字节，实际 {actualNonce.Length}", nameof(nonce));
        }

        byte[] ciphertext = ApplyCtr(key, actualNonce, plaintext);
        byte[] mac = ComputeMac(macKey, actualNonce, ciphertext, aad);

        return new Sm4CtrHmacBlob(actualNonce, ciphertext, mac);
    }

    /// <summary>解密。先验签，验签通过才解密。</summary>
    /// <exception cref="CryptographicException">MAC 校验失败。</exception>
    public static byte[] Decrypt(byte[] key, byte[] macKey, byte[] nonce, byte[] ciphertext, byte[] mac, byte[]? aad = null)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(macKey);
        ArgumentNullException.ThrowIfNull(nonce);
        ArgumentNullException.ThrowIfNull(ciphertext);
        ArgumentNullException.ThrowIfNull(mac);

        if (key.Length != KeySize)
        {
            throw new ArgumentException($"加密密钥长度必须是 {KeySize} 字节，实际 {key.Length}", nameof(key));
        }

        if (macKey.Length != MacKeySize)
        {
            throw new ArgumentException($"MAC 密钥长度必须是 {MacKeySize} 字节，实际 {macKey.Length}", nameof(macKey));
        }

        if (nonce.Length != NonceSize)
        {
            throw new ArgumentException($"nonce 长度必须是 {NonceSize} 字节，实际 {nonce.Length}", nameof(nonce));
        }

        if (mac.Length != MacSize)
        {
            throw new ArgumentException($"MAC 长度必须是 {MacSize} 字节，实际 {mac.Length}", nameof(mac));
        }

        byte[] expected = ComputeMac(macKey, nonce, ciphertext, aad);
        if (!CryptographicOperations.FixedTimeEquals(expected, mac))
        {
            throw new CryptographicException("SM4-CTR + HMAC-SM3 mac 校验失败");
        }

        return ApplyCtr(key, nonce, ciphertext);
    }

    /// <summary>计算 <c>HMAC-SM3(macKey, nonce ‖ ciphertext ‖ aad)</c>。</summary>
    public static byte[] ComputeMac(byte[] macKey, byte[] nonce, byte[] ciphertext, byte[]? aad)
    {
        int aadLength = aad?.Length ?? 0;
        byte[] buffer = new byte[nonce.Length + ciphertext.Length + aadLength];
        int offset = 0;
        Buffer.BlockCopy(nonce, 0, buffer, offset, nonce.Length);
        offset += nonce.Length;
        Buffer.BlockCopy(ciphertext, 0, buffer, offset, ciphertext.Length);
        offset += ciphertext.Length;
        if (aadLength > 0)
        {
            Buffer.BlockCopy(aad!, 0, buffer, offset, aadLength);
        }

        return Sm3.Hmac(macKey, buffer);
    }

    /// <summary>SM4-CTR 加解密（对称操作）。</summary>
    private static byte[] ApplyCtr(byte[] key, byte[] nonce, byte[] input)
    {
        byte[] output = new byte[input.Length];
        byte[] counterBlock = new byte[Sm4.BlockSize];
        Buffer.BlockCopy(nonce, 0, counterBlock, 0, nonce.Length);

        uint counter = 1;
        int offset = 0;

        while (offset < input.Length)
        {
            BinaryPrimitives.WriteUInt32BigEndian(counterBlock.AsSpan(12, 4), counter);
            byte[] keystream = Sm4.EncryptBlock(key, counterBlock);

            int chunk = Math.Min(keystream.Length, input.Length - offset);
            for (int i = 0; i < chunk; i++)
            {
                output[offset + i] = (byte)(input[offset + i] ^ keystream[i]);
            }

            offset += chunk;
            counter++;
        }

        return output;
    }
}
