// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting;
using Furion.Plugins.Packaging;
using Furion.Plugins.Registry;
using Furion.Sandbox.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace Furion.Sandbox.Controllers;

/// <summary>
/// 插件管理控制器的包操作链
/// </summary>
/// <remarks>
/// 上传安装与源安装共用同一套信任确认与保留身份重试流程。
/// </remarks>
public sealed partial class PluginsController
{
    /// <summary>
    /// 对已转储到临时文件的插件包执行安装或升级链
    /// </summary>
    /// <remarks>
    /// 每次重试前把包流位置归零。
    /// 未批准作者或未确认保留身份时回 409，确认后各重试一次。
    /// </remarks>
    /// <param name="user">当前请求用户</param>
    /// <param name="package">已转储的插件包流</param>
    /// <param name="approve">是否批准不受信作者并重试</param>
    /// <param name="overrideReservedIdentity">是否对保留身份冲突显式强制并重试</param>
    /// <param name="optionsFactory">按保留身份覆盖状态创建安装选项</param>
    /// <param name="operation">安装或升级操作</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>操作链响应</returns>
    private async Task<IActionResult> HandleSpooledPackageAsync(
        ClaimsPrincipal? user,
        Stream package,
        bool approve,
        bool overrideReservedIdentity,
        Func<bool, FurionInstallOptions> optionsFactory,
        Func<Stream, FurionInstallOptions, CancellationToken, Task<IReadOnlyList<FurionPluginRecord>>> operation,
        CancellationToken cancellationToken)
    {
        var approved = false;
        var identityOverridden = false;
        while (true)
        {
            if (package.CanSeek)
            {
                package.Position = 0;
            }

            try
            {
                var chain = await operation(package, optionsFactory(identityOverridden), cancellationToken).ConfigureAwait(false);
                return new OkObjectResult(FurionSandboxOperationResult.From(chain));
            }
            catch (FurionPluginOperationException exception) when (exception.Details is FurionPackageTrustDenial denial)
            {
                if (!approve || approved)
                {
                    return new ConflictObjectResult(new FurionSandboxTrustDenial(denial.PluginId, denial.Fingerprint, denial.Signer, exception.Code, exception.Message));
                }

                if (!HasTrustPermission(user, identity?.PluginId))
                {
                    return new StatusCodeResult(StatusCodes.Status403Forbidden);
                }

                approved = true;
                await administration.ApproveAuthorAsync(denial.Fingerprint, denial.Signer, OperatorName, cancellationToken).ConfigureAwait(false);
                RecordTrustApprovalAudit(denial.Fingerprint);
            }
            catch (FurionPluginOperationException exception) when (exception.Details is FurionReservedIdentityDenial identityDenial)
            {
                if (!overrideReservedIdentity || identityOverridden)
                {
                    return new ConflictObjectResult(new FurionSandboxIdentityDenial(identityDenial.PluginId, identityDenial.Reason, exception.Code, exception.Message));
                }

                identityOverridden = true;
            }
        }
    }
}
