// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.Mvc;

namespace Furion.Tests.SignalRPlugin;

/// <summary>
/// 对照控制器与 hub 授权结果的 HTTP 接口
/// </summary>
/// <remarks>
/// 接口声明的权限码与同插件 hub 相同。
/// 比较两边响应就能看出授权判断是否一致。
/// </remarks>
[FurionPermission("signalr.spike")]
[Route("parity")]
public sealed class SignalRParityController : ControllerBase
{
    /// <summary>
    /// 返回固定字符串 parity-pong
    /// </summary>
    /// <returns>固定字符串 parity-pong</returns>
    [HttpGet("ping")]
    public string Ping() => "parity-pong";
}
