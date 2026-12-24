using Konscious.Security.Cryptography;

namespace Verikey.Core.Crypto;

/// <summary>Argon2id 参数集（RFC 9106）。</summary>
/// <param name="MemoryKb">内存开销，单位 KiB。</param>
/// <param name="Iterations">迭代次数。</param>
/// <param name="Parallelism">并行度。</param>
/// <param name="HashLength">输出长度（字节）。</param>
public readonly record struct Argon2Params(int MemoryKb, int Iterations, int Parallelism, int HashLength)
{
    /// <summary>默认参数：64MB / t=3 / p=2 / 32 字节。</summary>
    public static Argon2Params Default => new(65536, 3, 2, 32);

    /// <summary>低配降级参数：32MB / t=2 / p=1 / 32 字节。</summary>
    public static Argon2Params Low => new(32768, 2, 1, 32);

    /// <summary>序列化为 <c>memoryKb|iterations|parallelism|hashLength</c>。</summary>
    public string Encode() => $"{MemoryKb}|{Iterations}|{Parallelism}|{HashLength}";

    /// <summary>解析 <c>memoryKb|iterations|parallelism|hashLength</c> 格式。</summary>
    public static Argon2Params Decode(string encoded)
    {
        ArgumentNullException.ThrowIfNull(encoded);

        string[] parts = encoded.Split('|');
        if (parts.Length != 4)
        {
            throw new FormatException("Argon2 参数格式错误");
        }

        return new Argon2Params(
            int.Parse(parts[0]),
            int.Parse(parts[1]),
            int.Parse(parts[2]),
            int.Parse(parts[3]));
    }
}

/// <summary>Argon2id 密钥派生。</summary>
public static class Argon2Id
{
    /// <summary>派生密钥。内存开销较大，必须在后台线程调用。</summary>
    public static byte[] Derive(byte[] password, byte[] salt, Argon2Params parameters)
    {
        ArgumentNullException.ThrowIfNull(password);
        ArgumentNullException.ThrowIfNull(salt);

        if (salt.Length < 8)
        {
            throw new ArgumentException("Argon2id salt 长度至少 8 字节", nameof(salt));
        }

        using Argon2id argon = new(password)
        {
            Salt = salt,
            Iterations = parameters.Iterations,
            MemorySize = parameters.MemoryKb,
            DegreeOfParallelism = parameters.Parallelism,
        };

        return argon.GetBytes(parameters.HashLength);
    }
}
