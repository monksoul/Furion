// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Sandbox;
using Furion.Sandbox.Security;
using Microsoft.AspNetCore.Hosting;

namespace Furion.Tests;

/// <summary>
/// 管理审计存储位置的测试
/// </summary>
/// <remarks>
/// 审计写在宿主数据目录，卸载插件抹除插件数据目录后仍可读写。
/// </remarks>
public sealed class FurionSandboxAuditStorageTests
{
    /// <summary>
    /// 验证抹除插件数据目录后管理审计仍保留
    /// </summary>
    [Test]
    public async Task SandboxRemoveData_PreservesManagementAudit()
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        try
        {
            var dataRoot = Path.Combine(contentRoot, "data");
            var pluginDataPath = Path.Combine(dataRoot, "furion-sandbox");
            _ = Directory.CreateDirectory(pluginDataPath);

            var services = new ServiceCollection();
            services.AddLogging();
            services.AddSingleton<IFurionPluginEnvironment>(new FakePluginEnvironment(pluginDataPath));
            var options = new FurionOptions();
            options.PluginHost.DataDirectory = "data";
            using var builderProvider = services.BuildServiceProvider();
            var context = new FurionModuleBuilderContext(
                new FakePluginEnvironment(pluginDataPath),
                services,
                new FakeWebHostEnvironment(contentRoot),
                new FakeLoggingBuilder(services),
                new ConfigurationBuilder().Build(),
                options,
                builderProvider.GetRequiredService<ILoggerFactory>());

            new FurionSandboxModule().ConfigureBuilder(context);
            using var provider = services.BuildServiceProvider();
            var store = provider.GetRequiredService<FurionSandboxAuditStore>();
            _ = store.Record(new FurionSandboxAuditEntry(DateTimeOffset.UtcNow, "operator-1", "Plugins.Install", "demo", FurionSandboxAuditStore.SucceededOutcome, 200, "request-1"));

            TestHelpers.TryDeleteDirectory(pluginDataPath, wait: true);

            await Assert.That(store.Record(new FurionSandboxAuditEntry(DateTimeOffset.UtcNow, "operator-1", "Plugins.Uninstall", "demo", FurionSandboxAuditStore.SucceededOutcome, 204, "request-2"))).IsTrue()
                .Because("the management audit must stay writable after the plugin data directory is removed.");
            var entries = store.Recent();
            await Assert.That(entries.Count).IsEqualTo(2);
            await Assert.That(Directory.Exists(Path.Combine(dataRoot, "management-audit"))).IsTrue()
                .Because("the audit file must live outside the removable plugin data directory.");
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 测试用插件环境
    /// </summary>
    /// <param name="dataPath">插件数据目录</param>
    private sealed class FakePluginEnvironment(string dataPath) : IFurionPluginEnvironment
    {
        /// <inheritdoc />
        public string PluginId => "furion-sandbox";

        /// <inheritdoc />
        public string InstallPath => Path.Combine(dataPath, "install");

        /// <inheritdoc />
        public string DataPath => dataPath;

        /// <inheritdoc />
        public IConfiguration Configuration => new ConfigurationBuilder().Build();
    }

    /// <summary>
    /// 测试用宿主环境
    /// </summary>
    /// <param name="contentRoot">内容根目录</param>
    private sealed class FakeWebHostEnvironment(string contentRoot) : IWebHostEnvironment
    {
        /// <inheritdoc />
        public string EnvironmentName { get; set; } = "Development";

        /// <inheritdoc />
        public string ApplicationName { get; set; } = "Furion.Tests";

        /// <inheritdoc />
        public string WebRootPath { get; set; } = Path.Combine(contentRoot, "wwwroot");

        /// <inheritdoc />
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();

        /// <inheritdoc />
        public string ContentRootPath { get; set; } = contentRoot;

        /// <inheritdoc />
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    /// <summary>
    /// 测试用日志构建器
    /// </summary>
    /// <param name="services">服务集合</param>
    private sealed class FakeLoggingBuilder(IServiceCollection services) : ILoggingBuilder
    {
        /// <inheritdoc />
        public IServiceCollection Services => services;
    }
}
