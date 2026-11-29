// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Web.Endpoints;

/// <summary>
/// 插件路由前缀冲突异常
/// </summary>
/// <remarks>
/// 控制器路由或端点路径已经带插件公开前缀时抛出。
/// </remarks>
/// <param name="message">异常消息</param>
internal sealed class FurionPluginRoutePrefixException(string message) : FurionException(FurionDefaults.PluginRoutePrefixConflictCode, message);
