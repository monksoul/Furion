// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.Plugins.Scope;

namespace Furion.Plugin1;

/// <summary>
/// 插件入口
/// </summary>
/// <remarks>
/// 大脑在激活时调用 <see cref="StartAsync"/>，在停用或卸载时调用 <see cref="StopAsync"/>。
/// 自己创建的可释放对象登记到 <see cref="IFurionPluginContext.Resources"/>，由大脑统一释放。
/// </remarks>
public sealed class Plugin : IFurionPlugin
{
    /// <inheritdoc />
    /// <remarks>
    /// 订阅事件用 <see cref="IFurionPluginContext.EventBus"/>。
    /// 把返回的订阅句柄登记到 <see cref="IFurionPluginContext.Resources"/>，停用或卸载时大脑退订。
    /// </remarks>
    public Task StartAsync(IFurionPluginContext context, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <inheritdoc />
    /// <remarks>
    /// 登记到 <see cref="IFurionPluginContext.Resources"/> 的对象由大脑释放，这里只收尾未登记的资源。
    /// </remarks>
    public Task StopAsync(IFurionPluginContext context, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}
