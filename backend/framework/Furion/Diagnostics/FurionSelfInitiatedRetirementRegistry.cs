// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Diagnostics;

/// <summary>
/// 登记由插件自身请求发起停用的插件
/// </summary>
/// <remarks>
/// 记下由插件自身端点处理升级或重载请求的插件标识。
/// 最多登记 256 个插件。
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
    /// 已登记的插件标识集合
    /// </summary>
    private static readonly HashSet<string> s_entries = new(StringComparer.Ordinal);

    /// <summary>
    /// 登记插件由自身请求发起停用
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    internal static void Record(string pluginId)
    {
        if (string.IsNullOrWhiteSpace(pluginId))
        {
            return;
        }

        lock (s_syncRoot)
        {
            if (s_entries.Count >= MaxEntries && !s_entries.Contains(pluginId))
            {
                return;
            }

            s_entries.Add(pluginId);
        }
    }

    /// <summary>
    /// 判断插件是否由自身请求发起停用
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <returns>已登记返回真</returns>
    internal static bool Contains(string pluginId)
    {
        lock (s_syncRoot)
        {
            return s_entries.Contains(pluginId);
        }
    }

    /// <summary>
    /// 移除插件的登记
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    internal static void Remove(string pluginId)
    {
        lock (s_syncRoot)
        {
            s_entries.Remove(pluginId);
        }
    }
}
