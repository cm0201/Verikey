namespace Verikey.Core.Services;

/// <summary>安全存储抽象。Android 端由 Keystore 支撑，其他平台可替换实现。</summary>
public interface ISecureStorage
{
    /// <summary>读取字节值；键不存在时返回 null。</summary>
    Task<byte[]?> GetBytesAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>写入字节值。</summary>
    Task SetBytesAsync(string key, byte[] value, CancellationToken cancellationToken = default);

    /// <summary>读取字符串值；键不存在时返回 null。</summary>
    Task<string?> GetStringAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>写入字符串值。</summary>
    Task SetStringAsync(string key, string value, CancellationToken cancellationToken = default);

    /// <summary>删除键。</summary>
    Task RemoveAsync(string key, CancellationToken cancellationToken = default);
}
