// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Web.Endpoints;

namespace Furion.Modules.Activation;

/// <summary>
/// 按插件前缀保存中间件的登记表
/// </summary>
/// <remarks>
/// 保存每个插件在应用期注册的中间件，按请求路径前缀匹配。
/// 插件中间件只在自己的前缀下执行，不进入宿主和其他插件的请求路径。
/// 同一请求命中多个前缀时选最长的那个，根前端槽的空前缀优先级最低。
/// </remarks>
internal sealed class FurionPluginPipelineTable
{
    /// <summary>
    /// 按前缀索引的中间件登记项
    /// </summary>
    private readonly ConcurrentDictionary<string, Entry> _entries = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 登记或替换插件中间件
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="mount">端点挂载槽位</param>
    /// <param name="routePrefix">统一路由前缀</param>
    /// <param name="components">中间件组件，按注册顺序排列</param>
    /// <exception cref="ArgumentNullException">插件标识或中间件组件为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    public void Set(string pluginId, FurionPluginMountSlot mount, string routePrefix, IReadOnlyList<Func<RequestDelegate, RequestDelegate>> components)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        ArgumentNullException.ThrowIfNull(components);
        var prefix = BuildPrefix(mount, pluginId, routePrefix);
        _entries[prefix] = new Entry(pluginId, prefix, routePrefix, components);
    }

    /// <summary>
    /// 移除插件中间件登记
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="mount">端点挂载槽位</param>
    /// <param name="routePrefix">统一路由前缀</param>
    public void Remove(string pluginId, FurionPluginMountSlot mount, string routePrefix)
    {
        var prefix = BuildPrefix(mount, pluginId, routePrefix);
        _entries.TryRemove(prefix, out _);
    }

    /// <summary>
    /// 按请求路径匹配中间件登记项
    /// </summary>
    /// <param name="path">请求路径</param>
    /// <param name="entry">命中的登记项，未命中为空</param>
    /// <returns>路径命中某个插件前缀时返回真</returns>
    public bool TryResolve(PathString path, [MaybeNullWhen(false)] out Entry entry)
    {
        entry = null;
        if (_entries.IsEmpty)
        {
            return false;
        }

        var value = path.Value ?? string.Empty;
        var alternate = _entries.GetAlternateLookup<ReadOnlySpan<char>>();
        var end = value.Length;
        while (true)
        {
            if (alternate.TryGetValue(value.AsSpan(0, end), out var found))
            {
                entry = found;
                return true;
            }

            if (end == 0)
            {
                break;
            }

            var slash = value.LastIndexOf('/', end - 1);
            end = slash < 0 ? 0 : slash;
        }

        return false;
    }

    /// <summary>
    /// 按挂载槽位拼出中间件前缀
    /// </summary>
    /// <param name="mount">端点挂载槽位</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="routePrefix">统一路由前缀</param>
    /// <returns>带前导斜杠的前缀，根前端槽为空串</returns>
    private static string BuildPrefix(FurionPluginMountSlot mount, string pluginId, string routePrefix)
    {
        var body = mount.GetPrefixBody(pluginId, routePrefix);
        return string.IsNullOrEmpty(body) ? string.Empty : "/" + body;
    }

    /// <summary>
    /// 单个插件的中间件登记项
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="prefix">插件公开前缀，根前端槽为空串</param>
    /// <param name="routePrefix">统一路由前缀</param>
    /// <param name="components">中间件组件</param>
    internal sealed class Entry(string pluginId, string prefix, string routePrefix, IReadOnlyList<Func<RequestDelegate, RequestDelegate>> components)
    {
        /// <summary>
        /// 编译后的插件请求分支
        /// </summary>
        private RequestDelegate? _branch;

        /// <summary>
        /// 归属插件标识
        /// </summary>
        public string PluginId { get; } = pluginId;

        /// <summary>
        /// 插件公开前缀
        /// </summary>
        /// <remarks>
        /// 带前导斜杠，根前端槽为空串。
        /// </remarks>
        public string Prefix { get; } = prefix;

        /// <summary>
        /// 统一路由前缀
        /// </summary>
        /// <remarks>
        /// 自定义前缀时跨插件链接按本值拼接。
        /// </remarks>
        public string RoutePrefix { get; } = routePrefix;

        /// <summary>
        /// 取编译后的插件请求分支
        /// </summary>
        /// <param name="continuation">宿主管道后续请求委托，作为插件分支的末端</param>
        /// <returns>插件请求分支</returns>
        public RequestDelegate GetBranch(RequestDelegate continuation)
        {
            var branch = Volatile.Read(ref _branch);
            if (branch is not null)
            {
                return branch;
            }

            var pipeline = continuation;
            for (var index = components.Count - 1; index >= 0; index--)
            {
                pipeline = components[index](pipeline);
            }

            return Interlocked.CompareExchange(ref _branch, pipeline, null) ?? pipeline;
        }
    }
}
