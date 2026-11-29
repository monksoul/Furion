// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.Plugins.Registry.Events;

namespace Furion.Tests;

/// <summary>
/// 插件运行时激活与停用事件端到端测试
/// </summary>
/// <remarks>
/// 在真实宿主上热安装与卸载插件，验证运行时就绪与停止时刻各发布一次事件。
/// </remarks>
public sealed class FurionPluginRuntimeActivationEventsTests
{
    /// <summary>
    /// 热安装后发布激活事件，卸载后发布停用事件
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task HotInstallAndUninstall_PublishActivatedAndDeactivatedEvents(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = contentRoot, EnvironmentName = "Test" });
        builder.AddFurion(options =>
        {
            options.PluginHost.PackageTrustPolicy = FurionPackageTrustPolicy.Warn;
            options.Modules.LogOrderEnabled = false;
        });
        using var app = builder.Build();
        app.UseFurion();
        app.Urls.Clear();
        app.Urls.Add("http://127.0.0.1:0");

        var bus = (FurionEventBus)app.Services.GetRequiredService<IFurionEventBus>();
        var activated = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var deactivated = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var activatedSub = bus.Subscribe<FurionPluginActivatedEvent>((@event, _) =>
        {
            activated.TrySetResult(@event.PluginId);
            return Task.CompletedTask;
        });
        using var deactivatedSub = bus.Subscribe<FurionPluginDeactivatedEvent>((@event, _) =>
        {
            deactivated.TrySetResult(@event.PluginId);
            return Task.CompletedTask;
        });

        await app.StartBoundedAsync(cancellationToken: cancellationToken);
        try
        {
            var registry = app.Services.GetRequiredService<IFurionPluginRegistry>();
            await using var package = await TestHelpers.PackStagingAsync("hot-install-demo", cancellationToken: cancellationToken);
            await registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);

            await Assert.That(await activated.Task.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken)).IsEqualTo("hot-demo");

            await registry.UninstallAsync("hot-demo", null, cancellationToken);
            await Assert.That(await deactivated.Task.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken)).IsEqualTo("hot-demo");
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
        }
    }
}
