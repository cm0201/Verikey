using System.Security.Cryptography;

namespace Verikey.Core.Crypto;

/// <summary>安全随机数来源。密钥材料一律走这里，禁止使用 <see cref="Random"/>。</summary>
public static class SecureRandom
{
    /// <summary>生成指定长度的密码学安全随机字节。</summary>
    public static byte[] Bytes(int length)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(length);

        byte[] buffer = new byte[length];
        RandomNumberGenerator.Fill(buffer);
        return buffer;
    }

    /// <summary>生成指定长度的密码学安全随机十六进制字符串。</summary>
    public static string HexString(int byteLength) => Hex.ToHex(Bytes(byteLength));
}
