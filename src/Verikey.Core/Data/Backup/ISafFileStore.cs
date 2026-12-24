namespace Verikey.Core.Data.Backup;

/// <summary>
/// 本地文件目录（Android SAF）访问抽象。
/// </summary>
public interface ISafFileStore
{
    /// <summary>弹出目录选择器；用户取消时返回 null。</summary>
    Task<string?> PickDirectoryAsync(CancellationToken cancellationToken = default);

    /// <summary>测试目录是否可写。</summary>
    Task<string?> TestWriteAsync(string treeUri, CancellationToken cancellationToken = default);

    /// <summary>向目录写入文件，返回内容哈希。</summary>
    Task<string> WriteAsync(string treeUri, string fileName, byte[] data, CancellationToken cancellationToken = default);

    /// <summary>读取目录下的文件；文件不存在时返回 null。</summary>
    Task<byte[]?> ReadAsync(string treeUri, string fileName, CancellationToken cancellationToken = default);
}
