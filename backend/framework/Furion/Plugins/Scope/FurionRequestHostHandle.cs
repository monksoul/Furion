// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Scope;

/// <summary>
/// 一次请求的宿主作用域句柄
/// </summary>
/// <param name="services">本次请求的宿主作用域服务提供器</param>
internal sealed class FurionRequestHostHandle(IServiceProvider services)
{
    /// <summary>
    /// 本次请求的宿主作用域服务提供器
    /// </summary>
    public IServiceProvider? Services { get; private set; } = services;

    /// <summary>
    /// 清空句柄持有的服务提供器
    /// </summary>
    /// <remarks>
    /// 清空后句柄仍可引用，不再返回服务提供器。
    /// </remarks>
    public void Clear() => Services = null;
}
