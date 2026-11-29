// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.SignalR;

namespace Furion.Tests.SignalRPlugin;

/// <summary>
/// 带插件权限声明标注的 SignalR 探针 hub
/// </summary>
/// <remarks>
/// 类型权限在协商期校验，方法权限在调用前由 hub 过滤器校验。
/// </remarks>
[FurionPermission("signalr.spike")]
public sealed class PermissionHub : Hub
{
    /// <summary>
    /// 返回固定文本
    /// </summary>
    /// <returns>固定文本</returns>
    public string Ping() => "permission-pong";

    /// <summary>
    /// 返回方法级授权后的固定文本
    /// </summary>
    /// <returns>固定文本</returns>
    [FurionPermission("signalr.invoke")]
    public string Secured() => "secured-pong";
}
