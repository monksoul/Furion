// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Hosting.PlatformModules;

/// <summary>
/// 一次请求只包装一次插件作用域的标记
/// </summary>
internal static class FurionPluginScopeMarker
{
    /// <summary>
    /// 标记键
    /// </summary>
    private const string ItemKey = "__furion_plugin_scope";

    /// <summary>
    /// 尝试占用本次请求的插件作用域名额
    /// </summary>
    /// <param name="context">当前请求上下文</param>
    /// <returns>首次占用返回真，已占用返回假</returns>
    /// <exception cref="ArgumentNullException">请求上下文为空时抛出</exception>
    public static bool TryBegin(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return !context.Items.ContainsKey(ItemKey) && context.Items.TryAdd(ItemKey, true);
    }
}
