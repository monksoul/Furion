// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;

namespace Furion.Tests;

/// <summary>
/// 跨插件动态契约生命周期边界测试
/// </summary>
/// <remarks>
/// 跨插件构造注入与按需解析只接受 <c>Singleton</c>，<c>Scoped</c> 在解析期按冻结码失败。
/// </remarks>
public sealed class FurionCrossPluginContractTests
{
    /// <summary>
    /// 验证另一个插件解析作用域动态契约时按冻结码失败
    /// </summary>
    [Test]
    public async Task ScopedPluginContract_IsNotResolvableByAnotherPluginCtor()
    {
        var services = new ServiceCollection();
        services.AddScoped<ScopedProbeContract>();
        using var root = services.BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(root);
        registry.Register("provider-plugin", ServiceDescriptor.Scoped<ScopedProbeContract, ScopedProbeContract>());
        var resolver = new FurionCrossPluginResolver(registry);

        var exception = (await Assert.That(() => resolver.Resolve(typeof(ScopedProbeContract), "consumer-plugin"))
            .ThrowsExactly<FurionPluginOperationException>())!;

        await Assert.That(exception.Code).IsEqualTo(FurionDefaults.PluginCrossPluginLifetimeUnsupportedCode);
    }

    /// <summary>
    /// 探针契约
    /// </summary>
    internal sealed class ScopedProbeContract
    {
        /// <summary>
        /// 探针值
        /// </summary>
        public int Value { get; set; }
    }
}
