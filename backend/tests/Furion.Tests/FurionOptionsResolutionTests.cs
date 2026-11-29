// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Dependency;
using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 插件选项解析与依赖声明选项的测试
/// </summary>
/// <remarks>
/// 覆盖配置绑定、依赖声明的两种形态与清单校验。
/// 依赖声明里的选项必须是非空 JSON 对象，否则装包被拒绝。
/// </remarks>
public sealed class FurionOptionsResolutionTests
{
    /// <summary>
    /// 验证原生配置链的默认值与宿主节绑定
    /// </summary>
    [Test]
    public async Task NativeChain_DefaultsAndSection()
    {
        var defaults = new DemoOptions();
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Furion:Plugins:demo:Name"] = "host", ["Furion:Plugins:demo:Retry"] = "9" }).Build();
        var bound = new DemoOptions();
        config.GetSection(FurionDefaults.PluginsConfigurationSectionPrefix + "demo").Bind(bound);

        await Assert.That(defaults.Name).IsEqualTo("default");
        await Assert.That(defaults.Retry).IsEqualTo(3);
        await Assert.That(defaults.Enabled).IsTrue();
        await Assert.That(bound.Name).IsEqualTo("host");
        await Assert.That(bound.Retry).IsEqualTo(9);
    }

    /// <summary>
    /// 验证服务注册上下文绑定并注册插件选项
    /// </summary>
    [Test]
    public async Task ServicesContext_AddAndGetOptions()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Furion:Plugins:demo:Name"] = "host" }).Build();
        var services = new ServiceCollection();
        var added = new DemoOptions();
        config.GetSection(FurionDefaults.PluginsConfigurationSectionPrefix + "demo").Bind(added);
        services.AddSingleton(added);

        var read = services.BuildServiceProvider().GetRequiredService<DemoOptions>();

