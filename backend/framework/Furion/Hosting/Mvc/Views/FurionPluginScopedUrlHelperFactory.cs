// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;

namespace Furion.Hosting.Mvc.Views;

/// <summary>
/// 创建插件作用域 URL 帮助器的工厂
/// </summary>
/// <remarks>
/// 静态资源 ~/ 映射到插件静态资产根。
/// 动作与路由 URL 注入插件标识。
/// 宿主请求没有插件归属时行为不变。
/// </remarks>
internal sealed class FurionPluginScopedUrlHelperFactory : IUrlHelperFactory
{
    /// <summary>
    /// 原生 URL 帮助器工厂
    /// </summary>
    private readonly IUrlHelperFactory _inner;

    /// <summary>
    /// 初始化插件作用域 URL 帮助器工厂
    /// </summary>
    /// <param name="inner">原生 URL 帮助器工厂</param>
    /// <exception cref="ArgumentNullException">原生工厂为空时抛出</exception>
    public FurionPluginScopedUrlHelperFactory(IUrlHelperFactory inner)
    {
        ArgumentNullException.ThrowIfNull(inner);
        _inner = inner;
    }

    /// <inheritdoc />
    public IUrlHelper GetUrlHelper(ActionContext context) =>
        new FurionPluginScopedUrlRewriter(_inner.GetUrlHelper(context), context);
}
