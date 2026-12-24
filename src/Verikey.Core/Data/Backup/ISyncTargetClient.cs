using Verikey.Core.Data.Models;

namespace Verikey.Core.Data.Backup;

/// <summary>从同步目标拉取到的远端内容。</summary>
/// <param name="Content">远端文件文本内容。</param>
/// <param name="Sha">远端文件内容哈希，用于上传时的乐观并发校验。</param>
/// <param name="SizeBytes">文件大小（字节）。</param>
public sealed record SyncFetchResult(string Content, string Sha, long SizeBytes);

/// <summary>连接测试结果。</summary>
/// <param name="Success">是否连通且具备写入条件。</param>
/// <param name="Message">给用户看的结果说明。</param>
public sealed record SyncConnectionResult(bool Success, string Message);

/// <summary>同步目标的读写客户端抽象。GitHub、Gitee、本地目录各实现一份。</summary>
public interface ISyncTargetClient
{
    /// <summary>拉取远端内容；远端不存在时返回 null。</summary>
    Task<SyncFetchResult?> FetchAsync(SyncTarget target, CancellationToken cancellationToken = default);

    /// <summary>上传内容。<paramref name="existingSha"/> 为空表示首次创建。</summary>
    Task UploadAsync(SyncTarget target, string content, string? existingSha, CancellationToken cancellationToken = default);

    /// <summary>测试连通性与写入权限，不改动任何数据。</summary>
    Task<SyncConnectionResult> TestConnectionAsync(SyncTarget target, CancellationToken cancellationToken = default);
}
