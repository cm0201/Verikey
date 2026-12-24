using Org.BouncyCastle.Crypto.Digests;

namespace Verikey.Core.Crypto;

/// <summary>SM3 摘要（GB/T 32905-2016）与 HMAC-SM3。</summary>
public static class Sm3
{
    /// <summary>SM3 摘要长度（字节）。</summary>
    public const int DigestSize = 32;

    /// <summary>计算 SM3 摘要。</summary>
    public static byte[] Digest(ReadOnlySpan<byte> data)
    {
        byte[] input = data.ToArray();
        SM3Digest digest = new();
        digest.BlockUpdate(input, 0, input.Length);
        byte[] result = new byte[DigestSize];
        digest.DoFinal(result, 0);
        return result;
    }

    /// <summary>计算 HMAC-SM3（RFC 2104 通用 HMAC，底层摘要换 SM3）。</summary>
    public static byte[] Hmac(byte[] key, ReadOnlySpan<byte> data)
    {
        ArgumentNullException.ThrowIfNull(key);

        byte[] input = data.ToArray();
        Org.BouncyCastle.Crypto.Macs.HMac hmac = new(new SM3Digest());
        hmac.Init(new Org.BouncyCastle.Crypto.Parameters.KeyParameter(key));
        hmac.BlockUpdate(input, 0, input.Length);
        byte[] result = new byte[DigestSize];
        hmac.DoFinal(result, 0);
        return result;
    }
}
