// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry.Events;
using Microsoft.Extensions.Configuration.CommandLine;
using Microsoft.Extensions.Configuration.EnvironmentVariables;
using Microsoft.Extensions.Configuration.Memory;

namespace Furion.Tests;

/// <summary>
/// 运行时配置接入扩展测试
/// </summary>
/// <remarks>
/// 运行时配置源插在环境变量源与命令行源之前，优先级低于环境变量与命令行。
/// 插件卸载、禁用或启动失败后对应配置节会被清理，清理失败不阻断事件。
/// </remarks>
public sealed class FurionConfigurationExtensionsTests
{
    /// <summary>
    /// 验证配置构建器为空时拒绝挂载
    /// </summary>
    [Test]
    public async Task AddFurionConfiguration_NullBuilder_Throws()
    {
        await Assert.That(() => FurionConfigurationExtensions.AddFurionConfiguration(null!)).ThrowsExactly<ArgumentNullException>();
    }

    /// <summary>
    /// 验证运行时源插在环境变量源与命令行源之前
    /// </summary>
    [Test]
    public async Task AddFurionConfiguration_InsertsBeforeEnvironmentAndCommandLine()
    {
        var builder = new ConfigurationBuilder();
        builder.AddInMemoryCollection(new Dictionary<string, string?> { ["A"] = "memory" });
        builder.AddCommandLine([]);
        builder.AddEnvironmentVariables();
        builder.AddFurionConfiguration();
        var sources = builder.Sources.ToArray();
        await Assert.That(sources).Count().IsEqualTo(4);
        await Assert.That(sources[0]).IsTypeOf<MemoryConfigurationSource>();
        await Assert.That(sources[1]).IsTypeOf<FurionConfigurationSource>();
        await Assert.That(sources[2]).IsTypeOf<CommandLineConfigurationSource>();
        await Assert.That(sources[3]).IsTypeOf<EnvironmentVariablesConfigurationSource>();
    }

    /// <summary>
    /// 验证无环境变量与命令行源时追加到链尾
    /// </summary>
    [Test]
    public async Task AddFurionConfiguration_NoPrioritySource_Appends()
    {
        var builder = new ConfigurationBuilder();
        builder.AddInMemoryCollection(new Dictionary<string, string?> { ["A"] = "memory" });

        builder.AddFurionConfiguration();

        await Assert.That(builder.Sources).Count().IsEqualTo(2);
        await Assert.That(builder.Sources[1]).IsTypeOf<FurionConfigurationSource>();
    }

    /// <summary>
    /// 验证优先级顺序为环境变量高于运行时提供程序高于内置默认
    /// </summary>
    [Test]
    public async Task ConfigurationChain_Precedence_MatchesSpec()
    {
        const string key = "FURION_CONFIGURATION_PRECEDENCE";
        Environment.SetEnvironmentVariable(key, "environment");
        try
        {
            var builder = new ConfigurationBuilder();
            builder.AddInMemoryCollection(new Dictionary<string, string?> { [key] = "builtin" });
            builder.AddEnvironmentVariables();
            builder.AddFurionConfiguration();
            var configuration = builder.Build();
            var provider = configuration.GetFurionConfiguration()!;

            provider.Set(key, "runtime");

            await Assert.That(provider.TryGet(key, out var stored) ? stored : null).IsEqualTo("runtime");
            await Assert.That(configuration[key]).IsEqualTo("environment");
        }
        finally
        {
            Environment.SetEnvironmentVariable(key, null);
        }
    }

    /// <summary>
    /// 验证运行时提供程序覆盖内置默认
    /// </summary>
    [Test]
    public async Task ConfigurationChain_RuntimeOverridesBuiltIn()
    {
        var builder = new ConfigurationBuilder();
        builder.AddInMemoryCollection(new Dictionary<string, string?> { ["Furion:Plugins:demo:Name"] = "builtin" });
        var builderWithSettings = builder.AddFurionConfiguration();
        var configuration = builderWithSettings.Build();
        var provider = configuration.GetFurionConfiguration()!;

        provider.Set("Furion:Plugins:demo:Name", "runtime");

        await Assert.That(configuration["Furion:Plugins:demo:Name"]).IsEqualTo("runtime");
    }

    /// <summary>
    /// 验证解析提供程序的命中与缺失分支
    /// </summary>
    [Test]
    public async Task GetFurionConfiguration_ReturnsProviderOrNull()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection().Build();

        await Assert.That(configuration.GetFurionConfiguration()).IsNull();
        await Assert.That(configuration.GetSection("Furion").GetFurionConfiguration()).IsNull();
        await Assert.That(() => FurionConfigurationExtensions.GetFurionConfiguration(null!)).ThrowsExactly<ArgumentNullException>();

