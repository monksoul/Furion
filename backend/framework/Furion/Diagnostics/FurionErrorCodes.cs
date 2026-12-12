// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Identity;
using Furion.Plugins.Loading;

namespace Furion.Diagnostics;

/// <summary>
/// 拼接异常对外的完整错误码
/// </summary>
/// <remarks>
/// 完整错误码由归属插件标识与业务短码拼成。
/// 框架自身异常保留短码，插件自定义异常按传入的归属拼码。
/// 拼接规则与权限码共用 <see cref="FurionPluginCodeQualifier.Qualify"/>。
/// </remarks>
internal static class FurionErrorCodes
{
    /// <summary>
    /// 解析异常对外的完整错误码
    /// </summary>
    /// <remarks>
    /// 异常自带归属插件标识时优先用自带的，否则用传入的归属。
    /// 框架自身异常不按传入的归属加插件前缀，保留固定码。
    /// 异常与参数都没有归属时返回短码。
    /// </remarks>
    /// <param name="pluginId">边界归属插件标识，空表示大脑自身异常</param>
    /// <param name="exception">已捕获的异常</param>
    /// <returns>完整错误码</returns>
    /// <param name="logger">日志记录器，默认空</param>
    /// <returns>完整错误码</returns>
    /// <exception cref="ArgumentNullException">异常为空时抛出</exception>
    public static string Resolve(string? pluginId, FurionException exception, ILogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(exception);
        if (!string.IsNullOrWhiteSpace(exception.SourcePluginId))
        {
            return PrefixOrShortCode(exception.SourcePluginId, exception.Code, "exception", logger);
        }

        if (string.IsNullOrWhiteSpace(pluginId) || IsFrameworkExceptionType(exception))
        {
            return exception.Code;
        }

        return PrefixOrShortCode(pluginId, exception.Code, "boundary", logger);
    }

    /// <summary>
    /// 拼接归属前缀，归属非法时回退短码
    /// </summary>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="code">业务短码</param>
    /// <param name="source">归属来源</param>
    /// <param name="logger">日志记录器</param>
    /// <returns>完整错误码或短码</returns>
    private static string PrefixOrShortCode(string pluginId, string code, string source, ILogger? logger)
    {
        if (FurionPluginIds.IsValid(pluginId))
        {
            return FurionPluginCodeQualifier.Qualify(pluginId, code);
        }

        logger?.LogWarning("The {Source} plugin id {PluginId} is not a valid plugin id; the error code {Code} is reported without a plugin prefix.", source, pluginId, code);
        return code;
    }

    /// <summary>
    /// 判断异常类型是否来自框架程序集
    /// </summary>
    /// <param name="exception">已捕获的异常</param>
    /// <returns>框架异常返回真</returns>
    private static bool IsFrameworkExceptionType(FurionException exception) =>
        exception.GetType().Assembly.GetName().Name is { } assemblyName && FurionHostAssemblyNames.IsFrameworkAssembly(assemblyName);
}
