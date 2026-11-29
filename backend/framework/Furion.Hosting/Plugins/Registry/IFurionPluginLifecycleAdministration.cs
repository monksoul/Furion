// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Registry;

/// <summary>
/// 插件生命周期管理面
/// </summary>
/// <remarks>
/// 仅宿主与管理控制台槽位插件可用，普通插件不能装卸或启停别的插件。
/// 管理控制台槽位由清单的 <c>mountAt</c> 取 <c>admin</c> 指定。
/// 完整管理面见 <see cref="IFurionPluginAdministration"/>。
/// </remarks>
public interface IFurionPluginLifecycleAdministration : IFurionPluginQuery, IFurionPluginLifecycleOperations;
