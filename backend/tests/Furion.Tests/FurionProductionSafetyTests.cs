// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.PlatformModules;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;

namespace Furion.Tests;

/// <summary>
/// 生产安全门
/// </summary>
/// <remarks>
/// 开发环境只告警，非开发环境遇到不安全默认值必须拒绝启动。
/// 拒绝启动必须发生在 Web 服务器绑定地址之前。
/// </remarks>
public sealed class FurionProductionSafetyTests
{
    /// <summary>
    /// 验证真实启动中临时密钥在绑定前拒绝启动
    /// </summary>
    /// <remarks>
    /// 密钥环路径被文件占住时配置与外部登录都退化为临时密钥。
    /// 非开发环境的启动前检查必须先于 Web 服务器启动，拒绝时不得留下已绑定地址。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ProductionEphemeralKey_RefusesBeforeServerStarts(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        try
        {
            var dataDirectory = Path.Combine(contentRoot, "furion-data");
            Directory.CreateDirectory(dataDirectory);
            await File.WriteAllTextAsync(Path.Combine(dataDirectory, "dp-keys"), "not a directory", cancellationToken);
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            {
                ContentRootPath = contentRoot,
                EnvironmentName = "Production"
            });
            builder.AddFurion();
            using var app = builder.Build();
            app.UseFurion();
            app.Urls.Clear();
            app.Urls.Add("http://127.0.0.1:0");

            var exception = (await Assert.That(() => app.StartAsync(cancellationToken))
                .ThrowsExactly<FurionStartupRefusedException>())!;

            await Assert.That(exception.Reason).Contains("configuration protection key ring");
            var server = app.Services.GetRequiredService<IServer>();
            var addresses = server.Features.Get<IServerAddressesFeature>()?.Addresses;
            await Assert.That(addresses is null || addresses.All(address => address.EndsWith(":0", StringComparison.Ordinal))).IsTrue()
                .Because("the safety gate must refuse before Kestrel replaces the configured :0 wildcard with a bound port.");
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 验证非开发环境两类临时密钥同时出现时拒绝启动
    /// </summary>
    [Test]
    public async Task Production_TemporaryKey_RefusesStartup()
    {
        var facts = new FurionProductionSafetyFacts();
        facts.MarkConfigurationKeysEphemeral();
        facts.MarkExternalLoginKeysEphemeral();

        var exception = (await Assert.That(() => CreateHost(facts, new FurionProductionSafetyOptions(), "Production", new RecordingLogger()).StartAsync(CancellationToken.None))
            .ThrowsExactly<FurionStartupRefusedException>())!;

        await Assert.That(exception.Reason).Contains("configuration protection key ring");
        await Assert.That(exception.Reason).Contains("external login state key ring");
        await Assert.That(typeof(FurionStartupRefusedException).GetProperty("Code")).IsNotNull()
            .Because("the refusal must expose the documented brain.startup_refused_unsafe_defaults error code");
        await Assert.That(exception.Code).IsEqualTo(FurionDefaults.BrainStartupRefusedCode);
    }

