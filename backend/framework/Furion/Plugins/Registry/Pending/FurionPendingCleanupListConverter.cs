// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Registry;

/// <summary>
/// 读写待清理插件清单的 JSON 转换器
/// </summary>
/// <remarks>
/// 读取接受插件标识字符串与对象两种元素，写出对象。
/// 对象的键名兼容驼峰与帕斯卡两种写法。
/// </remarks>
internal sealed class FurionPendingCleanupListConverter : JsonConverter<List<FurionPendingCleanupEntry>>
{
    /// <inheritdoc />
    /// <exception cref="JsonException">JSON 结构不合法时抛出</exception>
    public override List<FurionPendingCleanupEntry> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var result = new List<FurionPendingCleanupEntry>();
        if (reader.TokenType == JsonTokenType.Null)
        {
            return result;
        }

        if (reader.TokenType != JsonTokenType.StartArray)
        {
            throw new JsonException("The pending cleanups ledger must be an array.");
        }

        while (reader.Read())
        {
            switch (reader.TokenType)
            {
                case JsonTokenType.EndArray:
                    return result;
                case JsonTokenType.String:
                    result.Add(new FurionPendingCleanupEntry { PluginId = reader.GetString() ?? string.Empty });
                    break;
                case JsonTokenType.StartObject:
                    using (var document = JsonDocument.ParseValue(ref reader))
                    {
                        var root = document.RootElement;
                        result.Add(new FurionPendingCleanupEntry
                        {
                            PluginId = ReadString(root, "pluginId", "PluginId"),
                            RemoveData = ReadBoolean(root, "removeData", "RemoveData"),
                            RemoveRecord = ReadBoolean(root, "removeRecord", "RemoveRecord"),
                            RecordedAt = ReadDateTimeOffset(root, "recordedAt", "RecordedAt"),
                            Attempts = ReadInt32(root, "attempts", "Attempts"),
                            Abandoned = ReadBoolean(root, "abandoned", "Abandoned")
                        });
                    }

                    break;
                default:
                    throw new JsonException("Unexpected token in the pending cleanups ledger.");
            }
        }

        throw new JsonException("Unterminated pending cleanups ledger array.");
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, List<FurionPendingCleanupEntry> value, JsonSerializerOptions options)
    {
        writer.WriteStartArray();
        foreach (var entry in value)
        {
            JsonSerializer.Serialize(writer, entry, options);
        }

        writer.WriteEndArray();
    }

    /// <summary>
    /// 按两种键名读取字符串
    /// </summary>
    /// <param name="root">JSON 对象</param>
    /// <param name="camelName">驼峰键名</param>
    /// <param name="pascalName">帕斯卡键名</param>
    /// <returns>读到的字符串，缺失时为空串</returns>
    private static string ReadString(JsonElement root, string camelName, string pascalName)
    {
        if (root.TryGetProperty(camelName, out var camel))
        {
            return camel.GetString() ?? string.Empty;
        }

        return root.TryGetProperty(pascalName, out var pascal) ? pascal.GetString() ?? string.Empty : string.Empty;
    }

    /// <summary>
    /// 按两种键名读取整数
    /// </summary>
    /// <param name="root">JSON 对象</param>
    /// <param name="camelName">驼峰键名</param>
    /// <param name="pascalName">帕斯卡键名</param>
    /// <returns>读到的整数，缺失或不是整数时为 0</returns>
    private static int ReadInt32(JsonElement root, string camelName, string pascalName)
    {
        if (root.TryGetProperty(camelName, out var camel) && camel.TryGetInt32(out var camelValue))
        {
            return camelValue;
        }

        return root.TryGetProperty(pascalName, out var pascal) && pascal.TryGetInt32(out var pascalValue) ? pascalValue : 0;
    }

    /// <summary>
    /// 按两种键名读取时间戳
    /// </summary>
    /// <param name="root">JSON 对象</param>
    /// <param name="camelName">驼峰键名</param>
    /// <param name="pascalName">帕斯卡键名</param>
    /// <returns>读到的时间戳，缺失或格式非法时为零值</returns>
    private static DateTimeOffset ReadDateTimeOffset(JsonElement root, string camelName, string pascalName)
    {
        if (root.TryGetProperty(camelName, out var camel) && camel.TryGetDateTimeOffset(out var camelValue))
        {
            return camelValue;
        }

        return root.TryGetProperty(pascalName, out var pascal) && pascal.TryGetDateTimeOffset(out var pascalValue) ? pascalValue : default;
    }

    /// <summary>
    /// 按两种键名读取布尔值
    /// </summary>
    /// <param name="root">JSON 对象</param>
    /// <param name="camelName">驼峰键名</param>
    /// <param name="pascalName">帕斯卡键名</param>
    /// <returns>读到的布尔值，缺失或不是真时为假</returns>
    private static bool ReadBoolean(JsonElement root, string camelName, string pascalName)
    {
        if (root.TryGetProperty(camelName, out var camel) && camel.ValueKind == JsonValueKind.True)
        {
            return true;
        }

        return root.TryGetProperty(pascalName, out var pascal) && pascal.ValueKind == JsonValueKind.True;
    }
}