        await Assert.That(added.Name).IsEqualTo("host");
        await Assert.That(read.Name).IsEqualTo("host");
        await Assert.That(read).IsSameReferenceAs(added);
    }

    /// <summary>
    /// 验证依赖声明字符串形态解析
    /// </summary>
    [Test]
    public async Task Dependency_Parse_StringForm()
    {
        using var element = JsonDocument.Parse(JsonSerializer.Serialize("furion-sqlite>=1.0.0<2.0.0"));

        var dependency = FurionPluginDependency.Parse(element.RootElement);

        await Assert.That(dependency.Id).IsEqualTo("furion-sqlite");
        await Assert.That(dependency.IsObjectForm).IsFalse();
        await Assert.That(dependency.Options).IsNull();
        await Assert.That(dependency.ConstraintDescription).IsEqualTo(">=1.0.0 <2.0.0");
    }

    /// <summary>
    /// 验证依赖声明对象形态解析
    /// </summary>
    [Test]
    public async Task Dependency_Parse_ObjectForm()
    {
        using var element = JsonDocument.Parse("""{"id":"furion-sqlite","version":">=1.0.0", "entry": "furion-sqlite.dll","options":{"a":1},"unknown":"x"}""");

        var dependency = FurionPluginDependency.Parse(element.RootElement);

        await Assert.That(dependency.Id).IsEqualTo("furion-sqlite");
        await Assert.That(dependency.IsObjectForm).IsTrue();
        await Assert.That(dependency.VersionSpec).IsEqualTo(">=1.0.0");
        await Assert.That(dependency.Options!.Value.GetProperty("a").GetRawText()).IsEqualTo("1");
    }

    /// <summary>
    /// 验证依赖声明非法形态逐项拒绝
    /// </summary>
    [Test]
    public async Task Dependency_Parse_InvalidForms_Throws()
    {
        using var number = JsonDocument.Parse("1");
        using var missingId = JsonDocument.Parse("""{}""");
        using var badVersion = JsonDocument.Parse("""{"id":"furion-sqlite","version":1}""");
        using var badOptions = JsonDocument.Parse("""{"id":"furion-sqlite","options":"x"}""");

        var exception = (await Assert.That(() => FurionPluginDependency.Parse(number.RootElement)).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("element");
        var exception2 = (await Assert.That(() => FurionPluginDependency.Parse(missingId.RootElement)).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception2.ParamName).IsEqualTo("element");
        var exception3 = (await Assert.That(() => FurionPluginDependency.Parse(badVersion.RootElement)).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception3.ParamName).IsEqualTo("element");
        var exception4 = (await Assert.That(() => FurionPluginDependency.Parse(badOptions.RootElement)).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception4.ParamName).IsEqualTo("element");
    }

    /// <summary>
    /// 验证清单对象形态依赖 JSON 往返保留选项
    /// </summary>
    [Test]
    public async Task Manifest_ObjectDependency_RoundTrips()
    {
        var json = """{"id":"demo","name":"demo","version":"1.0.0", "entry": "demo.dll","dependencies":[{"id":"furion-sqlite","version":">=1.0.0","options":{"a":1},"unknown":"x"}]}""";

        var manifest = FurionPluginManifestParser.Parse(json);
        var dependency = (await Assert.That(manifest.Dependencies).HasSingleItem())!;

        await Assert.That(dependency.IsObjectForm).IsTrue();
        await Assert.That(dependency.Options!.Value.GetProperty("a").GetRawText()).IsEqualTo("1");
        var roundTrip = FurionPluginManifestParser.Parse(JsonSerializer.Serialize(manifest));
        await Assert.That((await Assert.That(roundTrip.Dependencies).HasSingleItem())!.Options!.Value.GetProperty("a").GetRawText()).IsEqualTo("1");
    }

    /// <summary>
    /// 验证大脑依赖对象形态装包拒绝
    /// </summary>
    [Test]
    public async Task Manifest_BrainObjectDependency_Rejected()
    {
        var json = """{"id":"demo","name":"demo","version":"1.0.0", "entry": "demo.dll","dependencies":[{"id":"furion","version":">=6.0.0"}]}""";

        var exception = (await Assert.That(() => FurionPluginManifestParser.Parse(json)).ThrowsExactly<FurionPluginPackageException>())!;
        await Assert.That(exception.Code).IsEqualTo("plugin.package.invalid_manifest");

        await Assert.That((IReadOnlyList<string>)exception.Details!).Contains(detail => detail.Contains("Brain dependency", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证依赖声明选项非对象装包拒绝
    /// </summary>
    [Test]
    public async Task Manifest_NonObjectOptions_Rejected()
    {
        var json = """{"id":"demo","name":"demo","version":"1.0.0", "entry": "demo.dll","dependencies":[{"id":"furion-sqlite","options":"x"}]}""";

        var exception = (await Assert.That(() => FurionPluginManifestParser.Parse(json)).ThrowsExactly<FurionPluginPackageException>())!;
        await Assert.That(exception.Code).IsEqualTo("plugin.package.invalid");
    }

    /// <summary>
    /// 选项绑定测试用的示例选项类
    /// </summary>
    /// <remarks>
    /// 带字符串、数字、布尔三种属性，各有默认值。
    /// 测试用配置类，验证绑定到选项类时缺省值与覆盖值的解析结果。
    /// </remarks>
    private sealed class DemoOptions
    {
        /// <summary>
        /// 名称
        /// </summary>
        public string? Name { get; set; } = "default";

        /// <summary>
        /// 重试次数
        /// </summary>
        public int Retry { get; set; } = 3;

        /// <summary>
        /// 是否启用
        /// </summary>
        public bool Enabled { get; set; } = true;
    }

    /// <summary>
    /// 验证注册中心按消费方查询声明选项的缺省分支
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Registry_FindDependencyOptions_MissingOrBrain_ReturnsNull(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();

        await Assert.That(testContext.Registry.FindDependencyOptions(FurionDefaults.BrainId, "provider")).IsNull();
        await Assert.That(testContext.Registry.FindDependencyOptions("missing", "provider")).IsNull();
        await testContext.Registry.InstallAsync(TestHelpers.PackageWithManifest(TestHelpers.Manifest("plain-consumer")), new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);
        await Assert.That(testContext.Registry.FindDependencyOptions("plain-consumer", "provider")).IsNull();
        IFurionPluginRegistry fakeRegistry = new TestHelpers.FakeRouteRegistry();
        await Assert.That(fakeRegistry.FindDependencyOptions("a", "b")).IsNull();
        await Assert.That(() => fakeRegistry.ProvisionLicenseAsync("a", "b", cancellationToken)).ThrowsExactly<NotSupportedException>();
    }

    /// <summary>
    /// 验证依赖声明 JSON 边界形态
    /// </summary>
    [Test]
    public async Task Manifest_DependenciesBoundaryForms()
    {
        var nullList = FurionPluginManifestParser.Parse("""{"id":"demo","name":"demo","version":"1.0.0", "entry": "demo.dll","dependencies":null}""");
        await Assert.That(nullList.Dependencies).IsEmpty();

        var emptyList = FurionPluginManifestParser.Parse("""{"id":"demo","name":"demo","version":"1.0.0", "entry": "demo.dll","dependencies":[]}""");
        await Assert.That(emptyList.Dependencies).IsEmpty();

        var exception = (await Assert.That(() => FurionPluginManifestParser.Parse("""{"id":"demo","name":"demo","version":"1.0.0", "entry": "demo.dll","dependencies":{}}""")).ThrowsExactly<FurionPluginPackageException>())!;
        await Assert.That(exception.Code).IsEqualTo("plugin.package.invalid");
    }

    /// <summary>
    /// 验证字符串与无选项对象形态序列化回写
    /// </summary>
    [Test]
    public async Task Manifest_MixedDependencyForms_RoundTrip()
    {
        var json = """{"id":"demo","name":"demo","version":"1.0.0", "entry": "demo.dll","dependencies":["furion-sqlite>=1.0.0",{"id":"furion-audit"}]}""";

        var manifest = FurionPluginManifestParser.Parse(json);

        await Assert.That(manifest.Dependencies).Count().IsEqualTo(2);
        await Assert.That(manifest.Dependencies[0].IsObjectForm).IsFalse();
        await Assert.That(manifest.Dependencies[1].IsObjectForm).IsTrue();
        await Assert.That(manifest.Dependencies[1].Options).IsNull();
        var roundTrip = FurionPluginManifestParser.Parse(JsonSerializer.Serialize(manifest));
        await Assert.That(roundTrip.Dependencies[0].ToString()).IsEqualTo("furion-sqlite>=1.0.0");
        await Assert.That(roundTrip.Dependencies[1].IsObjectForm).IsTrue();
    }
}
