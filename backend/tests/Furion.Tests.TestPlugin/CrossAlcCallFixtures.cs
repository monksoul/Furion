// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.PluginCall;
using Microsoft.AspNetCore.Http;

namespace Furion.TestPlugin;

/// <summary>
/// 跨装载上下文互调端点处理器
/// </summary>
/// <remarks>
/// 回写验签得到的调用方标识与本程序集标记类型的全名。
/// 标记类型同名，但在两个插件各自的装载上下文里是两个不同的类型对象。
/// </remarks>
public static class CrossAlcCallFixtures
{
    /// <summary>
    /// 回写调用方标识与标记类型信息
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <returns>调用方标识、标记类型全名与所在程序集名</returns>
    public static IResult WhoAmI(HttpContext context)
    {
        var caller = context.Features.Get<IFurionPluginCallerFeature>();
        var marker = typeof(CrossAlcMarker);
        return Results.Json(new CrossAlcCallReport(
            caller?.CallerPluginId ?? "unverified",
            marker.FullName ?? nameof(CrossAlcMarker),
            marker.Assembly.GetName().Name ?? string.Empty));
    }
}

/// <summary>
/// 跨装载上下文互调回执
/// </summary>
/// <param name="CallerPluginId">验签得到的调用方插件标识</param>
/// <param name="MarkerTypeName">标记类型全名</param>
/// <param name="AssemblyName">标记类型所在程序集名</param>
public sealed record CrossAlcCallReport(string CallerPluginId, string MarkerTypeName, string AssemblyName);

/// <summary>
/// 跨装载上下文身份标记
/// </summary>
/// <remarks>
/// 同一程序集装进两个插件包时，两个装载上下文里的同名类型不是同一个类型。
/// </remarks>
public sealed class CrossAlcMarker;
