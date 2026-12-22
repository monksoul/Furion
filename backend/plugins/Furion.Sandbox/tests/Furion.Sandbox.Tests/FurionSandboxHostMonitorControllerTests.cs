// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Sandbox.Controllers;
using Furion.Sandbox.Models;
using Furion.Web.Authentication;
using Microsoft.AspNetCore.Mvc;
using System.Reflection;
using System.Text.Json;

namespace Furion.Sandbox.Tests;

/// <summary>
/// 宿主监控控制器测试
/// </summary>
/// <remarks>
/// 验证权限、路由、返回值与 JSON 字段命名。
/// </remarks>
public sealed class FurionSandboxHostMonitorControllerTests
{
    /// <summary>
    /// 验证控制器要求 host.view 权限并挂载到 host/monitor
    /// </summary>
    [Test]
    public async Task Controller_RequiresHostViewPermissionAndRoute()
    {
        var permission = typeof(HostMonitorController).GetCustomAttribute<FurionPermissionAttribute>();
        var route = typeof(HostMonitorController).GetCustomAttribute<RouteAttribute>();

        await Assert.That(permission).IsNotNull();
        await Assert.That(permission!.Permission).IsEqualTo(FurionSandboxPermissions.ViewHost);
        await Assert.That(permission.Permission).IsEqualTo("host.view");
        await Assert.That(route).IsNotNull();
        await Assert.That(route!.Template).IsEqualTo("host/monitor");
    }

    /// <summary>
    /// 验证快照动作返回 OkObjectResult 并承载监控行
    /// </summary>
    [Test]
    public async Task Snapshot_ReturnsOkWithMonitorRow()
    {
        var snapshot = CreateSnapshot();
        var monitor = new FurionSandboxHostTestMonitor { Snapshot = snapshot };
        var controller = new HostMonitorController(monitor);

        var result = controller.Snapshot();

        var ok = await Assert.That(result).IsTypeOf<OkObjectResult>();
        await Assert.That(ok!.Value).IsSameReferenceAs(snapshot);
    }

    /// <summary>
    /// 验证响应字段使用前端约定的驼峰命名
    /// </summary>
    [Test]
    public async Task Snapshot_SerializesCamelCaseContract()
    {
        var json = JsonSerializer.Serialize(CreateSnapshot(), new JsonSerializerOptions(JsonSerializerDefaults.Web));

        await Assert.That(json).Contains("\"systemInfo\":");
        await Assert.That(json).Contains("\"applicationInfo\":");
        await Assert.That(json).Contains("\"is64BitOperatingSystem\":");
        await Assert.That(json).Contains("\"dotNetVersion\":");
        await Assert.That(json).Contains("\"runtimeIdentifier\":");
        await Assert.That(json).Contains("\"kernelVersion\":\"6.8.0-generic\"");
        await Assert.That(json).Contains("\"uptimeSeconds\":277620.5");
        await Assert.That(json).Contains("\"processId\":");
        await Assert.That(json).Contains("\"processCpuUsagePercent\":");
        await Assert.That(json).Contains("\"processWorkingSetBytes\":");
        await Assert.That(json).Contains("\"localAddresses\":");
        await Assert.That(json).Contains("\"listeningAddresses\":");
        await Assert.That(json).Contains("\"utcOffset\":");
        await Assert.That(json).Contains("\"logicalProcessors\":");
        await Assert.That(json).Contains("\"physicalCores\":");
        await Assert.That(json).Contains("\"processCount\":371");
        await Assert.That(json).Contains("\"totalMemoryBytes\":");
        await Assert.That(json).Contains("\"cpuUsagePercent\":");
        await Assert.That(json).Contains("\"memoryUsagePercent\":");
        await Assert.That(json).Contains("\"sampledAtUtc\":");
        await Assert.That(json).Contains("\"samples\":");
    }

    /// <summary>
    /// 创建固定监控快照
    /// </summary>
    /// <returns>监控快照</returns>
    private static FurionSandboxHostMonitorRow CreateSnapshot()
    {
        var timeZone = new FurionSandboxHostTimeZoneRow("Asia/Shanghai", "China Standard Time", "+08:00");
        var timestamp = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
        return new FurionSandboxHostMonitorRow(
            new FurionSandboxHostSystemInfoRow("Linux", "X64", "host-1", true, "Production", "11.0.0", ".NET 11.0.0", "linux-x64", 277620.5, "6.8.0-generic", timeZone),
            new FurionSandboxHostApplicationInfoRow(
                "6.0.0-preview.26",
                "/srv/host",
                "/srv/",
                timestamp,
                120.5,
                4321,
                2.5d,
                256L * 1024 * 1024,
                1.5 * 1024 * 1024,
                0.5 * 1024 * 1024,
                [new FurionSandboxHostLocalAddressRow("192.168.1.5", "IPv4", "eth0", false)],
                ["http://0.0.0.0:5120"],
                timeZone),
            new FurionSandboxHostHardwareInfoRow(
                16,
                8,
                371,
                32L * 1024 * 1024 * 1024,
                16L * 1024 * 1024 * 1024,
                16L * 1024 * 1024 * 1024,
                50d,
                12.5d,
                1.5 * 1024 * 1024,
                0.5 * 1024 * 1024,
                [new FurionSandboxHostDiskRow("/", "/", "ext4", "Fixed", 1000, 400, 600, 40d)],
                timestamp),
            new FurionSandboxHostTrendRow(
                2,
                60,
                [new FurionSandboxHostTrendSampleRow(timestamp, 12.5d, 50d, 16L * 1024 * 1024 * 1024, 32L * 1024 * 1024 * 1024)]));
    }
}
