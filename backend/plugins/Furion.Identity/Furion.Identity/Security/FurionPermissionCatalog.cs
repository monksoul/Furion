// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Models;
using Furion.Plugins.Identity;
using Furion.Plugins.Registry;
using Furion.Plugins.Scanning;
using Furion.Web.Authentication;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Furion.Identity.Security;

/// <summary>
/// 汇总各插件声明的权限
/// </summary>
/// <remarks>
/// 权限清单按完整权限标识排序。
/// 数据来自大脑下发的特性载荷，不加载别的插件程序集。
/// </remarks>
internal static class FurionPermissionCatalog
{
    /// <summary>
    /// 缓存锁
    /// </summary>
    private static readonly Lock s_sync = new();

    /// <summary>
    /// 上次扫描的插件签名
    /// </summary>
    private static string? s_cachedSignature;

    /// <summary>
    /// 已缓存的权限目录
    /// </summary>
    private static PermissionDefinition[]? s_cachedCatalog;

    /// <summary>
    /// 生成或复用权限目录
    /// </summary>
    /// <param name="scanner">插件扫描器</param>
    /// <returns>按完整权限标识排序的权限定义清单</returns>
    /// <exception cref="ArgumentNullException">扫描器为空时抛出</exception>
    /// <exception cref="JsonException">特性数据不是合法 JSON 对象时抛出</exception>
    public static PermissionDefinition[] Build(IFurionPluginTypeScanner scanner)
    {
        ArgumentNullException.ThrowIfNull(scanner);

        var activePlugins = scanner.GetActivePluginAssemblies();
        var declarations = new List<(FurionActivePluginSnapshot Plugin, IReadOnlyList<FurionPluginAttributedType> Attributes)>(activePlugins.Count);
        foreach (var plugin in activePlugins)
        {
            declarations.Add((plugin, scanner.ScanAttributedTypes(new FurionPluginAttributeScanRequest(plugin.PluginId, typeof(FurionPermissionAttribute)))));
        }

        var signature = BuildSignature(declarations);

        lock (s_sync)
        {
            if (s_cachedCatalog is not null && signature == s_cachedSignature)
            {
                return s_cachedCatalog;
            }

            var entries = new Dictionary<string, Entry>(StringComparer.Ordinal);
            foreach (var (plugin, attributes) in declarations)
            {
                foreach (var attribute in attributes)
                {
                    CollectDeclaration(plugin.PluginId, attribute, entries);
                }
            }

            s_cachedCatalog = entries.Values
                .OrderBy(static entry => entry.Full, StringComparer.Ordinal)
                .Select(static entry => new PermissionDefinition(
                    entry.Full,
                    entry.DisplayName ?? Humanize(entry.Short),
                    entry.Detail,
                    ResolveGroup(entry.Short)))
                .ToArray();
            s_cachedSignature = signature;
            return s_cachedCatalog;
        }
    }

    /// <summary>
    /// 清空目录缓存
    /// </summary>
    /// <remarks>
    /// 插件停用时调用。
    /// </remarks>
    public static void Clear()
    {
        lock (s_sync)
        {
            s_cachedCatalog = null;
            s_cachedSignature = null;
        }
    }

    /// <summary>
    /// 生成缓存签名
    /// </summary>
    /// <param name="declarations">已激活插件与各自的特性发现结果</param>
    /// <returns>缓存签名</returns>
    private static string BuildSignature(IReadOnlyList<(FurionActivePluginSnapshot Plugin, IReadOnlyList<FurionPluginAttributedType> Attributes)> declarations)
    {
        var parts = new List<string>(declarations.Count);
        foreach (var (plugin, attributes) in declarations)
        {
            var declarationsText = attributes
                .Select(static attribute => string.Join('\u001f', attribute.TypeFullName, attribute.AttributeTypeName, attribute.Declaration))
                .OrderBy(static item => item, StringComparer.Ordinal);
            parts.Add(string.Join('|', plugin.PluginId, plugin.Version, plugin.AssemblyName, HashDeclarations(declarationsText)));
        }

        parts.Sort(StringComparer.Ordinal);
        return string.Join(';', parts);
    }

    /// <summary>
    /// 计算类型清单内容的哈希
    /// </summary>
    /// <param name="declarationsText">类型清单的规范化文本</param>
    /// <returns>大写十六进制哈希</returns>
    private static string HashDeclarations(IEnumerable<string> declarationsText) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', declarationsText))));

