// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Plugins.Runtime;

namespace Furion.Tests;

/// <summary>
/// 插件上下文的测试集合
/// </summary>
/// <remarks>
/// 覆盖构造参数校验、属性透传与事件总线的插件归属。
/// 用例在可回收装配上下文外构造上下文，验证上下文本身不承载程序集装载面。
/// </remarks>
public sealed class FurionPluginContextTests
{
    /// <summary>
    /// 构造参数为空时抛出
    /// </summary>
    [Test]
    public async Task Constructor_NullArguments_ThrowsExceptions()
    {
        using var testContext = new RegistryTestContext();
        var manifest = TestHelpers.Manifest("demo");
        var environment = CreateEnvironment("demo");

        var exception = (await Assert.That(() => new FurionPluginContext(null!, testContext.Services, NullLogger.Instance, testContext.Bus, environment)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("manifest");
        var exception2 = (await Assert.That(() => new FurionPluginContext(manifest, null!, NullLogger.Instance, testContext.Bus, environment)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception2.ParamName).IsEqualTo("services");
        var exception3 = (await Assert.That(() => new FurionPluginContext(manifest, testContext.Services, null!, testContext.Bus, environment)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception3.ParamName).IsEqualTo("logger");
        var exception4 = (await Assert.That(() => new FurionPluginContext(manifest, testContext.Services, NullLogger.Instance, null!, environment)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception4.ParamName).IsEqualTo("eventBus");
        var exception5 = (await Assert.That(() => new FurionPluginContext(manifest, testContext.Services, NullLogger.Instance, testContext.Bus, null!)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception5.ParamName).IsEqualTo("environment");
    }

    /// <summary>
    /// 属性透传输入，事件经上下文总线发出并带插件归属
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Properties_ReflectInputs(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        var context = CreateContext(testContext);

        await Assert.That(context.PluginId).IsEqualTo("demo");
        await Assert.That(context.Manifest.Id).IsEqualTo("demo");
        await Assert.That(context.Services).IsSameReferenceAs(testContext.Services);
        await Assert.That(context.Logger).IsSameReferenceAs(NullLogger.Instance);
        await Assert.That(context.EventBus).IsSameReferenceAs(testContext.Bus);

        var received = new List<string>();
        testContext.Bus.Subscribe<string>((payload, _) => { received.Add(payload); return Task.CompletedTask; }, "demo");
        await context.EventBus.PublishAsync("hello", cancellationToken);
        await Assert.That(received).IsEquivalentTo(["hello"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 插件环境暴露当前插件的安装目录与数据目录
    /// </summary>
    [Test]
    public async Task Environment_ReflectsInstallAndDataPaths()
    {
        using var testContext = new RegistryTestContext();
        var root = TestHelpers.CreateTempDirectory();
        var environment = new FurionPluginEnvironment("demo", root, Path.Combine(root, "data"), new ConfigurationBuilder().Build());
        var context = new FurionPluginContext(TestHelpers.Manifest("demo"), testContext.Services, NullLogger.Instance, testContext.Bus, environment);

        await Assert.That(context.Environment.PluginId).IsEqualTo("demo");
        await Assert.That(context.Environment.InstallPath).IsEqualTo(Path.GetFullPath(root));
        await Assert.That(context.Environment.DataPath).IsEqualTo(Path.GetFullPath(Path.Combine(root, "data")));
    }

    /// <summary>
    /// 只实现必填成员的极简上下文，其余面调用抛出不支持异常
    /// </summary>
    [Test]
    public async Task DefaultMembers_WithoutRuntime_ThrowNotSupportedException()
    {
        using var context = new MinimalContext();
        IFurionPluginContext minimal = context;

        await Assert.That(() => _ = minimal.EventBus).ThrowsExactly<NotSupportedException>();
        await Assert.That(() => _ = minimal.Resources).ThrowsExactly<NotSupportedException>();
    }

    /// <summary>
    /// 插件上下文不暴露程序集装载面
    /// </summary>
    /// <remarks>
    /// 强 Assembly 返回值会让插件长期持有装载上下文，卸载时无法回收，与类型扫描面同属钉住风险。
    /// 程序集装载由内核按清单统一处理，插件上下文只给身份、清单、服务、日志、事件与资源登记。
    /// </remarks>
    [Test]
    public async Task Context_DoesNotExposeAssemblyLoading()
    {
        await Assert.That(typeof(IFurionPluginContext).GetMethod("LoadAssembly")).IsNull();
        await Assert.That(typeof(IFurionPluginContext).GetMethods().Any(static method => method.ReturnType == typeof(Assembly))).IsFalse();
        await Assert.That(typeof(FurionPluginContext).GetMethod("LoadAssembly", BindingFlags.Public | BindingFlags.Instance)).IsNull();
    }

    /// <summary>
    /// 创建插件上下文
    /// </summary>
    /// <param name="testContext">注册中心测试上下文</param>
    /// <param name="logger">日志记录器，默认空记录器</param>
    /// <param name="pluginId">插件标识，默认 demo</param>
    /// <returns>插件上下文</returns>
    private static FurionPluginContext CreateContext(RegistryTestContext testContext, ILogger? logger = null, string pluginId = "demo")
    {
        var environment = CreateEnvironment(pluginId, TestHelpers.CreateTempDirectory());
        return new FurionPluginContext(TestHelpers.Manifest(pluginId), testContext.Services, logger ?? NullLogger.Instance, testContext.Bus, environment);
    }

    /// <summary>
    /// 创建测试用插件环境
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="root">安装目录，默认新建临时目录</param>
    /// <returns>插件环境</returns>
    private static FurionPluginEnvironment CreateEnvironment(string pluginId, string? root = null)
    {
        var installRoot = root ?? TestHelpers.CreateTempDirectory();
        return new FurionPluginEnvironment(pluginId, installRoot, Path.Combine(installRoot, "data"), new ConfigurationBuilder().Build());
    }

    /// <summary>
    /// 测试用极简插件上下文
    /// </summary>
    /// <remarks>
    /// 只实现插件标识、清单、环境、服务与日志五个必填成员。
    /// 事件总线与资源按不支持实现，验证未装配运行时显式降级。
    /// 程序集装载面已从上下文契约移除，这里不再有对应成员。
    /// </remarks>
    private sealed class MinimalContext : IFurionPluginContext, IDisposable
    {
        /// <summary>
        /// 固定服务容器
        /// </summary>
        private readonly ServiceProvider _services = new ServiceCollection().BuildServiceProvider();

        /// <inheritdoc />
        public string PluginId => "minimal";

        /// <inheritdoc />
        public FurionPluginManifest Manifest => new() { Id = "minimal", Name = "minimal", Version = "0.1.0" };

        /// <inheritdoc />
        public IFurionPluginEnvironment Environment => new FurionPluginEnvironment("minimal", AppContext.BaseDirectory, Path.Combine(AppContext.BaseDirectory, "data"), new ConfigurationBuilder().Build());

        /// <inheritdoc />
        public IServiceProvider Services => _services;

        /// <inheritdoc />
        public ILogger Logger => NullLogger.Instance;

        /// <inheritdoc />
        public IFurionEventBus EventBus => throw new NotSupportedException("The minimal context does not provide an event bus.");

        /// <inheritdoc />
        public IFurionPluginResourceLedger Resources => throw new NotSupportedException("The minimal context does not provide a resource ledger.");

        /// <inheritdoc />
        public void Dispose() => _services.Dispose();
    }
}
