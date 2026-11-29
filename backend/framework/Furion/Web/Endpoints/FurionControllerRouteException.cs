// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Web.Endpoints;

/// <summary>
/// 控制器路由冲突异常
/// </summary>
/// <remarks>
/// 同一个程序集里两个控制器落到同一个路由模板时抛出。
/// 错误码固定为 <c>route.controller_conflict</c>。
/// </remarks>
/// <param name="message">异常消息</param>
internal sealed class FurionControllerRouteException(string message) : FurionException(FurionDefaults.ControllerRouteConflictCode, message);
