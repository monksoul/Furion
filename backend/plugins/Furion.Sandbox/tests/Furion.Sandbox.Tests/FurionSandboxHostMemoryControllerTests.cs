// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Sandbox.Controllers;
using Furion.Sandbox.HostMonitoring;
using Furion.Sandbox.Models;
using Furion.Sandbox.Security;
using Furion.Web.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using System.Reflection;
using System.Text.Json;

namespace Furion.Sandbox.Tests;

/// <summary>
/// 宿主内存控制器与垃圾回收执行面测试
/// </summary>
/// <remarks>
/// 验证权限、路由、返回值、并发闸门与 JSON 字段命名。
/// </remarks>
public sealed class FurionSandboxHostMemoryControllerTests
{
    /// <summary>
    /// 验证控制器要求 host.collect-garbage 权限并挂载到 host/memory
    /// </summary>
    [Test]
    public async Task Controller_RequiresCollectGarbagePermissionAndRoute()
    {
        var permission = typeof(HostMemoryController).GetCustomAttribute<FurionPermissionAttribute>();
        var route = typeof(HostMemoryController).GetCustomAttribute<RouteAttribute>();
        var audit = typeof(HostMemoryController).GetCustomAttribute<FurionSandboxAuditAttribute>();
        var action = typeof(HostMemoryController).GetMethod(nameof(HostMemoryController.Collect))!
            .GetCustomAttribute<HttpPostAttribute>();

        await Assert.That(permission).IsNotNull();
        await Assert.That(permission!.Permission).IsEqualTo(FurionSandboxPermissions.CollectGarbage);
        await Assert.That(permission.Permission).IsEqualTo("host.collect-garbage");
        await Assert.That(route).IsNotNull();
        await Assert.That(route!.Template).IsEqualTo("host/memory");
        await Assert.That(audit).IsNotNull();
        await Assert.That(action).IsNotNull();
        await Assert.That(action!.Template).IsEqualTo("collect");
    }

    /// <summary>
    /// 验证回收动作返回 OkObjectResult 并承载回收结果
    /// </summary>
    [Test]
    public async Task Collect_ReturnsOkWithRow()
    {
        var row = new FurionSandboxGarbageCollectionRow(2048, 1024);
        var controller = new HostMemoryController(new StubGarbageCollector(row));

        var result = controller.Collect();

        var ok = await Assert.That(result).IsTypeOf<OkObjectResult>();
        await Assert.That(ok!.Value).IsSameReferenceAs(row);
    }

    /// <summary>
    /// 验证已有回收在进行中时回 409 并带稳定错误码
    /// </summary>
    [Test]
    public async Task Collect_WhileRunning_ReturnsConflictWithStableCode()
    {
        var controller = new HostMemoryController(new StubGarbageCollector(null));

        var result = controller.Collect();

        var conflict = await Assert.That(result).IsTypeOf<ObjectResult>();
        await Assert.That(conflict!.StatusCode).IsEqualTo(409);
        var denial = await Assert.That(conflict.Value).IsTypeOf<FurionSandboxGarbageCollectionDenial>();
        await Assert.That(denial!.Code).IsEqualTo("host.garbage_collection_in_progress");
        await Assert.That(denial.Message).IsNotEmpty();
    }

    /// <summary>
    /// 验证响应字段使用前端约定的驼峰命名
    /// </summary>
    [Test]
    public async Task Collect_SerializesCamelCaseContract()
    {
        var json = JsonSerializer.Serialize(
            new FurionSandboxGarbageCollectionRow(2048, 1024) { DurationMilliseconds = 12.5 },
            new JsonSerializerOptions(JsonSerializerDefaults.Web));

        await Assert.That(json).Contains("\"beforeBytes\":2048");
        await Assert.That(json).Contains("\"afterBytes\":1024");
        await Assert.That(json).Contains("\"freedBytes\":1024");
        await Assert.That(json).Contains("\"durationMilliseconds\":12.5");
    }

    /// <summary>
    /// 验证回收执行面给出回收前后内存与耗时
    /// </summary>
    [Test]
    public async Task GarbageCollector_Collect_ReportsMemoryDelta()
    {
        var collector = new FurionSandboxGarbageCollector();

        var row = collector.Collect();

        await Assert.That(row).IsNotNull();
        await Assert.That(row!.BeforeBytes).IsGreaterThanOrEqualTo(0);
        await Assert.That(row.AfterBytes).IsGreaterThanOrEqualTo(0);
        await Assert.That(row.FreedBytes).IsEqualTo(row.BeforeBytes - row.AfterBytes);
        await Assert.That(row.DurationMilliseconds).IsGreaterThanOrEqualTo(0);
    }

    /// <summary>
    /// 验证闸门被占用时不再发起第二次回收
    /// </summary>
    [Test]
    public async Task GarbageCollector_WhileGateHeld_ReturnsNull()
    {
        var collector = new FurionSandboxGarbageCollector(new SemaphoreSlim(0, 1));

        await Assert.That(collector.Collect()).IsNull();
    }

    /// <summary>
    /// 验证模块登记后能从容器解析垃圾回收执行面
    /// </summary>
    [Test]
    public async Task AddHostMonitoring_ResolvesGarbageCollector()
    {
        var services = new ServiceCollection();
        FurionSandboxModule.AddHostMonitoring(services);
        using var provider = services.BuildServiceProvider();

        var collector = provider.GetRequiredService<IFurionSandboxGarbageCollector>();

        await Assert.That(collector).IsTypeOf<FurionSandboxGarbageCollector>();
    }

    /// <summary>
    /// 测试用垃圾回收执行面
    /// </summary>
    /// <param name="row">固定回收结果，为空表示已有回收在进行中</param>
    private sealed class StubGarbageCollector(FurionSandboxGarbageCollectionRow? row) : IFurionSandboxGarbageCollector
    {
        /// <inheritdoc />
        public FurionSandboxGarbageCollectionRow? Collect() => row;
    }
}