        var builder = new ConfigurationBuilder();
        builder.AddFurionConfiguration();
        await Assert.That(builder.Build().GetFurionConfiguration()).IsNotNull();
    }

    /// <summary>
    /// 验证挂载顺序调换后运行时配置源仍然可用
    /// </summary>
    [Test]
    public async Task AddFurion_BeforeAddFurionConfiguration_StillResolvesProvider()
    {
        var builder = WebApplication.CreateBuilder();
        builder.AddFurion();
        builder.Services.AddSingleton<IFurionConfigurationStore, FurionInMemoryConfigurationStore>();
        builder.Configuration.AddFurionConfiguration();
        using var app = builder.Build();
        app.UseFurion();
        var provider = app.Configuration.GetFurionConfiguration();

        await Assert.That(provider).IsNotNull();
        provider.Set("Furion:Plugins:demo:Name", "runtime");
        await Assert.That(app.Configuration["Furion:Plugins:demo:Name"]).IsEqualTo("runtime");
    }

    /// <summary>
    /// 验证卸载、禁用与启动失败事件释放插件配置节
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ReleaseEvents_ClearPluginSection(CancellationToken cancellationToken)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Configuration.AddFurionConfiguration();
        builder.AddFurion();
        builder.Services.AddSingleton<IFurionConfigurationStore, FurionInMemoryConfigurationStore>();
        builder.Services.AddSingleton<IFurionConfigurationStore, FurionInMemoryConfigurationStore>();
        using var app = builder.Build();
        app.UseFurion();
        var provider = app.Configuration.GetFurionConfiguration()!;
        provider.Set("Furion:Plugins:demo:Name", "runtime");
        provider.Set("Furion:Plugins:other:Name", "runtime");
        provider.Set("Furion:Plugins:failed:Name", "runtime");
        var bus = app.Services.GetRequiredService<IFurionEventBus>();

        await bus.PublishAsync(new FurionPluginDisabledEvent("demo"), cancellationToken);

        await Assert.That(provider.TryGet("Furion:Plugins:demo:Name", out _)).IsFalse();
        await Assert.That(provider.TryGet("Furion:Plugins:other:Name", out _)).IsTrue();

        await bus.PublishAsync(new FurionPluginUninstalledEvent("other", "1.0.0", false, null), cancellationToken);

        await Assert.That(provider.TryGet("Furion:Plugins:other:Name", out _)).IsFalse();

        await bus.PublishAsync(new FurionPluginFailedEvent("failed", "activation failed"), cancellationToken);

        await Assert.That(provider.TryGet("Furion:Plugins:failed:Name", out _)).IsFalse();
    }

    /// <summary>
    /// 验证配置节清理失败不阻断卸载与禁用事件
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ReleaseEvent_SectionRemovalThrows_DoesNotPropagate(CancellationToken cancellationToken)
    {
        var bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance);
        var writer = new ThrowingConfigurationWriter();
        _ = new FurionConfigurationReleaser(bus, writer, NullLogger<FurionConfigurationReleaser>.Instance);

        await bus.PublishAsync(new FurionPluginUninstalledEvent("demo", "1.0.0", false, null), cancellationToken);
        await bus.PublishAsync(new FurionPluginDisabledEvent("demo"), cancellationToken);
        await bus.PublishAsync(new FurionPluginFailedEvent("demo", "activation failed"), cancellationToken);

        await Assert.That(writer.Invoked).IsTrue();
    }

    /// <summary>
    /// 重复挂载运行时配置源只保留第一次
    /// </summary>
    [Test]
    public async Task AddFurionConfiguration_Twice_KeepsFirstSource()
    {
        var builder = new ConfigurationBuilder();
        builder.AddFurionConfiguration(new FurionConfigurationOptions { Persistence = FurionConfigurationPersistence.Memory });
        builder.AddFurionConfiguration(new FurionConfigurationOptions { Persistence = FurionConfigurationPersistence.File });

        var source = (await Assert.That(builder.Sources.OfType<FurionConfigurationSource>()).HasSingleItem())!;
        await Assert.That(source).IsNotNull();
    }

    /// <summary>
    /// 删除配置节时抛异常的配置写入假件
    /// </summary>
    /// <remarks>
    /// 实现配置写入契约，仅 RemoveSectionAsync 抛 InvalidOperationException 并记录调用。
    /// 验证插件卸载与禁用时配置清理失败不中断后续清理。
    /// </remarks>
    private sealed class ThrowingConfigurationWriter : IFurionConfigurationWriter
    {
        /// <summary>
        /// 是否调用过清理
        /// </summary>
        public bool Invoked { get; private set; }

        /// <inheritdoc />
        public string PluginId => "demo";

        /// <inheritdoc />
        public bool IsAvailable => true;

        /// <inheritdoc />
        public Task<bool> SetAsync(string key, string? value, bool isSecret = false, CancellationToken cancellationToken = default) => Task.FromResult(false);

        /// <inheritdoc />
        public Task<bool> RemoveAsync(string key, CancellationToken cancellationToken = default) => Task.FromResult(false);

        /// <inheritdoc />
        public Task<int> RemoveSectionAsync(string? section = null, CancellationToken cancellationToken = default)
        {
            Invoked = true;
            throw new InvalidOperationException("Fault injection: section removal fails.");
        }

        /// <inheritdoc />
        public Task<int> ReplaceSectionAsync(string? section, IReadOnlyDictionary<string, string?> values, CancellationToken cancellationToken = default) => Task.FromResult(0);
    }
}
