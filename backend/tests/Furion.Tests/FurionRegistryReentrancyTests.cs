// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.Plugins.Storage;

namespace Furion.Tests;

/// <summary>
/// 插件注册中心变更入口重入测试
/// </summary>
/// <remarks>
/// 重入指同一段变更还没结束又被调用一次。
/// 插件在激活期间回调插件管理面就会发生重入。
/// 检测到重入就按稳定错误码快速失败，不能静默自锁到超时。
/// </remarks>
public sealed class FurionRegistryReentrancyTests
{
    /// <summary>
    /// 验证同步信号内的重入初始化按冻结错误码快速失败
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task InitializeAsync_InsideGate_FailsFastWithStableCode(CancellationToken cancellationToken)
    {
        var store = new ReentrantStore();
        using var testContext = new RegistryTestContext(store: store);
        store.Registry = testContext.Registry;

        var exception = (await Assert.That(() => testContext.Registry.InitializeAsync(cancellationToken)).ThrowsExactly<FurionPluginGateReentrancyException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.administration_reentrant");
        await Assert.That(exception.Message).Contains("startup pipeline");
    }

    /// <summary>
    /// 验证重入失败后同步信号照常释放
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task InitializeAsync_AfterReentrantFailure_GateIsReleased(CancellationToken cancellationToken)
    {
        var store = new ReentrantStore();
        using var testContext = new RegistryTestContext(store: store);
        store.Registry = testContext.Registry;

        await Assert.That(() => testContext.Registry.InitializeAsync(cancellationToken)).ThrowsExactly<FurionPluginGateReentrancyException>();
        await testContext.Registry.InitializeAsync(cancellationToken);
        await testContext.Registry.ShutdownAsync(cancellationToken);
    }

    /// <summary>
    /// 验证同一请求流程内继承变更门控标记的嵌套管理调用按重入快速失败
    /// </summary>
    /// <remarks>
    /// 子调用在独立流程里启动但继承外层执行上下文，外层持有门控后再次进入必须抛重入异常，不能等待自己已持有的锁。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task InitializeAsync_NestedInSameRequestFlow_RejectedAsReentrancy(CancellationToken cancellationToken)
    {
        var store = new QueueingStore();
        using var testContext = new RegistryTestContext(store: store);
        store.Registry = testContext.Registry;
        var accessor = testContext.Services.GetRequiredService<IHttpContextAccessor>();
        accessor.HttpContext = new DefaultHttpContext();
        try
        {
            await testContext.Registry.InitializeAsync(cancellationToken);

            await Assert.That(store.Child).IsNotNull();
            var exception = (await Assert.That(async () => await store.Child!.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken))
                .ThrowsExactly<FurionPluginGateReentrancyException>())!;
            await Assert.That(exception.Message).Contains("already held");
        }
        finally
        {
            accessor.HttpContext = null;
        }
    }

    /// <summary>
    /// 第一次读取时在独立流程里再触发一次注册中心初始化的存储假实现
    /// </summary>
    /// <remarks>
    /// 子调用继承外层流程的执行上下文，含变更门控标记与 HttpContext，用来验证同流重入按重入快速失败。
    /// </remarks>
    private sealed class QueueingStore : IFurionPluginStore
    {
        /// <summary>
        /// 目标注册中心
        /// </summary>
        public FurionPluginRegistry? Registry { get; set; }

        /// <summary>
        /// 独立流程里启动的子调用
        /// </summary>
        public Task? Child { get; private set; }

        /// <summary>
        /// 是否已触发一次子调用
        /// </summary>
        private bool _triggered;

        /// <inheritdoc />
        public Task<IReadOnlyList<FurionPluginRecord>> LoadAsync(CancellationToken cancellationToken)
        {
            if (!_triggered && Registry is not null)
            {
                _triggered = true;
                Child = Task.Run(() => Registry.InitializeAsync(cancellationToken), cancellationToken);
            }

            return Task.FromResult<IReadOnlyList<FurionPluginRecord>>([]);
        }

        /// <inheritdoc />
        public Task SaveAsync(FurionPluginRecord record, CancellationToken cancellationToken) => Task.CompletedTask;

        /// <inheritdoc />
        public Task DeleteAsync(string pluginId, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    /// <summary>
    /// 第一次读取时回调注册中心的存储假实现
    /// </summary>
    /// <remarks>
    /// LoadAsync 首次被调用时反过来调用注册中心的 InitializeAsync。
    /// 测试用它模拟插件装载期间重入管理锁，验证重入被快速拒绝且同步信号照常释放。
    /// </remarks>
    private sealed class ReentrantStore : IFurionPluginStore
    {
        /// <summary>
        /// 目标注册中心
        /// </summary>
        public FurionPluginRegistry? Registry { get; set; }

        /// <summary>
        /// 是否已触发一次重入
        /// </summary>
        private bool _triggered;

        /// <inheritdoc />
        public async Task<IReadOnlyList<FurionPluginRecord>> LoadAsync(CancellationToken cancellationToken)
        {
            if (!_triggered && Registry is not null)
            {
                _triggered = true;
                await Registry.InitializeAsync(cancellationToken);
            }

            return [];
        }

        /// <inheritdoc />
        public Task SaveAsync(FurionPluginRecord record, CancellationToken cancellationToken) => Task.CompletedTask;

        /// <inheritdoc />
        public Task DeleteAsync(string pluginId, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
