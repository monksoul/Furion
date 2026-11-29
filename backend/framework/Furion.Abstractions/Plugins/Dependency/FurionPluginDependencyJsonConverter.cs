// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Furion.Plugins.Dependency;

/// <summary>
/// 插件依赖声明的 JSON 转换器
/// </summary>
/// <remarks>
/// 清单依赖数组的每个元素支持字符串与对象两种形态。
/// 字符串形态原样读写，对象形态读写标识、版本与选项三个字段。
/// </remarks>
internal sealed class FurionPluginDependencyJsonConverter : JsonConverter<IReadOnlyList<FurionPluginDependency>>
{
    /// <summary>
    /// 空值是否交给本转换器处理
    /// </summary>
    /// <remarks>
    /// 读取到空值时返回空列表。
    /// </remarks>
    public override bool HandleNull => true;

    /// <summary>
    /// 读取依赖数组
    /// </summary>
    /// <param name="reader">JSON 读取器</param>
    /// <param name="typeToConvert">目标类型</param>
    /// <param name="options">序列化选项</param>
    /// <returns>依赖列表，输入为空时为空列表</returns>
    /// <exception cref="JsonException">JSON 值不是数组或依赖声明非法时抛出</exception>
    public override IReadOnlyList<FurionPluginDependency> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType is JsonTokenType.Null)
        {
            return [];
        }

        if (reader.TokenType is not JsonTokenType.StartArray)
        {
            throw new JsonException("Dependencies must be an array.");
        }

        var dependencies = new List<FurionPluginDependency>();
        reader.Read();
        while (reader.TokenType is not JsonTokenType.EndArray)
        {
            try
            {
                dependencies.Add(FurionPluginDependency.Parse(JsonElement.ParseValue(ref reader)));
            }
            catch (ArgumentException exception)
            {
                throw new JsonException("Invalid dependency declaration: " + exception.Message, exception);
            }

            reader.Read();
        }

        return dependencies;
    }

    /// <summary>
    /// 写入依赖数组
    /// </summary>
    /// <remarks>
    /// 版本与选项为空时对应字段不写出。
    /// </remarks>
    /// <param name="writer">JSON 写入器</param>
    /// <param name="value">要写入的依赖列表</param>
    /// <param name="options">序列化选项</param>
    public override void Write(Utf8JsonWriter writer, IReadOnlyList<FurionPluginDependency> value, JsonSerializerOptions options)
    {
        if (value is null)
        {
            writer.WriteNullValue();
            return;
        }

        writer.WriteStartArray();
        foreach (var dependency in value)
        {
            if (!dependency.IsObjectForm)
            {
                writer.WriteStringValue(dependency.ToString());
                continue;
            }

            writer.WriteStartObject();
            writer.WriteString("id", dependency.Id);
            if (dependency.VersionSpec is not null)
            {
                writer.WriteString("version", dependency.VersionSpec);
            }

            if (dependency.Options is { } dependencyOptions)
            {
                writer.WritePropertyName("options");
                dependencyOptions.WriteTo(writer);
            }

            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }
}
