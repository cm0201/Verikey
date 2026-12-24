using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Verikey.Core.Data.Models;

namespace Verikey.Core.Data.Backup;

/// <summary>GitHub 仓库 Contents API 客户端。</summary>
public sealed class GitHubClient : ISyncTargetClient
{
    private readonly HttpClient _http;

    /// <summary>创建客户端。</summary>
    public GitHubClient(HttpClient http)
    {
        _http = http;
    }

    /// <inheritdoc />
    public async Task<SyncFetchResult?> FetchAsync(SyncTarget target, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(target);

        using HttpRequestMessage request = new(HttpMethod.Get, BuildContentsUrl(target));
        ApplyHeaders(request, target.Token);

        using HttpResponseMessage response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
        {
            return null;
        }

        string body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw new SyncException(ExplainError(response.StatusCode, body));
        }

        using JsonDocument document = JsonDocument.Parse(body);
        JsonElement root = document.RootElement;

        string content = root.GetProperty("content").GetString() ?? string.Empty;
        byte[] decoded = string.IsNullOrWhiteSpace(content)
            ? []
            : Convert.FromBase64String(content.Replace("\n", string.Empty, StringComparison.Ordinal));

        string sha = root.TryGetProperty("sha", out JsonElement shaElement) ? shaElement.GetString() ?? string.Empty : string.Empty;
        long size = root.TryGetProperty("size", out JsonElement sizeElement) && sizeElement.TryGetInt64(out long parsedSize)
            ? parsedSize
            : decoded.Length;

        return new SyncFetchResult(Encoding.UTF8.GetString(decoded), sha, size);
    }

    /// <inheritdoc />
    public async Task UploadAsync(SyncTarget target, string content, string? existingSha, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(target);

        using HttpRequestMessage request = new(HttpMethod.Put, BuildContentsUrl(target));
        ApplyHeaders(request, target.Token);

        byte[] payload = Encoding.UTF8.GetBytes(content);
        string base64 = Convert.ToBase64String(payload);

        Dictionary<string, object?> body = new()
        {
            ["message"] = $"Verikey 同步 {DateTimeOffset.UtcNow.UtcDateTime:yyyy-MM-ddTHH:mm:ssZ}",
            ["content"] = base64,
        };

        if (!string.IsNullOrEmpty(existingSha))
        {
            body["sha"] = existingSha;
        }

        request.Content = new StringContent(
            JsonSerializer.Serialize(body),
            Encoding.UTF8,
            "application/json");

        using HttpResponseMessage response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        string responseBody = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw new SyncException(ExplainError(response.StatusCode, responseBody));
        }
    }

    /// <inheritdoc />
    public async Task<SyncConnectionResult> TestConnectionAsync(SyncTarget target, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(target);

        if (string.IsNullOrWhiteSpace(target.Token))
        {
            return new SyncConnectionResult(false, "未填写访问令牌");
        }

        string repoPath;
        try
        {
            repoPath = RepoPath(target);
        }
        catch (SyncException ex)
        {
            return new SyncConnectionResult(false, ex.Message);
        }

        // 先校验令牌本身。
        using (HttpRequestMessage userRequest = new(HttpMethod.Get, "https://api.github.com/user"))
        {
            ApplyHeaders(userRequest, target.Token);
            using HttpResponseMessage userResponse = await _http.SendAsync(userRequest, cancellationToken).ConfigureAwait(false);
            if (!userResponse.IsSuccessStatusCode)
            {
                string body = await userResponse.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                return new SyncConnectionResult(false, ExplainUserError(userResponse.StatusCode, body));
            }
        }

        // 再校验仓库是否可访问且具备写入权限。
        using (HttpRequestMessage repoRequest = new(HttpMethod.Get, $"https://api.github.com/repos/{repoPath}"))
        {
            ApplyHeaders(repoRequest, target.Token);
            using HttpResponseMessage repoResponse = await _http.SendAsync(repoRequest, cancellationToken).ConfigureAwait(false);
            string repoBody = await repoResponse.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            if (!repoResponse.IsSuccessStatusCode)
            {
                return new SyncConnectionResult(false, ExplainRepoError(repoResponse.StatusCode, repoBody));
            }

            bool canPush = false;
            try
            {
                using JsonDocument document = JsonDocument.Parse(repoBody);
                if (document.RootElement.TryGetProperty("permissions", out JsonElement permissions)
                    && permissions.TryGetProperty("push", out JsonElement push))
                {
                    canPush = push.ValueKind == JsonValueKind.True;
                }
            }
            catch (JsonException)
            {
                canPush = true;
            }

            return canPush
                ? new SyncConnectionResult(true, "连接成功，仓库可写")
                : new SyncConnectionResult(false, "令牌有效，但没有该仓库的写入权限");
        }
    }

    private static void ApplyHeaders(HttpRequestMessage request, string token)
    {
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("Verikey", "2.0.0"));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        if (!string.IsNullOrEmpty(token))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("token", token);
        }
    }

    private static string RepoPath(SyncTarget target)
    {
        string[] parts = target.Target.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2)
        {
            throw new SyncException("仓库地址格式错误，应为 owner/repo");
        }

        return string.Join('/', parts.Take(2));
    }

    private static string BuildContentsUrl(SyncTarget target)
    {
        string path = RepoPath(target);
        string file = string.IsNullOrWhiteSpace(target.FilePath) ? "verikey-backup.json" : target.FilePath;
        return $"https://api.github.com/repos/{path}/contents/{file}";
    }

    private static string ExplainUserError(System.Net.HttpStatusCode status, string body)
    {
        if (status == System.Net.HttpStatusCode.Unauthorized)
        {
            return "访问令牌无效";
        }

        return $"GitHub 请求失败（{(int)status}）：{Truncate(body)}";
    }

    private static string ExplainRepoError(System.Net.HttpStatusCode status, string body)
    {
        if (status == System.Net.HttpStatusCode.NotFound)
        {
            return "仓库不存在，或令牌没有访问该仓库的权限";
        }

        if (status == System.Net.HttpStatusCode.Unauthorized)
        {
            return "访问令牌无效";
        }

        return $"GitHub 请求失败（{(int)status}）：{Truncate(body)}";
    }

    private static string ExplainError(System.Net.HttpStatusCode status, string body)
    {
        if (status == System.Net.HttpStatusCode.Unauthorized)
        {
            return "访问令牌无效";
        }

        if (status == System.Net.HttpStatusCode.Forbidden)
        {
            return "没有访问该仓库的权限";
        }

        if (status == System.Net.HttpStatusCode.NotFound)
        {
            return "目标文件不存在";
        }

        if (status == System.Net.HttpStatusCode.Conflict)
        {
            return "远端文件已被修改，请重新同步";
        }

        return $"GitHub 请求失败（{(int)status}）：{Truncate(body)}";
    }

    internal static string Truncate(string text) =>
        string.IsNullOrEmpty(text) ? string.Empty : (text.Length > 200 ? text[..200] : text);
}

/// <summary>同步过程中的业务错误。</summary>
public class SyncException : Exception
{
    /// <summary>创建异常。</summary>
    public SyncException(string message) : base(message)
    {
    }
}
