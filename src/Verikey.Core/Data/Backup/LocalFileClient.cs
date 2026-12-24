using System.Security.Cryptography;
using System.Text;
using Verikey.Core.Crypto;
using Verikey.Core.Data.Models;

namespace Verikey.Core.Data.Backup;

/// <summary>本地目录（SAF）同步客户端。</summary>
public sealed class LocalFileClient : ISyncTargetClient
{
    private readonly ISafFileStore _store;

    /// <summary>创建客户端。</summary>
    public LocalFileClient(ISafFileStore store)
    {
        _store = store;
    }

    /// <inheritdoc />
    public async Task<SyncFetchResult?> FetchAsync(SyncTarget target, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(target);

        byte[]? data = await _store.ReadAsync(target.Target, FileName(target), cancellationToken).ConfigureAwait(false);
        if (data is null)
        {
            return null;
        }

        return new SyncFetchResult(Encoding.UTF8.GetString(data), ComputeSha(data), data.Length);
    }

    /// <inheritdoc />
    public async Task UploadAsync(SyncTarget target, string content, string? existingSha, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(target);

        byte[] data = Encoding.UTF8.GetBytes(content);
        await _store.WriteAsync(target.Target, FileName(target), data, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<SyncConnectionResult> TestConnectionAsync(SyncTarget target, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(target);

        try
        {
            string? error = await _store.TestWriteAsync(target.Target, cancellationToken).ConfigureAwait(false);
            return string.IsNullOrEmpty(error)
                ? new SyncConnectionResult(true, "连接成功，目录可写")
                : new SyncConnectionResult(false, error!);
        }
        catch (System.Exception ex)
        {
            return new SyncConnectionResult(false, $"目录不可用：{ex.Message}");
        }
    }

    private static string FileName(SyncTarget target) =>
        string.IsNullOrWhiteSpace(target.FilePath) ? "verikey-backup.json" : target.FilePath;

    private static string ComputeSha(byte[] data) => Hex.ToHex(SHA256.HashData(data)).ToLowerInvariant();
}
