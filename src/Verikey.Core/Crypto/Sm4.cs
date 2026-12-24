using Org.BouncyCastle.Crypto.Engines;
using Org.BouncyCastle.Crypto.Parameters;

namespace Verikey.Core.Crypto;

/// <summary>
/// SM4 分组密码（GB/T 32907-2016）ECB 模式封装。
/// CTR 模式与 HMAC 组合的 AEAD 语义见 <see cref="Sm4CtrHmacSm3"/>。
/// </summary>
public static class Sm4
{
    /// <summary>SM4 分组长度（字节）。</summary>
    public const int BlockSize = 16;

    /// <summary>SM4 密钥长度（字节）。</summary>
    public const int KeySize = 16;

    /// <summary>加密单个 16 字节分组。</summary>
    public static byte[] EncryptBlock(byte[] key, byte[] block)
    {
        ValidateKey(key);
        ValidateBlock(block);

        SM4Engine engine = new();
        engine.Init(forEncryption: true, new KeyParameter(key));

        byte[] result = new byte[BlockSize];
        engine.ProcessBlock(block, 0, result, 0);
        return result;
    }

    /// <summary>解密单个 16 字节分组。</summary>
    public static byte[] DecryptBlock(byte[] key, byte[] block)
    {
        ValidateKey(key);
        ValidateBlock(block);

        SM4Engine engine = new();
        engine.Init(forEncryption: false, new KeyParameter(key));

        byte[] result = new byte[BlockSize];
        engine.ProcessBlock(block, 0, result, 0);
        return result;
    }

    private static void ValidateKey(byte[] key)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (key.Length != KeySize)
        {
            throw new ArgumentException($"SM4 密钥长度必须是 {KeySize} 字节，实际 {key.Length}", nameof(key));
        }
    }

    private static void ValidateBlock(byte[] block)
    {
        ArgumentNullException.ThrowIfNull(block);
        if (block.Length != BlockSize)
        {
            throw new ArgumentException($"SM4 分组长度必须是 {BlockSize} 字节，实际 {block.Length}", nameof(block));
        }
    }
}
