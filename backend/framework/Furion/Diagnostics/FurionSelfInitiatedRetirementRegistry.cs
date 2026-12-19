// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Diagnostics;

/// <summary>
/// 登记由插件自身请求发起停用的装载上下文
/// </summary>
/// <remarks>
/// 记下由插件自身端点处理升级或重载请求的插件标识与被停用的装载上下文。
/// 最多登记 256 个装载上下文。
/// </remarks>
internal static class FurionSelfInitiatedRetirementRegistry
{
    /// <summary>
    /// 登记条目上限
    /// </summary>
    private const int MaxEntries = 256;

    /// <summary>
    /// 登记表同步锁
    /// </summary>
    private static readonly Lock s_syncRoot = new();

    /// <summary>
    /// 已登记的插件标识与装载上下文弱引用
    /// </summary>
    private static readonly List<(string PluginId, WeakReference<AssemblyLoadContext> Context)> s_entries = [];

    /// <summary>
    /// 登记插件由自身请求发起停用
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="context">被停用的装载上下文</param>
    internal static void Record(string pluginId, AssemblyLoadContext context)
    {
        if (string.IsNullOrWhiteSpace(pluginId) || context is null)
        {
            return;
        }

        lock (s_syncRoot)
        {
            s_entries.RemoveAll(static entry => !entry.Context.TryGetTarget(out _));
            if (s_entries.Count >= MaxEntries)
            {
                return;
            }

            s_entries.Add((pluginId, new WeakReference<AssemblyLoadContext>(context)));
        }
    }

    /// <summary>
    /// 判断装载上下文是否由插件自身请求发起停用
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="unloadedContext">已卸载装载上下文弱引用</param>
    /// <returns>已登记返回真</returns>
    internal static bool Contains(string pluginId, WeakReference<AssemblyLoadContext>? unloadedContext)
    {
        if (unloadedContext is null || !unloadedContext.TryGetTarget(out var target))
        {
            return false;
        }

        lock (s_syncRoot)
        {
            foreach (var entry in s_entries)
            {
                if (string.Equals(entry.PluginId, pluginId, StringComparison.Ordinal)
                    && entry.Context.TryGetTarget(out var recorded)
                    && ReferenceEquals(recorded, target))
                {
                    return true;
                }
            }
        }

        return false;
    }
}
