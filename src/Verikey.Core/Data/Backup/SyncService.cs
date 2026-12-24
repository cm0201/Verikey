using Verikey.Core.Data.Models;
using Verikey.Core.Data.Repositories;
using Verikey.Core.Utils;

namespace Verikey.Core.Data.Backup;

/// <summary>
/// 同步编排：拉取远端 → set-merge 差分 → 写回本地 → 推送合并结果。
/// </summary>
public sealed class SyncService
{
    private readonly BackupRepository _backup;
    private readonly EntriesRepository _entries;
    private readonly Func<SyncTarget, ISyncTargetClient> _clientFactory;

    /// <summary>创建服务。</summary>
    public SyncService(
        BackupRepository backup,
        EntriesRepository entries,
        Func<SyncTarget, ISyncTargetClient> clientFactory)
    {
        _backup = backup;
        _entries = entries;
        _clientFactory = clientFactory;
    }

    /// <summary>
    /// 执行一次同步。远端不存在时视为空集合，只做本地上行推送。
    /// </summary>
    public async Task<Result<SyncResult>> SyncAsync(
        SyncTarget target,
        byte[] masterKey,
        CancellationToken cancellationToken = default)
    {
        if (target is null)
        {
            return Result<SyncResult>.Fail("未选择同步目标");
        }

        if (masterKey is null || masterKey.Length == 0)
        {
            return Result<SyncResult>.Fail("未解锁");
        }

        ISyncTargetClient client = _clientFactory(target);

        SyncFetchResult? remote;
        try
        {
            remote = await client.FetchAsync(target, cancellationToken).ConfigureAwait(false);
        }
        catch (SyncException ex)
        {
            return Result<SyncResult>.Fail(ex.Message);
        }
        catch (HttpRequestException ex)
        {
            return Result<SyncResult>.Fail($"网络请求失败: {ex.Message}");
        }
        catch (TaskCanceledException)
        {
            return Result<SyncResult>.Fail("网络超时");
        }

        List<ExportedEntry> remoteEntries = [];
        if (remote is not null)
        {
            try
            {
                remoteEntries = _backup.DecryptEnvelope(remote.Content);
            }
            catch (FormatException ex)
            {
                return Result<SyncResult>.Fail($"远端备份格式错误: {ex.Message}");
            }
            catch (System.Security.Cryptography.CryptographicException)
            {
                return Result<SyncResult>.Fail("远端备份校验失败，文件可能已被篡改");
            }
        }

        List<Verikey.Core.Data.Models.TotpEntry> localEntries =
            _entries.GetEntriesIncludingDeleted(masterKey);

        SyncResult result = _backup.Merge(localEntries, remoteEntries);

        if (result.NoChanges)
        {
            // 无变更时不写本地、不推送远端，避免制造空提交。
            return Result<SyncResult>.Ok(result);
        }

        List<Verikey.Core.Data.Models.TotpEntry> merged = _backup.LastMerged;
        _backup.ApplyMerged(masterKey, merged);

        string content = _backup.EncryptEntries(merged, DateTimeOffset.UtcNow);
        try
        {
            await client.UploadAsync(target, content, remote?.Sha, cancellationToken).ConfigureAwait(false);
        }
        catch (SyncException ex)
        {
            return Result<SyncResult>.Fail(ex.Message);
        }
        catch (HttpRequestException ex)
        {
            return Result<SyncResult>.Fail($"网络请求失败: {ex.Message}");
        }

        (int added, int removed) = _backup.CountChanges(
            merged,
            _backup.LastMerged.Count > 0 ? string.Join(',', merged.Select(e => e.Id)) : null);

        _backup.RecordHistory(
            target,
            remote?.Sha ?? string.Empty,
            success: true,
            error: null,
            sizeBytes: content.Length,
            entryIdsJson: string.Join(',', merged.Where(e => !e.IsDeleted).Select(e => e.Id)),
            added,
            removed);

        return Result<SyncResult>.Ok(result);
    }
}
