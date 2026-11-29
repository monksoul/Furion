// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Health;
using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Plugins.Runtime;
using Furion.Web.Pipeline;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Furion.Tests;

/// <summary>
/// 停用与卸载收尾的簿记清理测试
/// </summary>
/// <remarks>
/// 停用后健康检查索引不得继续持有插件的检查项，否则宿主单例会钉住插件类型。
/// 卸载后调用超时隔离标记必须清理，供同标识重新安装使用。
/// </remarks>
internal sealed class FurionPluginDeactivationBookkeepingTests
{
    /// <summary>
    /// 非释放路径停用后健康检查索引不再持有插件条目
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Disable_RemovesChecksFromSnapshot(CancellationToken cancellationToken)
    {
        using var app = CreateApp();
        const string PluginId = "bookkeeping-probe";
        var registry = app.Services.GetRequiredService<FurionPluginHealthCheckRegistry>();
        registry.RegisterPlugin(PluginId, typeof(DeactivationProbeHealthCheck).Assembly, app.Services, null);
        await Assert.That(registry.Snapshot(PluginId).Count).IsGreaterThan(0);

        var tracker = app.Services.GetRequiredService<FurionPluginRequestTracker>();
        var handle = tracker.Register(PluginId, new DefaultHttpContext());
        try
        {
            var host = app.Services.GetRequiredService<IFurionPluginHost>();
            await host.DeactivateAsync(CreateRecord(PluginId), FurionDiscoveryRetireReason.Disabled, cancellationToken);

            await Assert.That(registry.Snapshot(PluginId).Count).IsEqualTo(0);
        }
        finally
        {
            tracker.Release(PluginId, handle);
        }
    }

    /// <summary>
    /// 卸载成功后调用超时隔离标记被清理
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Uninstall_PrunesInvocationTimeoutQuarantine(CancellationToken cancellationToken)
    {
        using var app = CreateApp();
        const string PluginId = "bookkeeping-quarantine";
        FurionInvocationTimeoutQuarantine.Quarantine(PluginId);
        await Assert.That(FurionInvocationTimeoutQuarantine.IsQuarantined(PluginId)).IsTrue();

        var host = app.Services.GetRequiredService<IFurionPluginHost>();
        await host.DeactivateAsync(CreateRecord(PluginId), FurionDiscoveryRetireReason.Uninstalled, cancellationToken);

        await Assert.That(FurionInvocationTimeoutQuarantine.IsQuarantined(PluginId)).IsFalse();
    }

    /// <summary>
    /// 创建最小宿主
    /// </summary>
    /// <returns>已装配大脑的宿主</returns>
    private static WebApplication CreateApp()
    {
        var builder = WebApplication.CreateBuilder();
        builder.AddFurion(options => options.PluginHost.ShutdownTimeout = TimeSpan.FromMilliseconds(200));
        var app = builder.Build();
        app.UseFurion();
        return app;
    }

    /// <summary>
    /// 创建插件记录
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <returns>插件记录</returns>
    private static FurionPluginRecord CreateRecord(string pluginId) => new()
    {
        PluginId = pluginId,
        Manifest = new FurionPluginManifest { Id = pluginId, Name = "簿记探针", Version = "1.0.0" },
        State = FurionPluginState.Enabled,
        InstallPath = AppContext.BaseDirectory,
        InstalledAt = DateTimeOffset.UtcNow,
    };
}

/// <summary>
/// 供健康检查索引扫描的探针检查项
/// </summary>
public sealed class DeactivationProbeHealthCheck : IHealthCheck
{
    /// <inheritdoc />
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
        => Task.FromResult(HealthCheckResult.Healthy());
}
