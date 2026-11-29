// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.PlatformModules;
using Furion.Plugins.Manifest;

namespace Furion.Tests;

/// <summary>
/// 事件处理器发现声明异步登记宿主的测试
/// </summary>
/// <remarks>
/// 登记在启动阶段异步完成，登记完成前启动方法不返回。
/// 登记失败时异常抛回宿主启动管线。
/// </remarks>
public sealed class FurionEventHandlerDeclarationHostTests
{
    /// <summary>
    /// 声明登记完成前启动方法不返回
    /// </summary>
    [Test]
    public async Task StartAsync_WaitsForDeclarationCompletion()
    {
        var pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var host = new FurionEventHandlerDeclarationHost(
            () => CreateDeclaration(),
            _ => pending.Task,
            NullLoggerFactory.Instance);

        var startup = host.StartAsync(CancellationToken.None);
        var completed = await Task.WhenAny(startup, Task.Delay(TimeSpan.FromMilliseconds(100)));
        await Assert.That(completed).IsNotSameReferenceAs(startup)
            .Because("declaration registration must complete before host startup continues.");

        pending.TrySetResult();
        await startup.WaitAsync(TimeSpan.FromSeconds(5));
    }

    /// <summary>
    /// 声明登记失败时启动失败传给调用方
    /// </summary>
    [Test]
    public async Task StartAsync_DeclarationFails_Throws()
    {
        var host = new FurionEventHandlerDeclarationHost(
            () => CreateDeclaration(),
            _ => Task.FromException(new InvalidOperationException("declaration failed")),
            NullLoggerFactory.Instance);

        var exception = (await Assert.That(() => host.StartAsync(CancellationToken.None))
            .ThrowsExactly<InvalidOperationException>())!;

        await Assert.That(exception.Message).IsEqualTo("declaration failed");
    }

    /// <summary>
    /// 创建用于测试的事件处理器发现声明
    /// </summary>
    /// <returns>发现声明</returns>
    private static FurionDiscoveryDeclaration CreateDeclaration()
    {
        using var services = new ServiceCollection().BuildServiceProvider();
        return FurionPluginDeclarationBinder.CreateEventHandlerDeclaration(
            services,
            new FurionEventBus(NullLogger<FurionEventBus>.Instance),
            NullLogger.Instance);
    }
}
