// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Razor.Hosting;

namespace Furion.Hosting.Mvc.Views;

/// <summary>
/// 插件预编译 Razor 视图部件
/// </summary>
/// <remarks>
/// 预编译视图标识符改写为 /Plugins/{插件标识}/ 下的路径。
/// 两个插件的视图相对路径相同时各命中各自的编译项。
/// 宿主程序集的视图标识符保持原路径。
/// </remarks>
internal sealed class FurionPluginCompiledRazorPart : ApplicationPart, IRazorCompiledItemProvider
{
    /// <summary>
    /// 编译项所在程序集
    /// </summary>
    private readonly Assembly _assembly;

    /// <summary>
    /// 归属插件标识
    /// </summary>
    private readonly string _pluginId;

    /// <summary>
    /// 改写后的编译项缓存
    /// </summary>
    private IReadOnlyList<RazorCompiledItem>? _items;

    /// <summary>
    /// 初始化插件预编译 Razor 部件
    /// </summary>
    /// <param name="assembly">插件程序集</param>
    /// <param name="pluginId">归属插件标识</param>
    /// <exception cref="ArgumentNullException">程序集或插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    public FurionPluginCompiledRazorPart(Assembly assembly, string pluginId)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        _assembly = assembly;
        _pluginId = pluginId;
    }

    /// <inheritdoc />
    public override string Name => _assembly.GetName().Name!;

    /// <summary>
    /// 本部件的源程序集
    /// </summary>
    internal Assembly SourceAssembly => _assembly;

    /// <inheritdoc />
    public IEnumerable<RazorCompiledItem> CompiledItems => _items ??= LoadItems();

    /// <summary>
    /// 读取程序集编译项特性并改写标识符根
    /// </summary>
    /// <returns>带插件标识根的编译项序列</returns>
    private IReadOnlyList<RazorCompiledItem> LoadItems()
    {
        var prefix = FurionDefaults.PluginViewRoot + "/" + _pluginId + "/";
        var items = new List<RazorCompiledItem>();
        foreach (var attribute in _assembly.GetCustomAttributes<RazorCompiledItemAttribute>())
        {
            var identifier = attribute.Identifier.StartsWith('/') ? attribute.Identifier : "/" + attribute.Identifier;
            var metadata = attribute.Type.GetCustomAttributes<RazorCompiledItemMetadataAttribute>(inherit: false)
                .Cast<object>()
                .ToArray();
            items.Add(new FurionRazorCompiledItem(prefix + identifier.TrimStart('/'), attribute.Kind, attribute.Type, metadata));
        }

        return items;
    }

    /// <summary>
    /// 改写标识符的编译项
    /// </summary>
    /// <param name="identifier">带插件标识根的应用相对路径</param>
    /// <param name="kind">编译项种类</param>
    /// <param name="type">编译生成的页面类型</param>
    /// <param name="metadata">编译项元数据，来自生成类型上的元数据特性</param>
    private sealed class FurionRazorCompiledItem(string identifier, string kind, Type type, IReadOnlyList<object> metadata) : RazorCompiledItem
    {
        /// <inheritdoc />
        public override string Identifier { get; } = identifier;

        /// <inheritdoc />
        public override string Kind { get; } = kind;

        /// <inheritdoc />
        public override IReadOnlyList<object> Metadata { get; } = metadata;

        /// <inheritdoc />
        public override Type Type { get; } = type;
    }
}
