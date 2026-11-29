// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Microsoft.AspNetCore.Mvc.Infrastructure;

namespace Furion.Hosting.Mvc;

/// <summary>
/// 校验插件控制器授权策略在宿主侧可达
/// </summary>
/// <remarks>
/// 宿主开始处理请求前校验，失败即阻止宿主启动。
/// </remarks>
/// <param name="convention">控制器应用模型约定</param>
/// <param name="actionDescriptors">动作描述集合提供器</param>
/// <param name="logger">日志记录器</param>
internal sealed class FurionControllerAuthorizationPolicyValidationHost(
    FurionControllerConvention convention,
    IActionDescriptorCollectionProvider actionDescriptors,
    ILogger<FurionControllerAuthorizationPolicyValidationHost> logger) : IHostedService
{
    /// <inheritdoc />
    /// <exception cref="FurionPluginOperationException">插件授权策略在宿主侧不可达时抛出</exception>
    /// <exception cref="OperationCanceledException">取消令牌已取消时抛出</exception>
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        _ = actionDescriptors.ActionDescriptors;
        await convention.ValidateAuthorizationPoliciesAsync(cancellationToken).ConfigureAwait(false);
        logger.LogDebug("Controller authorization policy validation completed.");
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
