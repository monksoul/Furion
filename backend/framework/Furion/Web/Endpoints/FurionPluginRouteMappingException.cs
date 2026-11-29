// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Web.Endpoints;

/// <summary>
/// 插件路由映射冲突异常
/// </summary>
/// <remarks>
/// 端点或控制器路由与已登记路由同方法同模板时抛出。
/// 路由登记直接失败，后登记的不会覆盖先登记的。
/// 根位置与管理槽路由不区分插件，插件槽路由只与同一插件的路由比较。
/// </remarks>
/// <param name="message">异常消息</param>
internal sealed class FurionPluginRouteMappingException(string message) : FurionException(FurionDefaults.PluginRouteMappingConflictCode, message);
