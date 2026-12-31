// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Globalization;

namespace Furion.Configuration;

/// <summary>
/// 插件配置节的 JSON 文档与扁平键值互转
/// </summary>
/// <remarks>
/// 数组按下标拆成数字段，读回时连续数字段还原成数组。
/// 读回时数字与布尔按 JSON 语法还原，其余按字符串写出。
/// 键按不区分大小写的序数排序，输出稳定。
/// </remarks>
internal static class FurionPluginConfigurationJson
{
    /// <summary>
    /// 按字面量写出的字符串最大字符数
    /// </summary>
    private const int MaxLiteralLength = 64;

    /// <summary>
    /// 把扁平键值拼成 JSON 对象文本
    /// </summary>
    /// <param name="leaves">叶子键值清单，值为空时输出空值</param>
    /// <returns>缩进排版的 JSON 对象文本</returns>
    /// <exception cref="ArgumentNullException">叶子键值清单为空时抛出</exception>
    public static string Build(IReadOnlyList<FurionPluginConfigurationLeaf> leaves)
    {
        ArgumentNullException.ThrowIfNull(leaves);
        var root = new SortedDictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        foreach (var leaf in leaves)
        {
            var segments = leaf.Key.Split(':');
            var node = root;
            for (var index = 0; index < segments.Length - 1; index++)
            {
                if (node.TryGetValue(segments[index], out var existing) && existing is SortedDictionary<string, object?> child)
                {
                    node = child;
                    continue;
                }

                var created = new SortedDictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                node[segments[index]] = created;
                node = created;
            }

            node[segments[^1]] = leaf.Value;
        }

        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions
        {
            Indented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        }))
        {
            WriteNode(writer, root);
        }

        return Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
    }

    /// <summary>
    /// 把 JSON 对象文本拆成扁平键值
    /// </summary>
    /// <remarks>
    /// 数字与布尔按原文转成字符串，空值保留为 null。
    /// 属性名不能为空、不能含冒号与控制字符。
    /// </remarks>
    /// <param name="json">JSON 对象文本</param>
    /// <returns>叶子键值清单</returns>
    /// <exception cref="ArgumentNullException">文档为 null 时抛出</exception>
    /// <exception cref="ArgumentException">文档为空或只含空白时抛出</exception>
    /// <exception cref="FurionConfigurationException">文档超长、不是合法 JSON 对象、嵌套过深或属性名非法时抛出</exception>
    public static IReadOnlyList<FurionPluginConfigurationLeaf> Parse(string json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);
        if (json.Length > FurionDefaults.MaxPluginConfigurationDocumentLength)
        {
            throw FurionConfigurationException.InvalidRequest(
                $"The plugin configuration document exceeds the limit of {FurionDefaults.MaxPluginConfigurationDocumentLength} characters.");
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException exception)
        {
            throw FurionConfigurationException.InvalidRequest("The plugin configuration document is not valid JSON.", exception);
        }

        using (document)
        {
            if (document.RootElement.ValueKind is not JsonValueKind.Object)
            {
                throw FurionConfigurationException.InvalidRequest("The plugin configuration document must be a JSON object.");
            }

            var leaves = new List<FurionPluginConfigurationLeaf>();
            Flatten(document.RootElement, string.Empty, leaves, 0);
            return leaves;
        }
    }

    /// <summary>
    /// 写出一层节点，连续数字键写成数组，其余写成对象
    /// </summary>
    /// <param name="writer">JSON 写入器</param>
    /// <param name="node">当前层的属性表</param>
    private static void WriteNode(Utf8JsonWriter writer, SortedDictionary<string, object?> node)
    {
        var indexes = TryReadIndexes(node);
        if (indexes is not null)
        {
            writer.WriteStartArray();
            foreach (var index in indexes)
            {
                WriteValue(writer, node[index]);
            }

            writer.WriteEndArray();
            return;
        }

        writer.WriteStartObject();
        foreach (var pair in node)
        {
            writer.WritePropertyName(pair.Key);
            WriteValue(writer, pair.Value);
        }

        writer.WriteEndObject();
    }

    /// <summary>
    /// 写出一个值
    /// </summary>
    /// <param name="writer">JSON 写入器</param>
    /// <param name="value">待写出的值</param>
    private static void WriteValue(Utf8JsonWriter writer, object? value)
    {
        switch (value)
        {
            case SortedDictionary<string, object?> child:
                WriteNode(writer, child);
                break;
            case string text when TryWriteLiteral(writer, text):
                break;
            case string text:
                writer.WriteStringValue(text);
                break;
            default:
                writer.WriteNullValue();
                break;
        }
    }

    /// <summary>
    /// 把字符串按 JSON 数字或布尔写出
    /// </summary>
    /// <param name="writer">JSON 写入器</param>
    /// <param name="text">待写出的字符串</param>
    /// <returns>字符串是数字或布尔时为真</returns>
    private static bool TryWriteLiteral(Utf8JsonWriter writer, string text)
    {
        if (text.Length == 0 || text.Length > MaxLiteralLength)
        {
            return false;
        }

        try
        {
            using var parsed = JsonDocument.Parse(text);
            if (parsed.RootElement.ValueKind is not (JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False))
            {
                return false;
            }

            writer.WriteRawValue(text, skipInputValidation: true);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>
    /// 读出一层节点的数组下标
    /// </summary>
    /// <param name="node">当前层的属性表</param>
    /// <returns>键是从零开始的连续数字时下标清单，否则为空</returns>
    private static IReadOnlyList<string>? TryReadIndexes(SortedDictionary<string, object?> node)
    {
        if (node.Count == 0)
        {
            return null;
        }

        var indexes = new string[node.Count];
        foreach (var key in node.Keys)
        {
            if (!int.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out var index)
                || index >= indexes.Length
                || indexes[index] is not null)
            {
                return null;
            }

            indexes[index] = key;
        }

        return indexes;
    }

    /// <summary>
    /// 逐层拆出叶子键值
    /// </summary>
    /// <param name="element">当前 JSON 元素</param>
    /// <param name="prefix">当前层的键前缀</param>
    /// <param name="leaves">收集到的叶子键值</param>
    /// <param name="depth">当前嵌套层数</param>
    /// <exception cref="FurionConfigurationException">嵌套层数超限或属性名非法时抛出</exception>
    private static void Flatten(JsonElement element, string prefix, List<FurionPluginConfigurationLeaf> leaves, int depth)
    {
        if (depth > FurionDefaults.MaxPluginConfigurationDepth)
        {
            throw FurionConfigurationException.InvalidRequest(
                $"The plugin configuration document is nested deeper than {FurionDefaults.MaxPluginConfigurationDepth} levels.");
        }

        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var property in element.EnumerateObject())
                {
                    ValidateSegment(property.Name);
                    Flatten(property.Value, Combine(prefix, property.Name), leaves, depth + 1);
                }

                break;
            case JsonValueKind.Array:
                var index = 0;
                foreach (var item in element.EnumerateArray())
                {
                    Flatten(item, Combine(prefix, index.ToString(CultureInfo.InvariantCulture)), leaves, depth + 1);
                    index++;
                }

                break;
            case JsonValueKind.String:
                leaves.Add(new FurionPluginConfigurationLeaf(prefix, element.GetString()));
                break;
            case JsonValueKind.Number:
                leaves.Add(new FurionPluginConfigurationLeaf(prefix, element.GetRawText()));
                break;
            case JsonValueKind.True:
                leaves.Add(new FurionPluginConfigurationLeaf(prefix, "true"));
                break;
            case JsonValueKind.False:
                leaves.Add(new FurionPluginConfigurationLeaf(prefix, "false"));
                break;
            case JsonValueKind.Null:
                leaves.Add(new FurionPluginConfigurationLeaf(prefix, null, IsNullLiteral: true));
                break;
        }
    }

    /// <summary>
    /// 校验一层属性名
    /// </summary>
    /// <param name="name">属性名</param>
    /// <exception cref="FurionConfigurationException">属性名为空、只含空白、含冒号或含控制字符时抛出</exception>
    private static void ValidateSegment(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Contains(':') || name.Any(char.IsControl))
        {
            throw FurionConfigurationException.InvalidKey(
                "Configuration key '" + FurionSecurityAudit.Sanitize(name) + "' is invalid.");
        }
    }

    /// <summary>
    /// 拼接键前缀与段名
    /// </summary>
    /// <param name="prefix">键前缀</param>
    /// <param name="segment">段名</param>
    /// <returns>拼接后的键</returns>
    private static string Combine(string prefix, string segment) => prefix.Length == 0 ? segment : prefix + ":" + segment;
}