    /// <summary>
    /// 收集一条特性发现结果里的权限
    /// </summary>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="attributed">特性发现结果</param>
    /// <param name="entries">完整权限标识到目录条目的映射</param>
    /// <exception cref="JsonException">特性数据不是合法 JSON 对象时抛出</exception>
    private static void CollectDeclaration(string pluginId, FurionPluginAttributedType attributed, Dictionary<string, Entry> entries)
    {
        if (!string.Equals(attributed.AttributeTypeName, typeof(FurionPermissionAttribute).FullName, StringComparison.Ordinal))
        {
            return;
        }

        var data = ParseAttributeData(attributed.Declaration);
        if (!data.TryGetValue("permission", out var shortCode) || string.IsNullOrWhiteSpace(shortCode))
        {
            return;
        }

        data.TryGetValue("displayName", out var displayName);
        data.TryGetValue("Description", out var description);
        Add(pluginId, shortCode, displayName, description, entries);
    }

    /// <summary>
    /// 读取特性数据载荷
    /// </summary>
    /// <param name="attributeData">大脑下发的特性数据文本</param>
    /// <returns>参数名到字符串值的映射</returns>
    /// <exception cref="JsonException">特性数据不是合法 JSON 对象时抛出</exception>
    private static Dictionary<string, string?> ParseAttributeData(string attributeData)
    {
        using var document = JsonDocument.Parse(attributeData);
        if (document.RootElement.ValueKind != JsonValueKind.Object)
        {
            throw new JsonException("The attribute data payload must be a JSON object.");
        }

        var data = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var property in document.RootElement.EnumerateObject())
        {
            data[property.Name] = property.Value.ValueKind == JsonValueKind.String ? property.Value.GetString() : null;
        }

        return data;
    }

    /// <summary>
    /// 登记权限，重复声明时首个非空名称生效
    /// </summary>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="shortCode">插件内原始短码</param>
    /// <param name="displayName">人类可读名称，可能为空</param>
    /// <param name="description">更详细说明，可能为空</param>
    /// <param name="entries">完整权限标识到目录条目的映射</param>
    private static void Add(string pluginId, string shortCode, string? displayName, string? description, Dictionary<string, Entry> entries)
    {
        var full = FurionPluginCodeQualifier.Qualify(pluginId, shortCode);
        if (entries.TryGetValue(full, out var existing))
        {
            existing.DisplayName ??= displayName;
            existing.Detail ??= description;
            return;
        }

        entries[full] = new Entry
        {
            Full = full,
            Short = shortCode,
            DisplayName = displayName,
            Detail = description
        };
    }

    /// <summary>
    /// 取权限短码的分组部分
    /// </summary>
    /// <param name="shortCode">插件内原始短码</param>
    /// <returns>分组标识，没有分段时返回原短码</returns>
    private static string ResolveGroup(string shortCode)
    {
        var index = shortCode.LastIndexOf('.');
        return index > 0 ? shortCode[..index] : shortCode;
    }

    /// <summary>
    /// 把权限短码转成可读名称
    /// </summary>
    /// <param name="shortCode">插件内原始短码，如 <c>roles.view</c></param>
    /// <returns>可读名称，如 <c>Roles View</c></returns>
    private static string Humanize(string shortCode)
    {
        var segments = shortCode.Replace('_', ' ').Split('.', StringSplitOptions.RemoveEmptyEntries);
        var text = string.Join(' ', segments.Select(static segment =>
            segment.Length > 0 && char.IsLower(segment[0])
                ? char.ToUpperInvariant(segment[0]) + segment[1..]
                : segment));
        return text.Length == 0 ? shortCode : text;
    }

    /// <summary>
    /// 一条权限目录数据
    /// </summary>
    private sealed class Entry
    {
        /// <summary>
        /// 完整权限标识
        /// </summary>
        public required string Full { get; init; }

        /// <summary>
        /// 插件内原始短码
        /// </summary>
        public required string Short { get; init; }

        /// <summary>
        /// 人类可读名称，可能为空
        /// </summary>
        public string? DisplayName { get; set; }

        /// <summary>
        /// 更详细说明，可能为空
        /// </summary>
        public string? Detail { get; set; }
    }
}
