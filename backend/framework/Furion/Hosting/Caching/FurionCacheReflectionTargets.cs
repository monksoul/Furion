// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Routing;

namespace Furion.Hosting.Caching;

/// <summary>
/// 缓存锚点剔除依赖的框架类型自检
/// </summary>
/// <remarks>
/// 框架内部类型改名不会产生编译期错误，只能由自检告警发现。
/// 缺失时记警告并提示能力降级。
/// </remarks>
internal static class FurionCacheReflectionTargets
{
    /// <summary>
    /// 剔除依赖的框架类型名
    /// </summary>
    internal static readonly string[] TypeNames =
    [
        "ControllerActionInvokerCache",
        "DynamicControllerEndpointMatcherPolicy"
    ];

    /// <summary>
    /// 是否已完成自检
    /// </summary>
    private static int s_checked;

    /// <summary>
    /// 查找缺失的目标类型
    /// </summary>
    /// <returns>缺失的类型名，全部存在时为空</returns>
    internal static IReadOnlyList<string> FindMissing() => FindMissing(TypeNames);

    /// <summary>
    /// 在指定类型名集合里查找缺失项
    /// </summary>
    /// <param name="typeNames">待检查的类型名</param>
    /// <returns>缺失的类型名，全部存在时为空</returns>
    /// <exception cref="ArgumentNullException">类型名集合为空时抛出</exception>
    internal static IReadOnlyList<string> FindMissing(IReadOnlyCollection<string> typeNames)
    {
        ArgumentNullException.ThrowIfNull(typeNames);
        var remaining = new HashSet<string>(typeNames, StringComparer.Ordinal);
        foreach (var assembly in new[] { typeof(ControllerActionDescriptor).Assembly, typeof(MatcherPolicy).Assembly })
        {
            foreach (var type in ReadTypes(assembly))
            {
                if (type is not null && remaining.Remove(type.Name) && remaining.Count == 0)
                {
                    return [];
                }
            }
        }

        return [.. remaining];
    }

    /// <summary>
    /// 首次剔除前自检并记录缺失目标
    /// </summary>
    /// <remarks>
    /// 每个进程只自检一次。
    /// </remarks>
    /// <param name="logger">日志记录器</param>
    /// <exception cref="ArgumentNullException">日志记录器为空时抛出</exception>
    internal static void ReportOnce(ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(logger);
        if (Interlocked.Exchange(ref s_checked, 1) != 0)
        {
            return;
        }

        var missing = FindMissing();
        if (missing.Count > 0)
        {
            logger.LogWarning(
                "Cache anchor eviction cannot find framework type(s) {MissingTypes}; process-level caches of unloaded plugins may stay referenced until the host restarts. Capability status: cache-anchor-reflection degraded.",
                string.Join(", ", missing));
        }
    }

    /// <summary>
    /// 读取程序集定义类型
    /// </summary>
    /// <param name="assembly">程序集</param>
    /// <returns>类型序列，可能含加载失败的空项</returns>
    private static IEnumerable<Type?> ReadTypes(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException exception)
        {
            return exception.Types;
        }
    }
}
