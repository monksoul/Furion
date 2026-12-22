// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.Sandbox.Controllers;
using Furion.Sandbox.Models;
using Microsoft.AspNetCore.Mvc;

namespace Furion.Sandbox.Tests;

/// <summary>
/// 插件管理控制器进程信息端点的测试
/// </summary>
public sealed class FurionSandboxPluginsControllerProcessTests
{
    /// <summary>
    /// 验证运行中的进程返回运行信息行
    /// </summary>
    [Test]
    public async Task Process_RunningProcess_ReturnsRow()
    {
        var startedAtUtc = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var controller = CreateController(new StubProcessObservation
        {
            Runtime = new FurionPluginProcessRuntime("demo", 4321, startedAtUtc, 12.5, 1.25, 2048, 1024, 512)
        });

        var result = controller.Process("demo");

        var body = (await Assert.That((await Assert.That(result).IsTypeOf<OkObjectResult>())!.Value)
            .IsTypeOf<FurionSandboxPluginProcessRow>())!;
        await Assert.That(body.PluginId).IsEqualTo("demo");
        await Assert.That(body.ProcessId).IsEqualTo(4321);
        await Assert.That(body.StartedAtUtc).IsEqualTo(startedAtUtc);
        await Assert.That(body.UptimeSeconds).IsEqualTo(12.5);
        await Assert.That(body.CpuUsagePercent).IsEqualTo(1.25);
        await Assert.That(body.WorkingSetBytes).IsEqualTo(2048);
    }

    /// <summary>
    /// 验证进程未运行时返回 404
    /// </summary>
    [Test]
    public async Task Process_NotRunning_ReturnsNotFound()
    {
        var controller = CreateController(new StubProcessObservation { Runtime = null });

        var result = controller.Process("demo");

        await Assert.That(result).IsTypeOf<NotFoundResult>();
    }

    /// <summary>
    /// 验证未装配查询面时返回 404
    /// </summary>
    [Test]
    public async Task Process_MissingObservation_ReturnsNotFound()
    {
        var controller = CreateController(null);

        var result = controller.Process("demo");

        await Assert.That(result).IsTypeOf<NotFoundResult>();
    }

    /// <summary>
    /// 构造插件管理控制器
    /// </summary>
    /// <param name="observation">进程运行信息查询面桩，默认空</param>
    /// <returns>插件管理控制器</returns>
    private static PluginsController CreateController(IFurionPluginProcessObservation? observation) => new(
        new StubPluginAdministration { RunningRecords = [] },
        new StubManifestLocalizer(),
        new StubHttpContextAccessor(),
        processObservation: observation);

    /// <summary>
    /// 测试用进程运行信息查询面桩
    /// </summary>
    private sealed class StubProcessObservation : IFurionPluginProcessObservation
    {
        /// <summary>
        /// 固定返回的运行信息
        /// </summary>
        public FurionPluginProcessRuntime? Runtime { get; init; }

        /// <inheritdoc />
        public FurionPluginProcessRuntime? GetProcessRuntime(string pluginId) => Runtime;
    }
}
