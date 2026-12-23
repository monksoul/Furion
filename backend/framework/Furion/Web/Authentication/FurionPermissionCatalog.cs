// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Identity;
using Furion.Plugins.Registry;
using Furion.Plugins.Registry.Events;
using Furion.Plugins.Scanning;

namespace Furion.Web.Authentication;

/// <summary>
/// 权限目录实现
/// </summary>
/// <remarks>
/// 数据来自插件扫描面，只含名字与特性数据，不持有插件类型。
/// 目录按已激活插件清单缓存，插件装卸、升级或重载后重建。
/// </remarks>
/// <param name="scanner">插件扫描器</param>
/// <param name="eventBus">事件总线，默认空时不订阅插件重载事件</param>
internal sealed class FurionPermissionCatalog(IFurionPluginTypeScanner scanner, IFurionEventBus? eventBus = null) : IFurionPermissionCatalog
{
    /// <summary>
    /// 缓存锁
    /// </summary>
    private readonly Lock _sync = new();

    /// <summary>
    /// 上一次目录对应的已激活插件清单
    /// </summary>
    private string? _key;

    /// <summary>
    /// 已缓存的权限目录
    /// </summary>
    private IReadOnlyList<FurionPermissionDefinition>? _cached;

    /// <summary>
    /// 失效计数，扫描期间发生变化时不写缓存
    /// </summary>
    private int _generation;

    /// <summary>
    /// 订阅插件重载与升级事件
    /// </summary>
    public void Subscribe()
    {
        if (eventBus is null)
        {
            return;
        }

        _ = FurionOwnedEventSubscription.Subscribe<FurionPluginReloadedEvent>(eventBus, OnPluginChanged, FurionDefaults.BrainId);
        _ = FurionOwnedEventSubscription.Subscribe<FurionPluginUpgradedEvent>(eventBus, OnPluginChanged, FurionDefaults.BrainId);
    }

    /// <inheritdoc />
    /// <exception cref="JsonException">特性数据不是合法 JSON 对象时抛出</exception>
    public IReadOnlyList<FurionPermissionDefinition> List()
    {
        var plugins = scanner.GetActivePluginAssemblies();
        var key = BuildKey(plugins);
        int generation;
        lock (_sync)
        {
            if (_cached is not null && string.Equals(key, _key, StringComparison.Ordinal))
            {
                return _cached;
            }

            generation = _generation;
        }

        var entries = Build(plugins);

        lock (_sync)
        {
            if (generation != _generation)
            {
                return entries;
            }

            _cached = entries;
            _key = key;
            return _cached;
        }
    }

    /// <summary>
    /// 插件重载或升级后丢弃缓存
    /// </summary>
    /// <typeparam name="T">事件类型</typeparam>
    /// <param name="payload">事件负载</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>丢弃任务</returns>
    private Task OnPluginChanged<T>(T payload, CancellationToken cancellationToken)
    {
        Invalidate();
        return Task.CompletedTask;
    }

    /// <summary>
    /// 丢弃缓存
    /// </summary>
    private void Invalidate()
    {
        lock (_sync)
        {
            _cached = null;
            _key = null;
            _generation++;
        }
    }

    /// <summary>
    /// 生成已激活插件清单的缓存键
    /// </summary>
    /// <param name="plugins">已激活插件清单</param>
    /// <returns>缓存键</returns>
    private static string BuildKey(IReadOnlyList<FurionActivePluginSnapshot> plugins)
    {
        var parts = new List<string>(plugins.Count);
        foreach (var plugin in plugins)
        {
            parts.Add(string.Join('|', plugin.PluginId, plugin.Version, plugin.AssemblyName));
        }

        parts.Sort(StringComparer.Ordinal);
        return string.Join(';', parts);
    }

    /// <summary>
    /// 扫描已激活插件并生成权限目录
    /// </summary>
    /// <param name="plugins">已激活插件清单</param>
    /// <returns>按完整权限码排序的只读目录</returns>
    /// <exception cref="JsonException">特性数据不是合法 JSON 对象时抛出</exception>
    private IReadOnlyList<FurionPermissionDefinition> Build(IReadOnlyList<FurionActivePluginSnapshot> plugins)
    {
        var entries = new Dictionary<string, Entry>(StringComparer.Ordinal);
        foreach (var plugin in plugins)
        {
            var attributes = scanner.ScanAttributedTypes(new FurionPluginAttributeScanRequest(plugin.PluginId, typeof(FurionPermissionAttribute)));
            foreach (var attribute in attributes)
            {
                Collect(plugin.PluginId, attribute, entries);
            }
        }

        return Array.AsReadOnly([.. entries.Values
            .OrderBy(static entry => entry.Full, StringComparer.Ordinal)
            .Select(static entry => new FurionPermissionDefinition(entry.Full, entry.PluginId, entry.Short, entry.DisplayName ?? Humanize(entry.Short), entry.Detail))]);
    }

    /// <summary>
    /// 收集一条特性发现结果里的权限声明
    /// </summary>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="attributed">特性发现结果</param>
    /// <param name="entries">完整权限码到目录条目的映射</param>
    /// <exception cref="JsonException">特性数据不是合法 JSON 对象时抛出</exception>
    private static void Collect(string pluginId, FurionPluginAttributedType attributed, Dictionary<string, Entry> entries)
    {
        if (!string.Equals(attributed.AttributeTypeName, typeof(FurionPermissionAttribute).FullName, StringComparison.Ordinal))
        {
            return;
        }

        var data = ReadDeclaration(attributed.Declaration);
        if (!data.TryGetValue("permission", out var shortCode) || string.IsNullOrWhiteSpace(shortCode))
        {
            return;
        }

        data.TryGetValue("displayName", out var displayName);
        data.TryGetValue("Description", out var description);
        var full = FurionPluginCodeQualifier.Qualify(pluginId, shortCode);
        if (entries.TryGetValue(full, out var existing))
        {
            existing.DisplayName ??= displayName;
            existing.Detail ??= description;
            return;
        }

        entries[full] = new Entry(full, pluginId, shortCode, displayName, description);
    }

    /// <summary>
    /// 读取特性数据载荷
    /// </summary>
    /// <param name="declaration">特性数据文本</param>
    /// <returns>参数名到字符串值的映射</returns>
    /// <exception cref="JsonException">特性数据不是合法 JSON 对象时抛出</exception>
    private static Dictionary<string, string?> ReadDeclaration(string declaration)
    {
        using var document = JsonDocument.Parse(declaration);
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
    /// 把权限短码转成可读名称
    /// </summary>
    /// <param name="shortCode">插件内短码</param>
    /// <returns>可读名称</returns>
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
    /// <param name="full">完整权限码</param>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="shortCode">插件内短码</param>
    /// <param name="displayName">可读名称，没有时为空</param>
    /// <param name="detail">说明，没有时为空</param>
    private sealed class Entry(string full, string pluginId, string shortCode, string? displayName, string? detail)
    {
        /// <summary>
        /// 完整权限码
        /// </summary>
        public string Full { get; } = full;

        /// <summary>
        /// 归属插件标识
        /// </summary>
        public string PluginId { get; } = pluginId;

        /// <summary>
        /// 插件内短码
        /// </summary>
        public string Short { get; } = shortCode;

        /// <summary>
        /// 可读名称，没有时为空
        /// </summary>
        public string? DisplayName { get; set; } = displayName;

        /// <summary>
        /// 说明，没有时为空
        /// </summary>
        public string? Detail { get; set; } = detail;
    }
}
