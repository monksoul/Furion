// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Runtime;

namespace Furion.Hosting.Caching;

/// <summary>
/// 缓存锚点失败登记与日志输出
/// </summary>
internal static class FurionCacheAnchorReporting
{
    /// <summary>
    /// 取锚点日志记录器
    /// </summary>
    /// <param name="context">缓存失效上下文</param>
    /// <returns>日志记录器，没有日志服务时返回空</returns>
    internal static ILogger? ResolveLogger(FurionCacheEvictionContext context) =>
        context.Services.GetService<ILoggerFactory>()?.CreateLogger(FurionLogCategories.RuntimeCache);

    /// <summary>
    /// 登记释放失败原因并写警告日志
    /// </summary>
    /// <param name="context">缓存失效上下文</param>
    /// <param name="logger">日志记录器</param>
    /// <param name="subject">锚点类别名，出现在日志里</param>
    /// <param name="reason">失败原因</param>
    internal static void ReportFailure(FurionCacheEvictionContext context, ILogger? logger, string subject, string reason)
    {
        context.ReportFailure(reason);
        logger?.LogWarning(
            "{Subject} cache eviction of plugin {PluginId} failed: {Reason}; the removed plugin assembly may stay referenced until the process restarts.",
            subject, context.PluginId, reason);
    }

    /// <summary>
    /// 登记异常并写警告日志
    /// </summary>
    /// <param name="context">缓存失效上下文</param>
    /// <param name="logger">日志记录器</param>
    /// <param name="subject">锚点类别名，出现在日志里</param>
    /// <param name="target">出错的对象描述</param>
    /// <param name="exception">异常</param>
    internal static void ReportException(FurionCacheEvictionContext context, ILogger? logger, string subject, string target,
        Exception exception)
    {
        var reason = $"{target} failed with {exception.GetType().Name}: {exception.Message}";
        context.ReportFailure(reason);
        logger?.LogWarning(exception,
            "{Subject} cache eviction of plugin {PluginId} failed while {Target}; the removed plugin assembly may stay referenced until the process restarts.",
            subject, context.PluginId, target);
    }

    /// <summary>
    /// 登记取不到的必需目标并写警告日志
    /// </summary>
    /// <param name="context">缓存失效上下文</param>
    /// <param name="logger">日志记录器</param>
    /// <param name="subject">锚点类别名，出现在日志里</param>
    /// <param name="target">目标全名</param>
    internal static void ReportMissingTarget(FurionCacheEvictionContext context, ILogger? logger, string subject, string target)
    {
        context.ReportMissingTarget(target);
        logger?.LogWarning(
            "{Subject} cache eviction of plugin {PluginId} could not resolve required target {Target}; the removed plugin assembly may stay referenced until the process restarts.",
            subject, context.PluginId, target);
    }
}
