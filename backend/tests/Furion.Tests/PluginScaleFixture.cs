// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 规模用例的插件端点夹具
/// </summary>
/// <remarks>
/// 处理器回写请求路径与已验证调用方，用来确认请求被路由到目标插件端点。
/// </remarks>
public static class PluginScaleFixture
{
    /// <summary>
    /// 回写请求路径与调用方
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <returns>请求路径与调用方</returns>
    public static string PathAndCaller(HttpContext context)
    {
        var caller = context.Features.Get<IFurionPluginCallerFeature>();
        return context.Request.Path + "|" + (caller is null ? "none" : caller.CallerPluginId);
    }
}
