// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest.Localization;

namespace Furion.Tests;

/// <summary>
/// 运行时配置写面测试
/// </summary>
/// <remarks>
/// 覆盖构造参数校验、写面不可用、宿主面与插件面作用域。
/// 还验证宿主容器按消费方返回对应作用域的写面。
/// </remarks>
public sealed class FurionConfigurationWriterTests
{
    /// <summary>
    /// 验证构造参数校验
    /// </summary>
    [Test]
    public async Task Constructor_InvalidArguments_Throws()
    {
        await Assert.That(() => new FurionConfigurationWriter(null, " ", string.Empty)).ThrowsExactly<ArgumentException>();
        await Assert.That(() => new FurionConfigurationWriter(null, "demo", null!)).ThrowsExactly<ArgumentNullException>();
    }

    /// <summary>
    /// 验证未挂载配置源时写面不可用并按冻结码失败
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Unavailable_ThrowsConfigurationException(CancellationToken cancellationToken)
    {
        var writer = new FurionConfigurationWriter(null, FurionDefaults.BrainId, string.Empty);
        var withoutSource = new FurionConfigurationWriter(new ConfigurationBuilder().Build(), FurionDefaults.BrainId, string.Empty);

        await Assert.That(writer.IsAvailable).IsFalse();
        await Assert.That(withoutSource.IsAvailable).IsFalse();
        var exception = (await Assert.That(() => writer.SetAsync("Furion:Plugins:demo:Name", "value", cancellationToken: cancellationToken)).ThrowsExactly<FurionConfigurationException>())!;
        await Assert.That(exception.Code).IsEqualTo("configuration.unavailable");
        await Assert.That(() => writer.RemoveAsync("Furion:Plugins:demo:Name", cancellationToken)).ThrowsExactly<FurionConfigurationException>();
        await Assert.That(() => writer.RemoveSectionAsync(cancellationToken: cancellationToken)).ThrowsExactly<FurionConfigurationException>();
        await Assert.That(() => writer.ReplaceSectionAsync(null, new Dictionary<string, string?>(), cancellationToken)).ThrowsExactly<FurionConfigurationException>();
    }

