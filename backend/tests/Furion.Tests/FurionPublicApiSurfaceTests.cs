// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;

namespace Furion.Tests;

/// <summary>
/// 公开 API 程序集归属测试
/// </summary>
/// <remarks>
/// 宿主专用契约只能住在宿主侧扩展包，插件作者唯一依赖的契约包不得承载它们。
/// 依赖方向只能是宿主侧扩展包依赖契约包，契约包不得反向引用宿主侧扩展包。
/// </remarks>
public sealed class FurionPublicApiSurfaceTests
{
    /// <summary>
    /// 验证宿主专用契约只在宿主侧扩展程序集里
    /// </summary>
    [Test]
    public async Task Abstractions_ContainsOnlyPluginConsumedContracts()
    {
        var abstractions = Assembly.Load("Furion.Abstractions");
        var hosting = Assembly.Load("Furion.Hosting");

        var hostOnlyTypes = new[]
        {
            "Furion.Plugins.Residue.IFurionPluginResidueProbe",
            "Furion.Plugins.Residue.FurionPluginResidueLeak",
            "Furion.Plugins.Residue.FurionPluginResidueSources",
            "Furion.Plugins.Residue.FurionPluginResidueReport",
            "Furion.Plugins.Runtime.IFurionCacheAnchor",
            "Furion.Plugins.Runtime.FurionCacheEvictionContext",
            "Furion.Discovery.IFurionDiscoveryStore",
            "Furion.Discovery.FurionDiscoveryQuery",
            "Furion.Discovery.FurionDiscoverySummary",
            "Furion.Watchdog.IFurionWatchdogMonitorStore",
            "Furion.Watchdog.FurionWatchdogTimeoutQuery",
            "Furion.Watchdog.FurionWatchdogGuardRecord",
            "Furion.Configuration.IFurionConfigurationAdministration",
            "Furion.Configuration.IFurionPluginConfigurationAdministration",
            "Furion.Plugins.Registry.IFurionPluginCatalog",
            "Furion.Modules.IFurionModuleSnapshot",
            "Furion.Plugins.Manifest.Localization.IFurionManifestLocalizer",
            "Furion.Plugins.Manifest.Localization.FurionManifestLocalization",
            "Furion.Plugins.Manifest.Localization.FurionManifestEndpointLocalization",
            "Furion.Plugins.Packaging.FurionAuthorTrustEntry",
            "Furion.Health.FurionPluginHealthReport",
            "Furion.Plugins.Registry.FurionPluginCleanupDeadLetter"
        };

        var abstractionTypes = abstractions.GetExportedTypes()
            .Select(static type => type.FullName)
            .OfType<string>()
            .ToHashSet(StringComparer.Ordinal);
        var hostingTypes = hosting.GetExportedTypes()
            .Select(static type => type.FullName)
            .OfType<string>()
            .ToHashSet(StringComparer.Ordinal);

        var leaked = hostOnlyTypes.Where(abstractionTypes.Contains).Order(StringComparer.Ordinal).ToArray();
        var missing = hostOnlyTypes.Where(name => !hostingTypes.Contains(name)).Order(StringComparer.Ordinal).ToArray();
        var hostingReferences = abstractions.GetReferencedAssemblies()
            .Select(static reference => reference.Name)
            .Where(static name => string.Equals(name, "Furion.Hosting", StringComparison.Ordinal))
            .ToArray();

        await Assert.That(leaked).IsEmpty().Because($"Abstractions still exposes host-only contracts: {string.Join(", ", leaked)}");
        await Assert.That(missing).IsEmpty().Because($"Hosting does not expose host-only contracts: {string.Join(", ", missing)}");
        await Assert.That(hostingReferences).IsEmpty().Because("Abstractions must not reference Furion.Hosting.");
    }

    /// <summary>
    /// 信任面只有一套公开读写契约
    /// </summary>
    /// <remarks>
    /// 受信作者指纹库只提供列举、批准与撤销操作。
    /// 公开面只有管理面组合契约 <see cref="IFurionPluginTrustAdministration" />。
    /// 不得暴露平行的第二套公开读写契约。
    /// </remarks>
    [Test]
    public async Task TrustSurface_HasSingleReadWriteContract()
    {
        var trustContracts = new[] { typeof(FurionDefaults).Assembly, Assembly.Load("Furion.Hosting") }
            .SelectMany(static assembly => assembly.GetExportedTypes())
            .Where(static type => type.IsInterface && type.Namespace is not null
                && type.Namespace.StartsWith("Furion.Plugins.", StringComparison.Ordinal)
                && type.Name.Contains("Trust", StringComparison.Ordinal))
            .Select(static type => type.FullName!)
            .Order(StringComparer.Ordinal)
            .ToArray();

        await Assert.That(trustContracts).IsEquivalentTo(["Furion.Plugins.Registry.IFurionPluginTrustAdministration"], CollectionOrdering.Matching)
            .Because($"the trust surface must expose exactly one read/write contract, but found: {string.Join(", ", trustContracts)}");

        var contract = typeof(IFurionPluginTrustAdministration);
        await Assert.That(contract.GetProperty(nameof(IFurionPluginTrustAdministration.TrustedAuthors))).IsNotNull();
        await Assert.That(contract.GetMethod(nameof(IFurionPluginTrustAdministration.ApproveAuthorAsync))).IsNotNull();
        await Assert.That(contract.GetMethod(nameof(IFurionPluginTrustAdministration.RevokeAuthorAsync))).IsNotNull();
        await Assert.That(Assembly.Load("Furion.Hosting").GetType("Furion.Plugins.Packaging.IFurionPackageTrustStore")).IsNull()
            .Because("the package trust store is a brain-internal implementation detail, not a public contract.");
    }
}
