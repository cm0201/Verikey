namespace Verikey.Core.Crypto;

/// <summary>HKDF（RFC 5869），底层哈希替换为 SM3。</summary>
public static class HkdfSm3
{
    /// <summary>SM3 输出长度，即 HKDF 的 HashLen。</summary>
    public const int HashLength = 32;

    /// <summary>单次 HKDF 展开的最大长度（255 × 32）。</summary>
    public const int MaxLength = 255 * HashLength;

    /// <summary>Extract 步骤：<c>PRK = HMAC-SM3(salt, ikm)</c>。</summary>
    public static byte[] Extract(byte[] salt, byte[] ikm)
    {
        ArgumentNullException.ThrowIfNull(salt);
        ArgumentNullException.ThrowIfNull(ikm);
        return Sm3.Hmac(salt, ikm);
    }

    /// <summary>Expand 步骤：<c>T_i = HMAC-SM3(PRK, T_{i-1} ‖ info ‖ counter)</c>。</summary>
    public static byte[] Expand(byte[] prk, byte[] info, int length)
    {
        ArgumentNullException.ThrowIfNull(prk);
        ArgumentNullException.ThrowIfNull(info);
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(length, MaxLength);

        byte[] okm = new byte[length];
        byte[] previous = [];
        int position = 0;
        byte counter = 1;

        while (position < length)
        {
            byte[] input = new byte[previous.Length + info.Length + 1];
            Buffer.BlockCopy(previous, 0, input, 0, previous.Length);
            Buffer.BlockCopy(info, 0, input, previous.Length, info.Length);
            input[^1] = counter;

            previous = Sm3.Hmac(prk, input);

            int chunk = Math.Min(HashLength, length - position);
            Buffer.BlockCopy(previous, 0, okm, position, chunk);
            position += chunk;
            counter++;
        }

        return okm;
    }

    /// <summary>Extract + Expand 一步到位。</summary>
    public static byte[] Derive(byte[] ikm, byte[] salt, byte[] info, int length)
    {
        byte[] prk = Extract(salt, ikm);
        try
        {
            return Expand(prk, info, length);
        }
        finally
        {
            Array.Clear(prk);
        }
    }
}
