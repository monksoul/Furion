// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Registry;

/// <summary>
/// 插件管理面
/// </summary>
/// <remarks>
/// 含生命周期管理、运行期观测与作者信任管理。
/// 仅宿主与管理控制台槽位插件可用，槽位由清单的 <c>mountAt</c> 取 <c>admin</c> 指定。
/// 只需生命周期管理时实现 <see cref="IFurionPluginLifecycleAdministration"/> 即可。
/// </remarks>
public interface IFurionPluginAdministration : IFurionPluginLifecycleAdministration, IFurionPluginRuntimeObservationAdministration, IFurionPluginTrustAdministration;
