// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Text.Json;

namespace Furion.Plugins.Registry;

/// <summary>
/// 插件注册中心
/// </summary>
/// <remarks>
/// 在管理面与查询面之外补充大脑内部需要的成员。
/// </remarks>
internal interface IFurionPluginRegistry : IFurionPluginLifecycleAdministration
{
    /// <summary>
    /// 查找插件记录
    /// </summary>
    /// <remarks>
    /// 先查已安装记录，再查开发模式记录，都没有时为空。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <returns>插件记录，没有时为空</returns>
    FurionPluginRecord? FindActive(string pluginId) => Find(pluginId);

    /// <summary>
    /// 查找当前占用根前端的活跃插件记录
    /// </summary>
    /// <remarks>
    /// 根前端指挂在网站根地址上的前端界面。
    /// 默认返回空。
    /// </remarks>
    /// <returns>根前端插件记录，没有声明或插件未激活时为空</returns>
    FurionPluginRecord? FindActiveRootMount() => null;

    /// <summary>
    /// 查找当前占用管理控制台前端的活跃插件记录
    /// </summary>
    /// <remarks>
    /// 管理控制台指管理后台界面。
    /// 默认返回空。
    /// </remarks>
    /// <returns>管理控制台插件记录，没有声明或插件未激活时为空</returns>
    FurionPluginRecord? FindActiveAdminMount() => null;

    /// <summary>
    /// 安装随宿主分发的内置插件包
    /// </summary>
    /// <remarks>
    /// 默认不支持。
    /// </remarks>
    /// <param name="package">插件包流，zip 格式</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>安装完成返回真，被开发模式插件源覆盖而跳过时返回假</returns>
    /// <exception cref="NotSupportedException">调用默认实现时抛出</exception>
    Task<bool> TryInstallBundledAsync(Stream package, CancellationToken cancellationToken)
        => throw new NotSupportedException("Bundled plugin installation is only provided by the brain.");

    /// <summary>
    /// 查询消费方对提供者的声明选项
    /// </summary>
    /// <remarks>
    /// 默认实现返回空。
    /// 消费方指声明依赖的插件，提供者指被依赖的插件。
    /// </remarks>
    /// <param name="consumerPluginId">消费方插件标识</param>
    /// <param name="providerPluginId">提供者插件标识</param>
    /// <returns>声明选项，没有声明时为空</returns>
    JsonElement? FindDependencyOptions(string consumerPluginId, string providerPluginId) => null;
}