    /// <summary>
    /// 验证开发环境两类临时密钥同时出现时告警并继续启动
    /// </summary>
    [Test]
    public async Task Development_TemporaryKey_WarnsAndStarts()
    {
        var facts = new FurionProductionSafetyFacts();
        facts.MarkConfigurationKeysEphemeral();
        facts.MarkExternalLoginKeysEphemeral();
        var logger = new RecordingLogger();

        await CreateHost(facts, new FurionProductionSafetyOptions(), "Development", logger).StartAsync(CancellationToken.None);

        await Assert.That(logger.Messages).Contains(message => message.Contains("Development host started with unsafe key handling", StringComparison.Ordinal));
        await Assert.That(logger.Messages).Contains(message => message.Contains("configuration protection key ring", StringComparison.Ordinal) && message.Contains("external login state key ring", StringComparison.Ordinal));
        await Assert.That(logger.Messages).DoesNotContain(message => message.Contains("Refusing to start", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证非开发环境配置密钥退化时拒绝启动
    /// </summary>
    [Test]
    public async Task Production_EphemeralConfigurationKeys_RefusesStartup()
    {
        var facts = new FurionProductionSafetyFacts();
        facts.MarkConfigurationKeysEphemeral();
        var logger = new RecordingLogger();

        var exception = (await Assert.That(() => CreateHost(facts, new FurionProductionSafetyOptions(), "Production", logger).StartAsync(CancellationToken.None))
            .ThrowsExactly<FurionStartupRefusedException>())!;

        await Assert.That(FurionDefaults.BrainStartupRefusedCode).IsEqualTo("brain.startup_refused_unsafe_defaults");
        await Assert.That(exception.Reason).Contains("configuration protection key ring");
        await Assert.That(logger.Messages).Contains(message => message.Contains("Refusing to start in environment Production", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证非开发环境外部登录密钥退化时拒绝启动
    /// </summary>
    [Test]
    public async Task Production_EphemeralExternalLoginKeys_RefusesStartup()
    {
        var facts = new FurionProductionSafetyFacts();
        facts.MarkExternalLoginKeysEphemeral();

        var exception = (await Assert.That(() => CreateHost(facts, new FurionProductionSafetyOptions(), "Production", new RecordingLogger()).StartAsync(CancellationToken.None))
            .ThrowsExactly<FurionStartupRefusedException>())!;

        await Assert.That(exception.Reason).Contains("external login state key ring");
    }

    /// <summary>
    /// 验证非开发环境密钥持久化时正常启动
    /// </summary>
    [Test]
    public async Task Production_PersistentKeys_Starts()
    {
        var logger = new RecordingLogger();

        await CreateHost(new FurionProductionSafetyFacts(), new FurionProductionSafetyOptions(), "Production", logger).StartAsync(CancellationToken.None);

        await Assert.That(logger.Messages).DoesNotContain(message => message.Contains("Refusing to start", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证开发环境临时密钥只告警并继续启动
    /// </summary>
    [Test]
    public async Task Development_EphemeralKeys_LogsWarningAndStarts()
    {
        var facts = new FurionProductionSafetyFacts();
        facts.MarkConfigurationKeysEphemeral();
        var logger = new RecordingLogger();

        await CreateHost(facts, new FurionProductionSafetyOptions(), "Development", logger).StartAsync(CancellationToken.None);

        await Assert.That(logger.Messages).Contains(message => message.Contains("Development host started with unsafe key handling", StringComparison.Ordinal));
        await Assert.That(logger.Messages).DoesNotContain(message => message.Contains("Refusing to start", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证显式允许临时密钥后非开发环境也能启动
    /// </summary>
    [Test]
    public async Task Production_AllowEphemeralKeys_Starts()
    {
        var facts = new FurionProductionSafetyFacts();
        facts.MarkConfigurationKeysEphemeral();
        facts.MarkExternalLoginKeysEphemeral();
        var logger = new RecordingLogger();

        await Assert.That(() => CreateHost(facts, new FurionProductionSafetyOptions { AllowEphemeralKeys = true }, "Production", logger)
            .StartAsync(CancellationToken.None)).ThrowsNothing();
        await Assert.That(logger.Messages).DoesNotContain(message => message.Contains("Refusing to start", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证外部登录密钥环不可写时把退化事实交给安全门
    /// </summary>
    /// <remarks>
    /// 用同名文件占住密钥环目录，让建目录必然失败，模拟只读数据目录。
    /// </remarks>
    [Test]
    public async Task EntryModule_UnwritableKeyRing_MarksExternalLoginKeysEphemeral()
    {
        var root = Path.Combine(Path.GetTempPath(), "furion-dp-" + Guid.NewGuid().ToString("N"));
        _ = Directory.CreateDirectory(root);
        var keyDirectory = Path.Combine(root, "dp-keys");
        await File.WriteAllTextAsync(keyDirectory, "blocked", CancellationToken.None);
        var facts = new FurionProductionSafetyFacts();
        try
        {
            _ = FurionAuthenticationEntryModule.CreateStateProtectionProvider(keyDirectory, new RecordingLogger(), facts);

            await Assert.That(facts.ExternalLoginKeysEphemeral).IsTrue();
        }
        finally
        {
            try
            {
                TestHelpers.TryDeleteDirectory(root, wait: true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                _ = exception;
            }
        }
    }

    /// <summary>
    /// 验证同进程两个宿主的安全事实与结论互不干扰
    /// </summary>
    /// <remarks>
    /// 宿主甲的密钥环目录被文件占住，配置与外部登录都退化为临时密钥。
    /// 宿主乙的密钥环目录可写，两项事实都保持未置位。
    /// 宿主乙的安全门不得认下宿主甲记录的事实。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task TwoHostsInOneProcess_DoNotShareSafetyFacts(CancellationToken cancellationToken)
    {
        var brokenRoot = TestHelpers.CreateTempDirectory();
        var cleanRoot = TestHelpers.CreateTempDirectory();
        try
        {
            var brokenData = Path.Combine(brokenRoot, "furion-data");
            _ = Directory.CreateDirectory(brokenData);
            await File.WriteAllTextAsync(Path.Combine(brokenData, "dp-keys"), "not a directory", cancellationToken);

            using var brokenHost = CreateRealHost(brokenRoot);
            using var cleanHost = CreateRealHost(cleanRoot);

            var brokenFacts = brokenHost.Services.GetRequiredService<FurionProductionSafetyFacts>();
            var cleanFacts = cleanHost.Services.GetRequiredService<FurionProductionSafetyFacts>();

            await Assert.That(brokenFacts).IsNotSameReferenceAs(cleanFacts)
                .Because("each host must own an independent safety facts instance.");
            await Assert.That(brokenFacts.ConfigurationKeysEphemeral).IsTrue()
                .Because("the blocked key ring directory must mark configuration keys ephemeral for the first host.");
            await Assert.That(brokenFacts.ExternalLoginKeysEphemeral).IsTrue()
                .Because("the blocked key ring directory must mark external login keys ephemeral for the first host.");
            await Assert.That(cleanFacts.ConfigurationKeysEphemeral).IsFalse()
                .Because("the second host must not inherit the first host configuration keys mark.");
            await Assert.That(cleanFacts.ExternalLoginKeysEphemeral).IsFalse()
                .Because("the second host must not inherit the first host external login keys mark.");

            var brokenGate = SafetyGate(brokenHost);
            var cleanGate = SafetyGate(cleanHost);
            _ = (await Assert.That(() => brokenGate.StartAsync(cancellationToken)).ThrowsExactly<FurionStartupRefusedException>())!;
            await cleanGate.StartAsync(cancellationToken);
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(brokenRoot);
            TestHelpers.TryDeleteDirectory(cleanRoot);
        }
    }

    /// <summary>
    /// 创建安全门宿主
    /// </summary>
    /// <param name="facts">安全事实</param>
    /// <param name="options">安全门选项</param>
    /// <param name="environmentName">环境名</param>
    /// <param name="logger">日志记录器</param>
    /// <returns>安全门</returns>
    private static FurionProductionSafetyHost CreateHost(FurionProductionSafetyFacts facts, FurionProductionSafetyOptions options, string environmentName, RecordingLogger logger)
        => new(facts, options, new TestEnvironment(environmentName), logger);

    /// <summary>
    /// 按真实宿主装配流程创建宿主
    /// </summary>
    /// <remarks>
    /// 内容根目录由调用方指定，环境名固定为生产环境。
    /// 模块装配日志关闭，安全事实与安全门服务照常注册。
    /// </remarks>
    /// <param name="contentRoot">宿主内容根目录</param>
    /// <returns>已装配的宿主</returns>
    private static WebApplication CreateRealHost(string contentRoot)
        => FurionApp.CreateApp(
            new WebApplicationOptions { ContentRootPath = contentRoot, EnvironmentName = "Production" },
            static options => options.Modules.LogOrder = false);

    /// <summary>
    /// 从宿主服务容器构造安全门
    /// </summary>
    /// <remarks>
    /// 安全门依赖的服务全部由宿主注册。
    /// 这里只调用安全门的启动方法，不启动宿主其余托管服务。
    /// </remarks>
    /// <param name="app">已装配的宿主</param>
    /// <returns>安全门</returns>
    private static FurionProductionSafetyHost SafetyGate(WebApplication app)
        => ActivatorUtilities.CreateInstance<FurionProductionSafetyHost>(app.Services);

    /// <summary>
    /// 记录日志的日志记录器
    /// </summary>
    private sealed class RecordingLogger : ILogger<FurionProductionSafetyHost>
    {
        /// <summary>
        /// 已记录的消息
        /// </summary>
        public List<string> Messages { get; } = [];

        /// <inheritdoc />
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        /// <inheritdoc />
        public bool IsEnabled(LogLevel logLevel) => true;

        /// <inheritdoc />
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Messages.Add(formatter(state, exception));
    }

    /// <summary>
    /// 测试用宿主环境
    /// </summary>
    /// <param name="environmentName">环境名</param>
    private sealed class TestEnvironment(string environmentName) : IHostEnvironment
    {
        /// <inheritdoc />
        public string EnvironmentName { get; set; } = environmentName;

        /// <inheritdoc />
        public string ApplicationName { get; set; } = "Furion.Tests";

        /// <inheritdoc />
        public string ContentRootPath { get; set; } = Path.GetTempPath();

        /// <inheritdoc />
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
