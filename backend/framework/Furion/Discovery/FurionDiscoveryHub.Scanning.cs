// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Scanning;
using System.Globalization;

namespace Furion.Discovery;

/// <summary>
/// 发现中枢的扫描与查询分部
/// </summary>
internal sealed partial class FurionDiscoveryHub
{
    /// <summary>
    /// 特性数据载荷的写出选项
    /// </summary>
    /// <remarks>
    /// 中文等非 ASCII 字符原样输出，不改变载荷内容。
    /// </remarks>
    private static readonly JsonWriterOptions s_attributeDataWriterOptions = new() { Encoder = JavaScriptEncoder.Create(UnicodeRanges.All) };

    /// <summary>
    /// 列出归属插件的发现来源
    /// </summary>
    /// <param name="pluginId">归属插件标识</param>
    /// <returns>发现来源清单</returns>
    /// <exception cref="ArgumentNullException">插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    public IReadOnlyList<FurionDiscoverySource> GetSources(string pluginId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        return [.. Ordered(pluginId).Select(static entry => entry.Source)];
    }

    /// <summary>
    /// 列出归属插件的可装载类型
    /// </summary>
    /// <param name="pluginId">归属插件标识</param>
    /// <returns>可装载类型清单</returns>
    /// <exception cref="ArgumentNullException">插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    public IReadOnlyList<Type> GetTypes(string pluginId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        var types = new List<Type>();
        foreach (var entry in Ordered(pluginId))
        {
            types.AddRange(entry.Types);
        }

        return types;
    }

    /// <summary>
    /// 扫描指定契约的具体实现类型
    /// </summary>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="contractType">契约类型，可为开放泛型</param>
    /// <returns>具体类型全名清单</returns>
    /// <exception cref="ArgumentNullException">插件标识或契约类型为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    public IReadOnlyList<string> ScanTypes(string pluginId, Type contractType)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        ArgumentNullException.ThrowIfNull(contractType);
        var results = new List<string>();
        foreach (var type in GetTypes(pluginId))
        {
            if (type.IsAbstract)
            {
                continue;
            }

            if (Implements(type, contractType))
            {
                results.Add(type.FullName ?? type.Name);
            }
        }

        return results;
    }

    /// <summary>
    /// 扫描带指定特性的具体类型
    /// </summary>
    /// <remarks>
    /// 类型本身与类型声明的方法都参与扫描，抽象类型跳过。
    /// 结果只带名字与特性数据，不返回特性实例。
    /// </remarks>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="attributeType">特性类型</param>
    /// <returns>发现结果清单</returns>
    /// <exception cref="ArgumentNullException">插件标识或特性类型为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白，特性类型不合法时抛出</exception>
    public IReadOnlyList<FurionPluginAttributedType> ScanAttributedTypes(string pluginId, Type attributeType)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        ArgumentNullException.ThrowIfNull(attributeType);
        if (!typeof(Attribute).IsAssignableFrom(attributeType))
        {
            throw new ArgumentException("The attribute type must derive from System.Attribute.", nameof(attributeType));
        }

        var results = new List<FurionPluginAttributedType>();
        foreach (var type in GetTypes(pluginId))
        {
            if (type.IsAbstract)
            {
                continue;
            }

            CollectAttributedDeclarations(pluginId, type, attributeType, results);
        }

        return results;
    }

    /// <summary>
    /// 收集一个类型本身和类型声明的方法上的特性
    /// </summary>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="type">待扫描类型</param>
    /// <param name="attributeType">特性类型</param>
    /// <param name="results">发现结果收集器</param>
    private static void CollectAttributedDeclarations(string pluginId, Type type, Type attributeType, List<FurionPluginAttributedType> results)
    {
        var typeName = type.FullName ?? type.Name;
        AddAttributedDeclarations(pluginId, typeName, type.GetCustomAttributesData(), attributeType, results);
        foreach (var method in type.GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
        {
            AddAttributedDeclarations(pluginId, typeName, method.GetCustomAttributesData(), attributeType, results);
        }
    }

    /// <summary>
    /// 把一组特性数据转成发现结果
    /// </summary>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="typeName">声明类型的全名</param>
    /// <param name="attributes">成员上的特性数据</param>
    /// <param name="attributeType">特性类型</param>
    /// <param name="results">发现结果收集器</param>
    private static void AddAttributedDeclarations(string pluginId, string typeName, IList<CustomAttributeData> attributes, Type attributeType, List<FurionPluginAttributedType> results)
    {
        foreach (var attribute in attributes)
        {
            if (attributeType.IsAssignableFrom(attribute.AttributeType))
            {
                results.Add(new FurionPluginAttributedType(
                    pluginId,
                    typeName,
                    attribute.AttributeType.FullName ?? attribute.AttributeType.Name,
                    SerializeAttributeData(attribute)));
            }
        }
    }

    /// <summary>
    /// 把特性实例数据写成 JSON 对象文本
    /// </summary>
    /// <remarks>
    /// 键为构造参数名或命名参数名，值为字符串，没有实参时是空对象。
    /// </remarks>
    /// <param name="attribute">特性数据</param>
    /// <returns>JSON 对象文本</returns>
    private static string SerializeAttributeData(CustomAttributeData attribute)
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, s_attributeDataWriterOptions))
        {
            writer.WriteStartObject();
            foreach (var argument in ReadAttributeArguments(attribute))
            {
                writer.WriteString(argument.Key, argument.Value);
            }

            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    /// <summary>
    /// 读取特性的构造参数与命名参数
    /// </summary>
    /// <remarks>
    /// 键按序数排序，同样的特性得到同样的载荷文本。
    /// </remarks>
    /// <param name="attribute">特性数据</param>
    /// <returns>参数名到字符串值的映射</returns>
    private static SortedDictionary<string, string?> ReadAttributeArguments(CustomAttributeData attribute)
    {
        var arguments = new SortedDictionary<string, string?>(StringComparer.Ordinal);
        var parameters = attribute.Constructor.GetParameters();
        var constructorArguments = attribute.ConstructorArguments;
        for (var index = 0; index < constructorArguments.Count; index++)
        {
            var name = index < parameters.Length && !string.IsNullOrWhiteSpace(parameters[index].Name)
                ? parameters[index].Name!
                : "arg" + index.ToString(CultureInfo.InvariantCulture);
            arguments[name] = FormatAttributeArgument(constructorArguments[index]);
        }

        foreach (var named in attribute.NamedArguments)
        {
            arguments[named.MemberName] = FormatAttributeArgument(named.TypedValue);
        }

        return arguments;
    }

    /// <summary>
    /// 把特性实参格式化为字符串
    /// </summary>
    /// <remarks>
    /// 类型实参写成类型全名，数组实参按元素用逗号拼成一个字符串。
    /// </remarks>
    /// <param name="argument">特性实参</param>
    /// <returns>字符串表示，空值返回空</returns>
    private static string? FormatAttributeArgument(CustomAttributeTypedArgument argument)
    {
        var value = argument.Value;
        return value switch
        {
            null => null,
            Type type => type.FullName ?? type.Name,
            _ => value is IReadOnlyCollection<CustomAttributeTypedArgument> values
                ? string.Join(", ", values.Select(static item => FormatAttributeArgument(item)))
                : Convert.ToString(value, CultureInfo.InvariantCulture)
        };
    }
}
