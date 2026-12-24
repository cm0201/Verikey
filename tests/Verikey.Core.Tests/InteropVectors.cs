using System.Text.Json;

namespace Verikey.Core.Tests;

/// <summary>
/// 读取由 Dart 侧原项目实现生成的权威测试向量。
/// 这些向量直接来自 Flutter 版的加密代码，是跨语言互操作的唯一真值来源。
/// </summary>
public static class InteropVectors
{
    private static readonly Lazy<JsonElement> Root = new(Load);

    /// <summary>取某个向量子对象。</summary>
    public static JsonElement Get(string name)
    {
        JsonElement root = Root.Value;
        if (!root.TryGetProperty(name, out JsonElement value))
        {
            throw new InvalidOperationException($"测试向量缺少 {name}");
        }

        return value;
    }

    /// <summary>取字符串字段。</summary>
    public static string String(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out JsonElement value))
        {
            throw new InvalidOperationException($"测试向量缺少字段 {name}");
        }

        return value.GetString()!;
    }

    /// <summary>取整数字段。</summary>
    public static int Int(JsonElement element, string name) => element.GetProperty(name).GetInt32();

    private static JsonElement Load()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "vectors.json");
        if (!File.Exists(path))
        {
            throw new FileNotFoundException(
                "未找到 vectors.json，请先运行 tools/gen_vectors.dart 生成跨语言向量", path);
        }

        using FileStream stream = File.OpenRead(path);
        using JsonDocument document = JsonDocument.Parse(stream);
        return document.RootElement.Clone();
    }
}