    /// <summary>
    /// 验证取消令牌触发时不写入配置
    /// </summary>
    [Test]
    public async Task SetAsync_CanceledToken_DoesNotWrite()
    {
        var builder = new ConfigurationBuilder();
        builder.AddFurionConfiguration();
        var configuration = builder.Build();
        var provider = configuration.GetFurionConfiguration()!;
        var writer = new FurionConfigurationWriter(configuration, FurionDefaults.BrainId, string.Empty);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Assert.That(() => writer.SetAsync("Furion:Plugins:demo:Name", "value", cancellationToken: cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(provider.TryGet("Furion:Plugins:demo:Name", out _)).IsFalse();
    }

    /// <summary>
    /// 验证宿主面写根节的键与节语义
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task HostScope_WritesRootKeys(CancellationToken cancellationToken)
    {
        var builder = new ConfigurationBuilder();
        builder.AddFurionConfiguration();
        var configuration = builder.Build();
        var provider = configuration.GetFurionConfiguration()!;
        var writer = new FurionConfigurationWriter(configuration, FurionDefaults.BrainId, string.Empty);

        await Assert.That(writer.IsAvailable).IsTrue();
        await Assert.That(writer.PluginId).IsEqualTo(FurionDefaults.BrainId);
        await Assert.That(await writer.SetAsync("Furion:Plugins:demo:Name", "first", cancellationToken: cancellationToken)).IsTrue();
        await Assert.That(await writer.SetAsync("Furion:Plugins:demo:Name", "first", cancellationToken: cancellationToken)).IsFalse();
        await Assert.That(await writer.SetAsync("Furion:Plugins:demo:Name", "second", isSecret: true, cancellationToken: cancellationToken)).IsTrue();
        await Assert.That(provider.TryGet("Furion:Plugins:demo:Name", out var value)).IsTrue();
        await Assert.That(value).IsEqualTo("second");
        await Assert.That(await writer.RemoveAsync("Furion:Plugins:demo:Name", cancellationToken)).IsTrue();
        await Assert.That(await writer.RemoveAsync("Furion:Plugins:demo:Name", cancellationToken)).IsFalse();
        await Assert.That(await writer.SetAsync("Furion:Plugins:demo:Name", "third", cancellationToken: cancellationToken)).IsTrue();
        await Assert.That(await writer.SetAsync("Furion:Plugins:demo:Name", null, cancellationToken: cancellationToken)).IsTrue();
        await Assert.That(provider.TryGet("Furion:Plugins:demo:Name", out _)).IsFalse();

        await Assert.That(await writer.ReplaceSectionAsync("Furion:Plugins:demo", new Dictionary<string, string?> { ["A"] = "1", ["B"] = "2" }, cancellationToken)).IsEqualTo(2);
        await Assert.That(await writer.ReplaceSectionAsync("Furion:Plugins:demo", new Dictionary<string, string?> { ["A"] = "1", ["B"] = "2" }, cancellationToken)).IsEqualTo(0);
        await Assert.That(await writer.RemoveSectionAsync("Furion:Plugins:demo", cancellationToken)).IsEqualTo(2);
        await Assert.That(provider.TryGet("Furion:Plugins:demo:A", out _)).IsFalse();

        await Assert.That(await writer.SetAsync("Furion:Plugins:demo:A", "1", cancellationToken: cancellationToken)).IsTrue();
        await Assert.That(await writer.RemoveSectionAsync(cancellationToken: cancellationToken)).IsEqualTo(1);
        await Assert.That(await writer.RemoveSectionAsync(cancellationToken: cancellationToken)).IsEqualTo(0);

        await Assert.That(() => writer.SetAsync(" ", "value", cancellationToken: cancellationToken)).ThrowsExactly<ArgumentException>();
        await Assert.That(() => writer.RemoveAsync(" ", cancellationToken)).ThrowsExactly<ArgumentException>();
        await Assert.That(() => writer.ReplaceSectionAsync(null, null!, cancellationToken)).ThrowsExactly<ArgumentNullException>();
        await Assert.That(() => writer.SetAsync("bad::key", "value", cancellationToken: cancellationToken)).ThrowsExactly<FurionConfigurationException>();
    }

    /// <summary>
    /// 验证插件面写面按本插件节限定作用域
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PluginScope_WritesOwnSectionOnly(CancellationToken cancellationToken)
    {
        var builder = new ConfigurationBuilder();
        builder.AddFurionConfiguration();
        var configuration = builder.Build();
        var provider = configuration.GetFurionConfiguration()!;
        var scope = FurionDefaults.PluginsConfigurationSectionPrefix + "demo";
        var writer = new FurionConfigurationWriter(configuration, "demo", scope);

        await Assert.That(writer.PluginId).IsEqualTo("demo");
        await Assert.That(await writer.SetAsync("Name", "runtime", cancellationToken: cancellationToken)).IsTrue();
        await Assert.That(await writer.SetAsync("Name", "runtime", cancellationToken: cancellationToken)).IsFalse();
        await Assert.That(provider.TryGet(scope + ":Name", out var value)).IsTrue();
        await Assert.That(value).IsEqualTo("runtime");
        await Assert.That(await writer.ReplaceSectionAsync(null, new Dictionary<string, string?> { ["Name"] = "replaced" }, cancellationToken)).IsEqualTo(1);
        await Assert.That(provider.TryGet(scope + ":Name", out var replaced)).IsTrue();
        await Assert.That(replaced).IsEqualTo("replaced");
        await Assert.That(await writer.RemoveSectionAsync(cancellationToken: cancellationToken)).IsEqualTo(1);
        await Assert.That(provider.TryGet(scope + ":Name", out _)).IsFalse();
    }

    /// <summary>
    /// 验证宿主容器注册宿主面写面与按消费方归属的插件面写面
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task HostContainer_RegistersHostAndPluginScopedWriter(CancellationToken cancellationToken)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Configuration.AddFurionConfiguration();
        builder.AddFurion();
        builder.Services.AddSingleton<IFurionConfigurationStore, FurionInMemoryConfigurationStore>();
        using var app = builder.Build();
        app.UseFurion();

        var registry = app.Services.GetRequiredService<FurionDynamicServiceRegistry>();
        var hostWriter = (IFurionConfigurationWriter)registry.ResolveForConsumer(typeof(IFurionConfigurationWriter), FurionDefaults.BrainId)!;
        await Assert.That(hostWriter.PluginId).IsEqualTo(FurionDefaults.BrainId);
        await Assert.That(hostWriter.IsAvailable).IsTrue();

        var pluginWriter = (IFurionConfigurationWriter)registry.ResolveForConsumer(typeof(IFurionConfigurationWriter), "demo")!;
        await Assert.That(pluginWriter.PluginId).IsEqualTo("demo");
        await Assert.That(pluginWriter.IsAvailable).IsTrue();
        await Assert.That(await pluginWriter.SetAsync("Name", "runtime", cancellationToken: cancellationToken)).IsTrue();
        await Assert.That(app.Configuration.GetSection(FurionDefaults.PluginsConfigurationSectionPrefix + "demo").GetSection("Name").Exists()).IsTrue();

        await Assert.That(app.Services.GetRequiredService<IFurionManifestLocalizer>()).IsNotNull();
    }
}
