// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Security;
using Furion.Mvc;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Furion.Identity.Controllers;

/// <summary>
/// 首次管理员初始化控制器
/// </summary>
/// <remarks>
/// 提供初始化状态查询与首次管理员创建接口。
/// </remarks>
/// <param name="setup">首次管理员初始化服务</param>
[FurionController]
[Route("setup")]
public sealed class SetupController(FurionIdentitySetupService setup) : ControllerBase
{
    /// <summary>
    /// 客户端 IP 固定窗口限流策略名，与宿主认证入口共用
    /// </summary>
    private const string IpRateLimitPolicy = "furion-ip-fixed";

    /// <summary>
    /// 读取初始化状态
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>初始化状态</returns>
    [HttpGet("status")]
    [AllowAnonymous]
    [EnableRateLimiting(IpRateLimitPolicy)]
    public async Task<IActionResult> Status(CancellationToken cancellationToken)
    {
        var status = await setup.GetStatusAsync(cancellationToken).ConfigureAwait(false);
        return new OkObjectResult(status);
    }

    /// <summary>
    /// 初始化第一个管理员
    /// </summary>
    /// <param name="request">初始化请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>新管理员标识与用户名</returns>
    /// <exception cref="FurionIdentityException">初始化被占用、令牌无效、已有用户或输入校验失败时抛出</exception>
    [HttpPost("initialize")]
    [AllowAnonymous]
    [EnableRateLimiting(IpRateLimitPolicy)]
    [Consumes("application/json")]
    public async Task<IActionResult> Initialize([FromBody] SetupInitializeRequest request, CancellationToken cancellationToken)
    {
        if (request is null)
        {
            throw FurionIdentityException.SetupTokenInvalid();
        }

        var result = await setup.InitializeAsync(request.Token, request.Username, request.DisplayName ?? string.Empty, request.Password, cancellationToken).ConfigureAwait(false);
        return new OkObjectResult(result);
    }

    /// <summary>
    /// 初始化请求
    /// </summary>
    /// <param name="Token">初始化令牌</param>
    /// <param name="Username">管理员用户名</param>
    /// <param name="DisplayName">管理员显示名，空时使用用户名</param>
    /// <param name="Password">管理员口令</param>
    public sealed record SetupInitializeRequest(string Token, string Username, string? DisplayName, string Password);
}
