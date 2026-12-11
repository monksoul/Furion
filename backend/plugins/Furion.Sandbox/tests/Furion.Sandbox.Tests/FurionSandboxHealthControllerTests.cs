// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Sandbox.Controllers;
using Furion.Sandbox.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Furion.Sandbox.Tests;

/// <summary>
/// 宿主健康端点测试
/// </summary>
public sealed class FurionSandboxHealthControllerTests
{
    /// <summary>
    /// 验证宿主健康返回稳定的实例标识与启动时间
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Host_ExposesInstanceIdentityAndStartTime(CancellationToken cancellationToken)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddOptions();
        services.AddHealthChecks();
        using var provider = services.BuildServiceProvider();
        var controller = new HealthController(
            new StubPluginAdministration { RunningRecords = [] },
            provider.GetRequiredService<HealthCheckService>());

        var first = (await Assert.That((await Assert.That(await controller.Host(cancellationToken)).IsTypeOf<OkObjectResult>())!.Value).IsTypeOf<FurionSandboxHostHealthRow>())!;
        var second = (await Assert.That((await Assert.That(await controller.Host(cancellationToken)).IsTypeOf<OkObjectResult>())!.Value).IsTypeOf<FurionSandboxHostHealthRow>())!;

        await Assert.That(first.InstanceId).IsNotEmpty();
        await Assert.That(second.InstanceId).IsEqualTo(first.InstanceId);
        await Assert.That(first.StartedAtUtc).IsLessThanOrEqualTo(DateTimeOffset.UtcNow);
        await Assert.That(first.StartedAtUtc).IsGreaterThan(DateTimeOffset.UnixEpoch);
    }
}
