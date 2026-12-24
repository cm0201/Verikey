namespace Verikey.Core.Crypto;

/// <summary>小写十六进制编解码工具，用于安全存储中以字符串保存字节。</summary>
public static class Hex
{
    private const string Digits = "0123456789abcdef";

    /// <summary>字节数组转小写十六进制字符串。</summary>
    public static string ToHex(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length == 0)
        {
            return string.Empty;
        }

        Span<char> buffer = stackalloc char[bytes.Length * 2];
        for (int i = 0; i < bytes.Length; i++)
        {
            byte b = bytes[i];
            buffer[i * 2] = Digits[b >> 4];
            buffer[(i * 2) + 1] = Digits[b & 0x0F];
        }

        return new string(buffer);
    }

    /// <summary>十六进制字符串转字节数组；非法字符抛 <see cref="FormatException"/>。</summary>
    public static byte[] FromHex(string hex)
    {
        ArgumentNullException.ThrowIfNull(hex);

        if (hex.Length % 2 != 0)
        {
            throw new FormatException("十六进制字符串长度必须是偶数");
        }

        byte[] result = new byte[hex.Length / 2];
        for (int i = 0; i < result.Length; i++)
        {
            result[i] = (byte)((ParseDigit(hex[i * 2]) << 4) | ParseDigit(hex[(i * 2) + 1]));
        }

        return result;
    }

    private static int ParseDigit(char c) => c switch
    {
        >= '0' and <= '9' => c - '0',
        >= 'a' and <= 'f' => c - 'a' + 10,
        >= 'A' and <= 'F' => c - 'A' + 10,
        _ => throw new FormatException($"非法十六进制字符: {c}"),
    };
}
