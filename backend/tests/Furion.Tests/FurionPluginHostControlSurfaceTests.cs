// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 插件宿主控制面服务阻断测试
/// </summary>
/// <remarks>
/// 插件即使被授予宿主平台服务回退，也不能取到能停止宿主的生命周期对象。
/// </remarks>
public sealed class FurionPluginHostControlSurfaceTests
{
    /// <summary>
    /// 验证宿主生命周期对插件不可见
    /// </summary>
    [Test]
    public async Task HostLifetime_IsBlocked()
    {
        var lifetime = new FakeHostLifetime();
        using var host = new ServiceCollection()
            .AddSingleton<IHostLifetime>(lifetime)
            .BuildServiceProvider();
        using var plugin = new ServiceCollection().BuildServiceProvider();
        var view = new FurionPluginServiceScope("demo", () => plugin, host, grantHostPlatformServices: true);

        await Assert.That(view.GetService(typeof(IHostLifetime))).IsNull();
    }

    /// <summary>
    /// 测试用宿主生命周期
    /// </summary>
    private sealed class FakeHostLifetime : IHostLifetime
    {
        /// <inheritdoc />
        public Task WaitForStartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        /// <inheritdoc />
        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
