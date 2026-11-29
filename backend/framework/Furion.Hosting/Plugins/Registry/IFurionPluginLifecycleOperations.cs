// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Dependency;
using Furion.Plugins.Manifest;

namespace Furion.Plugins.Registry;

/// <summary>
/// 插件生命周期操作面
/// </summary>
/// <remarks>
/// 仅宿主与管理控制台槽位插件可用，普通插件不能装卸或启停别的插件。
/// 槽位由清单的 <c>mountAt</c> 取 <c>admin</c> 指定。
/// 只读查询见 <see cref="IFurionPluginQuery"/>，完整管理面见 <see cref="IFurionPluginAdministration"/>。
/// </remarks>
public interface IFurionPluginLifecycleOperations
{
    /// <summary>
    /// 装载持久化插件记录
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    Task InitializeAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// 安装插件
    /// </summary>
    /// <param name="package">插件包流，zip 格式</param>
    /// <param name="options">安装选项，默认空表示使用默认设置</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>本次安装的插件链，依赖的插件在前</returns>
    /// <exception cref="ArgumentNullException">插件包流为空时抛出</exception>
    /// <exception cref="FurionPluginAlreadyInstalledException">同标识已安装且没有开启替换时抛出</exception>
    /// <exception cref="FurionPluginPackageException">包格式、大小或签名不合法时抛出</exception>
    /// <exception cref="FurionPluginVersionException">目标 Furion 版本或目标框架与宿主不兼容时抛出</exception>
    /// <exception cref="FurionPluginDependencyException">依赖缺失、被禁用、版本不满足或有依赖环时抛出</exception>
    /// <exception cref="FurionPluginOperationException">标识被保留或根前端被占用等不允许安装时抛出</exception>
    Task<IReadOnlyList<FurionPluginRecord>> InstallAsync(Stream package, FurionInstallOptions? options = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// 升级已安装插件到包内版本
    /// </summary>
    /// <remarks>
    /// 默认拒绝降级，保留插件的数据目录。
    /// 已启用的插件在运行期换版本，需要重启的会登记待重启。
    /// </remarks>
    /// <param name="package">插件包流，zip 格式</param>
    /// <param name="options">安装选项，默认空表示使用默认设置，替换重装固定开启</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>本次升级的插件链，依赖的插件在前</returns>
    /// <exception cref="ArgumentNullException">插件包流为空时抛出</exception>
    /// <exception cref="FurionPluginNotFoundException">目标插件没有安装时抛出</exception>
    /// <exception cref="FurionPluginPackageException">包格式、大小或签名不合法时抛出</exception>
    /// <exception cref="FurionPluginVersionException">目标 Furion 版本或目标框架与宿主不兼容时抛出</exception>
    /// <exception cref="FurionPluginDependencyException">依赖缺失、被禁用、版本不满足或有依赖环时抛出</exception>
    /// <exception cref="FurionPluginOperationException">拒绝降级或根前端被占用等操作不允许时抛出</exception>
    Task<IReadOnlyList<FurionPluginRecord>> UpgradeAsync(Stream package, FurionInstallOptions? options = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// 卸载插件
    /// </summary>
    /// <remarks>
    /// 返回时插件运行时已停用，安装目录在装载上下文确证回收后才删除。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <param name="options">卸载选项，默认空表示使用默认设置</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>本次卸载的插件链，反向依赖者在前</returns>
    /// <exception cref="ArgumentException">插件标识为空时抛出</exception>
    /// <exception cref="FurionPluginNotFoundException">插件没有安装时抛出</exception>
    /// <exception cref="FurionPluginOperationException">大脑不可移除、系统插件受保护或开发来源不可管理时抛出</exception>
    /// <exception cref="FurionPluginDependencyException">不级联且仍存在反向依赖者时抛出</exception>
    Task<IReadOnlyList<FurionPluginRecord>> UninstallAsync(string pluginId, FurionUninstallOptions? options = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// 启用插件
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>本次启用的插件链，依赖的插件在前</returns>
    /// <exception cref="ArgumentException">插件标识为空时抛出</exception>
    /// <exception cref="FurionPluginNotFoundException">插件没有安装时抛出</exception>
    /// <exception cref="FurionPluginDependencyException">依赖缺失、循环依赖或版本不符时抛出</exception>
    /// <exception cref="FurionPluginOperationException">根前端被占用等不允许启用时抛出</exception>
    Task<IReadOnlyList<FurionPluginRecord>> EnableAsync(string pluginId, CancellationToken cancellationToken = default);

    /// <summary>
    /// 禁用插件
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="options">禁用选项，默认空表示使用默认设置</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>本次禁用的插件链，反向依赖者在前</returns>
    /// <exception cref="ArgumentException">插件标识为空时抛出</exception>
    /// <exception cref="FurionPluginNotFoundException">插件没有安装时抛出</exception>
    /// <exception cref="FurionPluginOperationException">系统插件受保护或开发来源不可管理时抛出</exception>
    /// <exception cref="FurionPluginDependencyException">没有级联禁用且仍存在反向依赖者时抛出</exception>
    Task<IReadOnlyList<FurionPluginRecord>> DisableAsync(string pluginId, FurionDisableOptions? options = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// 重新加载已启用的插件
    /// </summary>
    /// <remarks>
    /// 停止后从原安装目录重新激活，不替换包，不改变启用状态。
    /// 旧装载上下文仍存活时激活新副本服务，并登记待重启条目。
    /// 有反向依赖者、待重启项或插件未启用时拒绝。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <param name="options">重载选项，默认空表示使用默认设置</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>本次重载的插件链，只有目标插件一条</returns>
    /// <exception cref="ArgumentException">插件标识为空时抛出</exception>
    /// <exception cref="FurionPluginNotFoundException">插件没有安装时抛出</exception>
    /// <exception cref="FurionPluginOperationException">插件未启用、未允许系统插件或有待重启项时抛出</exception>
    /// <exception cref="FurionPluginDependencyException">存在反向依赖者时抛出</exception>
    Task<IReadOnlyList<FurionPluginRecord>> ReloadAsync(string pluginId, FurionReloadOptions? options = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// 补给付费插件许可
    /// </summary>
    /// <param name="pluginId">目标插件标识</param>
    /// <param name="licenseDocument">许可文档原文</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="ArgumentException">插件标识为空时抛出</exception>
    /// <exception cref="ArgumentNullException">许可文档为空时抛出</exception>
    /// <exception cref="FurionPluginNotFoundException">目标插件没有安装时抛出</exception>
    Task ProvisionLicenseAsync(string pluginId, string licenseDocument, CancellationToken cancellationToken = default);
}
