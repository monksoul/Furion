// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Registry;

/// <summary>
/// 插件入口契约
/// </summary>
/// <remarks>
/// 插件程序集里实现本接口的类型就是插件入口。
/// 清单的 <c>entry</c> 字段指向入口程序集文件名。
/// </remarks>
public interface IFurionPlugin
{
    /// <summary>
    /// 插件启动
    /// </summary>
    /// <param name="context">插件上下文</param>
    /// <param name="cancellationToken">取消令牌</param>
    Task StartAsync(IFurionPluginContext context, CancellationToken cancellationToken = default);

    /// <summary>
    /// 插件停止
    /// </summary>
    /// <param name="context">插件上下文</param>
    /// <param name="cancellationToken">取消令牌</param>
    Task StopAsync(IFurionPluginContext context, CancellationToken cancellationToken = default);
}
