// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 检查事件处理器按归属插件的根激活受限视图激活
/// </summary>
/// <remarks>
/// 处理器构造依赖由插件自有容器解析，根激活不捕获宿主作用域服务。
/// </remarks>
public sealed class FurionEventHandlerDiTests
{
    /// <summary>
    /// 依赖插件自有服务的处理器经根激活视图成功激活并执行
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RootActivationView_ActivatesHandlerWithPluginOwnedService(CancellationToken cancellationToken)
    {
        using var hostRoot = new ServiceCollection().BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(hostRoot);
        registry.Register("consumer", ServiceDescriptor.Singleton<ICallCounter, CallCounter>());

        var view = registry.GetRootActivationView("consumer");
        var handler = (RecordingEventHandler)ActivatorUtilities.CreateInstance(view, typeof(RecordingEventHandler));

        await handler.HandleAsync(new FurionEventHandlerContext<MarkerEvent>(new MarkerEvent()), cancellationToken);

        await Assert.That(handler.Runs).IsEqualTo(1);
        await Assert.That(handler.Counter).IsSameReferenceAs(registry.GetPluginProvider("consumer").GetService(typeof(ICallCounter)));
    }

    /// <summary>
    /// 根激活视图不解析宿主作用域服务
    /// </summary>
    [Test]
    public async Task RootActivationView_DoesNotResolveHostScoped()
    {
        var hostServices = new ServiceCollection();
        hostServices.AddScoped<HostScopedService>();
        using var hostRoot = hostServices.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        var registry = new FurionDynamicServiceRegistry(hostRoot, hostLifetimes: new FurionHostServiceLifetimes(hostServices));
        registry.Register("consumer", ServiceDescriptor.Singleton<ICallCounter, CallCounter>());

        var view = registry.GetRootActivationView("consumer");

        await Assert.That(view.GetService(typeof(HostScopedService))).IsNull();
    }

    /// <summary>
    /// 插件自有测试服务契约
    /// </summary>
    private interface ICallCounter;

    /// <summary>
    /// 插件自有测试服务实例
    /// </summary>
    private sealed class CallCounter : ICallCounter;

    /// <summary>
    /// 宿主作用域测试服务
    /// </summary>
    private sealed class HostScopedService;

    /// <summary>
    /// 测试事件载荷
    /// </summary>
    private sealed record MarkerEvent;

    /// <summary>
    /// 记录执行次数的测试事件处理器
    /// </summary>
    /// <param name="counter">调用计数器</param>
    private sealed class RecordingEventHandler(ICallCounter counter) : IFurionEventHandler<MarkerEvent>
    {
        /// <summary>
        /// 插件注入的自有服务
        /// </summary>
        public ICallCounter Counter { get; } = counter;

        /// <summary>
        /// 已执行次数
        /// </summary>
        public int Runs { get; private set; }

        /// <summary>
        /// 处理事件并累计执行次数
        /// </summary>
        /// <param name="context">调用上下文</param>
        /// <param name="cancellationToken">取消令牌</param>
        public Task HandleAsync(FurionEventHandlerContext<MarkerEvent> context, CancellationToken cancellationToken)
        {
            Runs++;
            return Task.CompletedTask;
        }
    }
}
