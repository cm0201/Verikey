using System.Buffers.Binary;
using System.Security.Cryptography;
using Verikey.Core.Crypto;

namespace Verikey.Core.Totp;

/// <summary>TOTP 支持的哈希算法。</summary>
public enum TotpAlgorithm
{
    /// <summary>SHA1（默认，绝大多数服务使用）。</summary>
    Sha1,

    /// <summary>SHA256。</summary>
    Sha256,

    /// <summary>SHA512。</summary>
    Sha512,
}

/// <summary>TOTP 码生成器（RFC 6238），截断算法为 RFC 4226 动态截断。</summary>
public static class TotpGenerator
{
    /// <summary>默认位数。</summary>
    public const int DefaultDigits = 6;

    /// <summary>默认周期（秒）。</summary>
    public const int DefaultPeriod = 30;

    /// <summary>当前 Unix 时间（秒）。</summary>
    public static long CurrentUnixSeconds() => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    /// <summary>生成 TOTP 码。</summary>
    /// <param name="secret">Base32 解码后的密钥字节。</param>
    /// <param name="algorithm">哈希算法。</param>
    /// <param name="digits">验证码位数，6 或 8。</param>
    /// <param name="period">周期（秒）。</param>
    /// <param name="unixSeconds">当前 Unix 时间（秒）。</param>
    public static string Generate(byte[] secret, TotpAlgorithm algorithm, int digits, int period, long unixSeconds)
    {
        ArgumentNullException.ThrowIfNull(secret);

        if (digits is not (6 or 8))
        {
            throw new ArgumentException($"digits 必须是 6 或 8，实际 {digits}", nameof(digits));
        }

        if (period <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(period), "period 必须大于 0");
        }

        long counter = unixSeconds / period;
        byte[] mac = ComputeMac(secret, algorithm, counter);

        // RFC 4226 动态截断
        int offset = mac[^1] & 0x0F;
        int binary = ((mac[offset] & 0x7F) << 24)
                     | (mac[offset + 1] << 16)
                     | (mac[offset + 2] << 8)
                     | mac[offset + 3];

        int modulus = (int)Math.Pow(10, digits);
        int code = binary % modulus;

        return code.ToString().PadLeft(digits, '0');
    }

    /// <summary>当前周期剩余秒数，返回值范围 1..period。</summary>
    public static int RemainingSeconds(int period, long unixSeconds)
    {
        if (period <= 0)
        {
            return 0;
        }

        return period - (int)(unixSeconds % period);
    }

    /// <summary>当前周期已过秒数，范围 0..period-1。</summary>
    public static int ElapsedSeconds(int period, long unixSeconds)
    {
        if (period <= 0)
        {
            return 0;
        }

        return (int)(unixSeconds % period);
    }

    /// <summary>周期进度（0 表示刚过起点，接近 1 表示即将刷新）。</summary>
    public static double Progress(int period, long unixSeconds)
    {
        if (period <= 0)
        {
            return 0;
        }

        return (double)ElapsedSeconds(period, unixSeconds) / period;
    }

    private static byte[] ComputeMac(byte[] secret, TotpAlgorithm algorithm, long counter)
    {
        Span<byte> counterBytes = stackalloc byte[8];
        BinaryPrimitives.WriteUInt64BigEndian(counterBytes, (ulong)counter);

        using HMAC hmac = algorithm switch
        {
            TotpAlgorithm.Sha1 => new HMACSHA1(secret),
            TotpAlgorithm.Sha256 => new HMACSHA256(secret),
            TotpAlgorithm.Sha512 => new HMACSHA512(secret),
            _ => throw new ArgumentOutOfRangeException(nameof(algorithm), algorithm, "不支持的 TOTP 算法"),
        };

        return hmac.ComputeHash(counterBytes.ToArray());
    }
}
