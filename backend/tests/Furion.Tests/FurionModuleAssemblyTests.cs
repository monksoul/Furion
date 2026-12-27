// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.PlatformModules;
using Furion.Plugins.Manifest.Localization;
using Furion.Plugins.Registry;
using Furion.Plugins.Runtime;
using Furion.Plugins.Scanning;
using Furion.Plugins.Storage;
using Furion.Tests.ModuleFixtures;
using Furion.Tests.ModuleFixtures.Broken;
using Furion.Web.Endpoints;
using Furion.Web.Pipeline;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using System.Net;
using System.Runtime.CompilerServices;

namespace Furion.Tests;

/// <summary>
/// 模块发现、排序与两期装配的测试
/// </summary>
/// <remarks>
/// 覆盖发现、排序、两期装配、异常与限时快速失败。
/// 挂死模块在装配限时内被放弃，宿主启动直接失败。
/// 装配顺序账与服务账是断言的依据。
/// </remarks>
public sealed class FurionModuleAssemblyTests
{
    /// <summary>
    /// 验证平台模块都声明显式先后依赖
    /// </summary>
    [Test]
    public async Task PlatformModules_DeclareExplicitOrdering()
    {
        var modules = typeof(FurionCoreServicesModule).Assembly.GetTypes()
            .Where(static type => type.Namespace?.StartsWith("Furion.Hosting.PlatformModules", StringComparison.Ordinal) == true)
            .Where(static type => type is { IsAbstract: false, IsInterface: false } && typeof(IFurionModule).IsAssignableFrom(type))
            .ToArray();

        await Assert.That(modules).IsNotEmpty();
        foreach (var module in modules)
        {
            var descriptor = module.GetCustomAttribute<FurionModuleAttribute>();
            await Assert.That(descriptor).IsNotNull();
            await Assert.That((descriptor!.After?.Length ?? 0) + (descriptor.Before?.Length ?? 0) > 0).IsTrue().Because($"{module.FullName} must declare an explicit After or Before edge.");
        }
    }

    /// <summary>
    /// 夹具程序集简单名
    /// </summary>
    private static readonly string s_fixtureAssembly = typeof(AlphaModule).Assembly.GetName().Name!;

    /// <summary>
    /// 破坏夹具程序集简单名
    /// </summary>
    private static readonly string s_brokenAssembly = typeof(CycleAlphaModule).Assembly.GetName().Name!;

    /// <summary>
    /// 平台程序集简单名
    /// </summary>
    private static readonly string s_platformAssembly = typeof(FurionModuleAssembler).Assembly.GetName().Name!;

    /// <summary>
    /// 平台模块类型全名清单
    /// </summary>
    private static readonly string[] s_platformModuleTypes =
        [.. typeof(FurionModuleAssembler).Assembly.GetTypes()
            .Where(static type => typeof(IFurionModule).IsAssignableFrom(type) && type is { IsClass: true, IsAbstract: false, ContainsGenericParameters: false })
            .Select(static type => type.FullName!)
            .OrderBy(static name => name, StringComparer.Ordinal)];

    /// <summary>
    /// 能力模块声明账
    /// </summary>
    private static readonly (Type Module, Type[] After, Type[] Before)[] s_capabilityModuleDeclarations =
    [
        (typeof(FurionControllersSetupModule), [typeof(FurionCoreServicesModule)], []),
        (typeof(FurionConfigurationModule), [typeof(FurionCoreServicesModule)], [typeof(FurionStartupModule)]),
        (typeof(FurionEndpointDataSourcesModule), [typeof(FurionCoreServicesModule)], [typeof(FurionStartupModule)]),
        (typeof(FurionEventHandlerModule), [typeof(FurionCoreServicesModule)], [typeof(FurionStartupModule)]),
        (typeof(FurionObservabilityModule), [typeof(FurionCoreServicesModule)], [typeof(FurionStartupModule)]),
        (typeof(FurionHostLifecycleModule), [typeof(FurionBundledPluginsModule)], []),
        (typeof(FurionRootMountModule), [typeof(FurionRoutingModule)], [typeof(FurionPluginServiceScopeModule)]),
        (typeof(FurionRoutingModule), [typeof(FurionCoreServicesModule)], [typeof(FurionPluginServiceScopeModule)]),
        (typeof(FurionRequestServicesModule), [typeof(FurionCoreServicesModule)], [typeof(FurionPluginServiceScopeModule)]),
        (typeof(FurionPluginCallModule), [typeof(FurionRoutingModule), typeof(FurionCoreServicesModule)], [typeof(FurionPluginServiceScopeModule)]),
        (typeof(FurionRequestSignatureModule), [typeof(FurionRoutingModule), typeof(FurionCoreServicesModule), typeof(FurionRequestServicesModule), typeof(FurionAuthenticationModule)], [typeof(FurionStartupModule), typeof(FurionPluginServiceScopeModule)]),
        (typeof(FurionCorsModule), [typeof(FurionRoutingModule)], [typeof(FurionAuthenticationModule), typeof(FurionAuthenticationGateModule)]),
        (typeof(FurionRateLimiterModule), [typeof(FurionRoutingModule), typeof(FurionCorsModule)], [typeof(FurionAuthenticationModule)]),
        (typeof(FurionTenantModule), [typeof(FurionRoutingModule), typeof(FurionAuthenticationModule)], [typeof(FurionAuthenticationGateModule), typeof(FurionPluginServiceScopeModule)]),
        (typeof(FurionAuthenticationModule), [typeof(FurionRoutingModule), typeof(FurionPluginCallModule), typeof(FurionCoreServicesModule), typeof(FurionRequestServicesModule)], [typeof(FurionPluginServiceScopeModule)]),
        (typeof(FurionAuthenticationGateModule), [typeof(FurionRoutingModule), typeof(FurionPluginCallModule), typeof(FurionCoreServicesModule), typeof(FurionAuthenticationModule)], [typeof(FurionPluginServiceScopeModule)]),
        (typeof(FurionPluginServiceScopeModule), [typeof(FurionRoutingModule), typeof(FurionRequestServicesModule), typeof(FurionCoreServicesModule)], []),
        (typeof(FurionStartupModule), [typeof(FurionCoreServicesModule), typeof(FurionControllersSetupModule)], []),
        (typeof(FurionBundledPluginsModule), [typeof(FurionStartupModule)], []),
        (typeof(FurionStartupConfigureModule), [typeof(FurionStartupModule), typeof(FurionPluginServiceScopeModule)], []),
        (typeof(FurionPluginFrontendModule), [typeof(FurionRoutingModule), typeof(FurionRootMountModule)], [typeof(FurionAuthenticationModule)])
    ];

    /// <summary>
    /// 能力模块自持的契约清单
    /// </summary>
    private static readonly Type[] s_capabilityContracts =
    [
        typeof(IFurionEventBus),
        typeof(IFurionPackageSignature),
        typeof(IFurionPluginIdentityProvider),
        typeof(IFurionPluginRegistry),
        typeof(IFurionPluginAdministration),
        typeof(IFurionPluginStore),
        typeof(IFurionPluginStorage),
        typeof(IFurionPluginHost),
        typeof(IFurionManifestLocalizer),
        typeof(IFurionHostLifecycle),
        typeof(IFurionPluginTypeScanner),
        typeof(IFurionConfigurationWriter),
        typeof(IFurionTenant),
        typeof(IFurionTenantResolver),
        typeof(IFurionDiscoveryStore),
        typeof(IFurionWatchdogMonitorStore),
        typeof(IFurionPluginCatalog),
        typeof(FurionPluginEndpointDataSource),
        typeof(FurionRequestSignatureNonceStore),
        typeof(FurionPluginCallNonceStore),
        typeof(FurionActionDescriptorChangeProvider),
        typeof(FurionDiscoveryStore),
        typeof(FurionWatchdogMonitorStore),
        typeof(FurionConfigurationReleaser)
    ];

    /// <summary>
    /// 验证平台安全链顺序由显式约束决定
    /// </summary>
    /// <remarks>
    /// 跨域必须先于限流，预检请求才不占限流额度。
    /// 认证必须先于请求验签，验签前要确认令牌是有效会话。
    /// 认证守门与在途守卫必须落在插件服务作用域之前。
    /// </remarks>
    [Test]
    public async Task PlatformModules_SecurityChainOrderIsExplicit()
    {
        var descriptors = typeof(FurionCoreServicesModule).Assembly.GetTypes()
            .Where(static type => type.Namespace?.Contains("PlatformModules", StringComparison.Ordinal) == true)
            .Where(static type => type.GetCustomAttribute<FurionModuleAttribute>(inherit: false) is not null)
            .Select(static type => Descriptor(type))
            .ToArray();
        var plan = FurionModulePlanner.Create(descriptors);
        var order = plan.Steps
            .Select((step, position) => (step.ModuleTypeName, Position: position))
            .ToDictionary(static item => item.ModuleTypeName, static item => item.Position);

        await Assert.That(order[typeof(FurionCorsModule).FullName!] < order[typeof(FurionRateLimiterModule).FullName!]).IsTrue().Because("CORS must run before rate limiting.");
        await Assert.That(order[typeof(FurionRequestServicesModule).FullName!] < order[typeof(FurionAuthenticationModule).FullName!]).IsTrue().Because("Authentication resolves the plugin gate through the request service bridge.");
        await Assert.That(order[typeof(FurionAuthenticationModule).FullName!] < order[typeof(FurionRequestSignatureModule).FullName!]).IsTrue().Because("Authentication must run before request signature validation.");
        await Assert.That(order[typeof(FurionAuthenticationModule).FullName!] < order[typeof(FurionTenantModule).FullName!]).IsTrue().Because("Tenant resolution depends on the authenticated identity.");
        await Assert.That(order[typeof(FurionAuthenticationGateModule).FullName!] < order[typeof(FurionPluginInvocationGuardModule).FullName!]).IsTrue().Because("The authorization gate must run before the in-flight guard.");
        await Assert.That(order[typeof(FurionPluginInvocationGuardModule).FullName!] < order[typeof(FurionPluginServiceScopeModule).FullName!]).IsTrue().Because("The in-flight guard must run before the plugin service scope.");
    }

    /// <summary>
    /// 验证零声明模块按类型全名排序且重复运行一致
    /// </summary>
    [Test]
    public async Task Planner_NoDeclaration_SortsByTypeNameOrdinalAndRepeats()
    {
        var descriptors = new[]
        {
            Descriptor(typeof(BacRingThreeModule)),
            Descriptor(typeof(AaaTailModule)),
            Descriptor(typeof(BabRingTwoModule)),
            Descriptor(typeof(AacSinkModule)),
            Descriptor(typeof(BaaRingOneModule)),
            Descriptor(typeof(AabRelayModule))
        };

        var plan = FurionModulePlanner.Create(descriptors);

        var expected = descriptors.Select(descriptor => descriptor.ModuleTypeName).OrderBy(name => name, StringComparer.Ordinal).ToArray();
        await Assert.That(plan.Steps.Select(step => step.ModuleTypeName)).IsEquivalentTo(expected, CollectionOrdering.Matching);
        await Assert.That(plan.Steps.Select(step => step.Index)).IsEquivalentTo(Enumerable.Range(1, descriptors.Length), CollectionOrdering.Matching);
        await Assert.That(plan.Steps).All(step => step.AssemblyName == s_fixtureAssembly);
        await Assert.That(plan.Steps).All(step => step.Source == FurionModuleSource.Host);
        await Assert.That(plan.Steps).All(step => step.PluginId == null);
        await Assert.That(plan.Steps[0].AfterTypeNames).IsEmpty();
        await Assert.That(plan.Steps[0].BeforeTypeNames).IsEmpty();

        var again = FurionModulePlanner.Create([.. descriptors.Select(descriptor => Descriptor(descriptor.ModuleType))]);
        await Assert.That(again.Steps.Select(step => step.ModuleTypeName)).IsEquivalentTo(plan.Steps.Select(step => step.ModuleTypeName), CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证后置与前置依赖各自生效并进入顺序账
    /// </summary>
    [Test]
    public async Task Planner_AfterAndBefore_PlaceModulesAndProjectDeclarations()
    {
        var plan = FurionModulePlanner.Create([
            Descriptor(typeof(AlphaModule)),
            Descriptor(typeof(BetaModule)),
            Descriptor(typeof(GammaModule)),
            Descriptor(typeof(DeltaModule)),
            Descriptor(typeof(ServiceRegistrationModule), after: [typeof(AlphaModule)], before: [typeof(DeltaModule)]),
            Descriptor(typeof(BaaRingOneModule), after: [typeof(AlphaModule), typeof(BetaModule)])
        ]);

        var order = plan.Steps.Select((step, position) => (step.ModuleTypeName, position)).ToDictionary(item => item.ModuleTypeName, item => item.position);
        await Assert.That(order[typeof(GammaModule).FullName!] > order[typeof(AlphaModule).FullName!]).IsTrue();
        await Assert.That(order[typeof(DeltaModule).FullName!] < order[typeof(BetaModule).FullName!]).IsTrue();
        await Assert.That(order[typeof(ServiceRegistrationModule).FullName!] > order[typeof(AlphaModule).FullName!]).IsTrue();
        await Assert.That(order[typeof(ServiceRegistrationModule).FullName!] < order[typeof(DeltaModule).FullName!]).IsTrue();
        await Assert.That(order[typeof(BaaRingOneModule).FullName!] > order[typeof(AlphaModule).FullName!]).IsTrue();
        await Assert.That(order[typeof(BaaRingOneModule).FullName!] > order[typeof(BetaModule).FullName!]).IsTrue();

        var step = plan.Steps.Single(item => item.ModuleTypeName == typeof(ServiceRegistrationModule).FullName);
        await Assert.That(step.AfterTypeNames).IsEquivalentTo([typeof(AlphaModule).FullName!], CollectionOrdering.Matching);
        await Assert.That(step.BeforeTypeNames).IsEquivalentTo([typeof(DeltaModule).FullName!], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证两节点环按码失败且消息给出完整链路与程序集
    /// </summary>
    [Test]
    public async Task Planner_TwoNodeCycle_ThrowsWithChainAndAssemblies()
    {
        var exception = (await Assert.That(() => FurionModulePlanner.Create([Descriptor(typeof(CycleAlphaModule)), Descriptor(typeof(CycleBetaModule))])).ThrowsExactly<FurionModuleException>())!;

        await Assert.That(exception.Code).IsEqualTo("module.cycle");
        await Assert.That(exception.Message).Contains(typeof(CycleAlphaModule).FullName + " → " + typeof(CycleBetaModule).FullName + " → " + typeof(CycleAlphaModule).FullName);
        await Assert.That(exception.Message).Contains(s_brokenAssembly);
    }

    /// <summary>
    /// 验证三节点环在剩余子图里被定位且链路完整
    /// </summary>
    [Test]
    public async Task Planner_ThreeNodeCycle_LocatesCycleInRemainingSubgraph()
    {
        var exception = (await Assert.That(() => FurionModulePlanner.Create([
            Descriptor(typeof(AacSinkModule)),
            Descriptor(typeof(AaaTailModule), after: [typeof(AacSinkModule)]),
            Descriptor(typeof(AabRelayModule), after: [typeof(AaaTailModule)]),
            Descriptor(typeof(BaaRingOneModule), after: [typeof(BacRingThreeModule)], before: [typeof(AaaTailModule), typeof(AabRelayModule)]),
            Descriptor(typeof(BabRingTwoModule), after: [typeof(BaaRingOneModule)]),
            Descriptor(typeof(BacRingThreeModule), after: [typeof(BabRingTwoModule)])
        ])).ThrowsExactly<FurionModuleException>())!;

        await Assert.That(exception.Code).IsEqualTo("module.cycle");
        await Assert.That(exception.Message).Contains(typeof(BaaRingOneModule).FullName + " → " + typeof(BabRingTwoModule).FullName + " → " + typeof(BacRingThreeModule).FullName + " → " + typeof(BaaRingOneModule).FullName);
    }

    /// <summary>
    /// 验证自依赖单独判定
    /// </summary>
    [Test]
    public async Task Planner_SelfDependency_ThrowsForBothDeclarations()
    {
        var after = (await Assert.That(() => FurionModulePlanner.Create([Descriptor(typeof(AlphaModule), after: [typeof(AlphaModule)])])).ThrowsExactly<FurionModuleException>())!;
        var before = (await Assert.That(() => FurionModulePlanner.Create([Descriptor(typeof(AlphaModule), before: [typeof(AlphaModule)])])).ThrowsExactly<FurionModuleException>())!;

        await Assert.That(after.Code).IsEqualTo("module.self_dependency");
        await Assert.That(before.Code).IsEqualTo("module.self_dependency");
        await Assert.That(after.Message).Contains("AlphaModule");
    }

    /// <summary>
    /// 验证引用非模块或未发现类型按码失败
    /// </summary>
    [Test]
    public async Task Planner_MissingReference_ThrowsForBothDeclarations()
    {
        var after = (await Assert.That(() => FurionModulePlanner.Create([Descriptor(typeof(AlphaModule), after: [typeof(string)])])).ThrowsExactly<FurionModuleException>())!;
        var before = (await Assert.That(() => FurionModulePlanner.Create([Descriptor(typeof(AlphaModule), before: [typeof(int)])])).ThrowsExactly<FurionModuleException>())!;

        await Assert.That(after.Code).IsEqualTo("module.missing");
        await Assert.That(after.Message).Contains("System.String");
        await Assert.That(after.Message).Contains("After");
        await Assert.That(before.Code).IsEqualTo("module.missing");
        await Assert.That(before.Message).Contains("System.Int32");
        await Assert.That(before.Message).Contains("Before");
    }

    /// <summary>
    /// 验证重复发现按码失败
    /// </summary>
    [Test]
    public async Task Planner_DuplicateDiscovery_ThrowsWithAssemblies()
    {
        var descriptor = Descriptor(typeof(AlphaModule));
        var exception = (await Assert.That(() => FurionModulePlanner.Create([descriptor, descriptor])).ThrowsExactly<FurionModuleException>())!;

        await Assert.That(exception.Code).IsEqualTo("module.duplicate");
        await Assert.That(exception.Message).Contains("AlphaModule");
        await Assert.That(exception.Message).Contains(s_fixtureAssembly + ", " + s_fixtureAssembly);
    }

    /// <summary>
    /// 验证空清单返回空计划且空引用抛出参数空异常
    /// </summary>
    [Test]
    public async Task Planner_EmptyAndNullInput_ReturnEmptyPlanOrThrow()
    {
        var plan = FurionModulePlanner.Create([]);

        await Assert.That(plan.Steps).IsEmpty();
        await Assert.That(plan.Descriptors).IsEmpty();
        await Assert.That(plan.Executors).IsEmpty();
        await Assert.That(() => FurionModulePlanner.Create(null!)).ThrowsExactly<ArgumentNullException>();
    }

    /// <summary>
    /// 验证发现来源覆盖入口程序集与追加程序集
    /// </summary>
    [Test]
    public async Task Discovery_EntryAndConfiguredAssemblies_AreScanned()
    {
        var logger = NullLoggerFactory.Instance.CreateLogger("Furion.Tests");

        var entry = FurionModuleDiscovery.Discover(typeof(FurionModuleAssembler).Assembly, typeof(AlphaModule).Assembly, [], logger);
        await Assert.That(entry.Where(descriptor => descriptor.Source == FurionModuleSource.Platform).Select(descriptor => descriptor.ModuleType.FullName!).OrderBy(static name => name, StringComparer.Ordinal)).IsEquivalentTo(s_platformModuleTypes, CollectionOrdering.Matching);
        await Assert.That(entry).Contains(descriptor => descriptor.ModuleType == typeof(GammaModule) && descriptor.Source == FurionModuleSource.Host && descriptor.After.Length == 1);
        await Assert.That(entry).DoesNotContain(descriptor => descriptor.ModuleType == typeof(AbstractFixtureModule) || descriptor.ModuleType == typeof(IInterfaceFixtureModule) || descriptor.ModuleType == typeof(StructFixtureModule) || descriptor.ModuleType == typeof(GenericFixtureModule<>));
        await Assert.That(entry).All(descriptor => descriptor.PluginId == null);
        await Assert.That(entry).Contains(descriptor => descriptor.ModuleType == typeof(AlphaModule) && descriptor.After.Length == 0 && descriptor.Before.Length == 0);

        var noModuleEntry = FurionModuleDiscovery.Discover(typeof(FurionModuleAssembler).Assembly, typeof(Byte).Assembly, [], logger);
        await Assert.That(noModuleEntry).All(descriptor => descriptor.Source == FurionModuleSource.Platform);

        var hostCount = entry.Count(descriptor => descriptor.Source == FurionModuleSource.Host);
        var configured = FurionModuleDiscovery.Discover(typeof(FurionModuleAssembler).Assembly, null, [s_fixtureAssembly], logger);
        await Assert.That(configured.Count(descriptor => descriptor.Source == FurionModuleSource.Host)).IsEqualTo(hostCount);

        var notLoaded = FurionModuleDiscovery.Discover(typeof(FurionModuleAssembler).Assembly, null, ["Furion.Tests.NotLoadedAssembly"], logger);
        await Assert.That(notLoaded).All(descriptor => descriptor.Source == FurionModuleSource.Platform);
        await Assert.That(FurionModuleDiscovery.ResolveLoadedAssembly("Furion.Tests.NotLoadedAssembly")).IsNull();
        await Assert.That(FurionModuleDiscovery.ResolveLoadedAssembly(s_fixtureAssembly.ToUpperInvariant())).IsSameReferenceAs(typeof(AlphaModule).Assembly);
    }

    /// <summary>
    /// 验证真实宿主按依赖装配夹具模块并给出顺序账
    /// </summary>
    [Test]
    public async Task Host_FixtureModules_AreAssembledInTopologicalOrder()
    {
        using var app = CreateFixtureHost();
        var steps = Snapshot(app).GetModules();
        await Assert.That(steps).IsNotTypeOf<List<FurionModuleStep>>();
        var platform = steps.Where(step => step.Source == FurionModuleSource.Platform).ToArray();
        var host = steps.Where(step => step.Source == FurionModuleSource.Host).ToArray();
        var order = host.Select((step, position) => (step.ModuleTypeName, position)).ToDictionary(item => item.ModuleTypeName, item => item.position);

        await Assert.That(order[typeof(GammaModule).FullName!] > order[typeof(AlphaModule).FullName!]).IsTrue();
        await Assert.That(order[typeof(DeltaModule).FullName!] < order[typeof(BetaModule).FullName!]).IsTrue();
        await Assert.That(order[typeof(HostedServiceAlphaModule).FullName!] > order[typeof(HostedServiceBetaModule).FullName!]).IsTrue();
        await Assert.That(order[typeof(PhaseBetaModule).FullName!] > order[typeof(PhaseAlphaModule).FullName!]).IsTrue();
        await Assert.That(steps.Select(step => step.Index)).IsEquivalentTo(Enumerable.Range(1, steps.Count), CollectionOrdering.Matching);
        await Assert.That(host).All(step => step.AssemblyName == s_fixtureAssembly);

        await Assert.That(platform).All(step => step.AssemblyName == s_platformAssembly);

        await Assert.That(platform.Select(step => step.ModuleTypeName).OrderBy(static name => name, StringComparer.Ordinal)).IsEquivalentTo(s_platformModuleTypes, CollectionOrdering.Matching);
        var platformOrder = platform.ToDictionary(step => step.ModuleTypeName, step => step.Index);
        await Assert.That(platformOrder[typeof(FurionCoreServicesModule).FullName!] < platformOrder[typeof(FurionControllersSetupModule).FullName!]).IsTrue();
        await Assert.That(platformOrder[typeof(FurionControllersSetupModule).FullName!] < platformOrder[typeof(FurionStartupModule).FullName!]).IsTrue();
        await Assert.That(platformOrder[typeof(FurionStartupModule).FullName!] < platformOrder[typeof(FurionBundledPluginsModule).FullName!]).IsTrue();

        using var again = CreateFixtureHost();
        await Assert.That(Snapshot(again).GetModules().Select(step => step.ModuleTypeName)).IsEquivalentTo(steps.Select(step => step.ModuleTypeName), CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证两期共用同一模块实例且构建期先于应用期
    /// </summary>
    [Test]
    public async Task Host_TwoPhases_ShareInstanceBehindBuildBarrier()
    {
        ModuleFixtureProbe.Reset();
        using var app = CreateFixtureHost();

        await Assert.That(ModuleFixtureProbe.Snapshot()).IsEquivalentTo(["builder:PhaseAlphaModule:1", "builder:PhaseBetaModule:1", "app:PhaseAlphaModule:2", "app:PhaseBetaModule:2"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证服务注册账如实投影来源、生效实现与注册次数
    /// </summary>
    [Test]
    public async Task Host_ServiceLedger_ReportsSourceImplementationAndCount()
    {
        using var app = CreateFixtureHost();

        var fixtureService = (await Assert.That(app.Services.GetRequiredService<IModuleFixtureService>()).IsTypeOf<ModuleFixtureService>())!;
        await Assert.That(fixtureService.Read()).IsEqualTo("fixture");
        await Assert.That(app.Services.GetRequiredService<IModuleFixtureMarker>()).IsTypeOf<ModuleFixtureMarker>();

        var ledger = Snapshot(app).GetServices();
        var service = ledger.Single(entry => entry.ServiceTypeName == typeof(IModuleFixtureService).FullName);
        await Assert.That(service.ImplementationTypeName).IsEqualTo(typeof(ModuleFixtureService).FullName);
        await Assert.That(service.Lifetime).IsEqualTo(ServiceLifetime.Singleton);
        await Assert.That(service.Source).IsEqualTo(FurionModuleSource.Host);
        await Assert.That(service.Count).IsEqualTo(1);

        var duplicate = ledger.Single(entry => entry.ServiceTypeName == typeof(IModuleFixtureMarker).FullName);
        await Assert.That(duplicate.Count).IsEqualTo(2);
        await Assert.That(duplicate.ImplementationTypeName).IsEqualTo(typeof(ModuleFixtureMarker).FullName);

        var platform = ledger.Single(entry => entry.ServiceTypeName == typeof(IModuleFixtureLateService).FullName);
        await Assert.That(platform.ImplementationTypeName).IsNull();
        await Assert.That(platform.Source).IsEqualTo(FurionModuleSource.Platform);
        await Assert.That(platform.Count).IsEqualTo(1);
    }

    /// <summary>
    /// 验证模块删除既有注册后服务账的来源与数量仍准确
    /// </summary>
    /// <remarks>
    /// 模块甲注册四个服务，模块乙删除其中两个再注册自己的两个服务。
    /// 被删除的服务不再出现，剩余服务的来源与次数按实际注册方记账。
    /// </remarks>
    [Test]
    public async Task Host_LogAndLedger_RemainAccurateWhenModuleRemovesRegistrations()
    {
        var builder = WebApplication.CreateBuilder(["--" + ModuleFixtureKeys.LedgerModules + "=true"]);
        _ = FurionModuleAssembler.RunServicePhase(
            builder.Services,
            new FurionOptions { Modules = new FurionModuleOptions { LogOrder = false } },
            new FurionModuleSeed(builder),
            [
                Descriptor(typeof(LedgerAlphaModule), pluginId: "acme", source: FurionModuleSource.Plugin),
                Descriptor(typeof(LedgerBetaModule))
            ]);

        using var provider = builder.Services.BuildServiceProvider();
        var ledger = provider.GetRequiredService<IFurionModuleSnapshot>().GetServices();

        await Assert.That(ledger).DoesNotContain(static entry => entry.ServiceTypeName == typeof(ILedgerRemovedService).FullName);
        await Assert.That(ledger).DoesNotContain(static entry => entry.ImplementationTypeName == typeof(LedgerRemovedService).FullName);

        var alpha = (await Assert.That(ledger).HasSingleItem(static entry => entry.ServiceTypeName == typeof(ILedgerAlphaService).FullName))!;
        await Assert.That(alpha.Count).IsEqualTo(1);
        await Assert.That(alpha.ImplementationTypeName).IsEqualTo(typeof(LedgerAlphaFallbackService).FullName);
        await Assert.That(alpha.Source).IsEqualTo(FurionModuleSource.Plugin);

        var beta = (await Assert.That(ledger).HasSingleItem(static entry => entry.ServiceTypeName == typeof(ILedgerBetaService).FullName))!;
        await Assert.That(beta.Count).IsEqualTo(1);
        await Assert.That(beta.ImplementationTypeName).IsEqualTo(typeof(LedgerBetaService).FullName);
        await Assert.That(beta.Source).IsEqualTo(FurionModuleSource.Host);

        var shared = (await Assert.That(ledger).HasSingleItem(static entry => entry.ServiceTypeName == typeof(ILedgerSharedService).FullName))!;
        await Assert.That(shared.Count).IsEqualTo(2);
        await Assert.That(shared.ImplementationTypeName).IsEqualTo(typeof(LedgerSharedBetaService).FullName);
        await Assert.That(shared.Source).IsEqualTo(FurionModuleSource.Host);
    }

    /// <summary>
    /// 验证宿主自定义快照实现优先
    /// </summary>
    [Test]
    public async Task Host_CustomSnapshot_TakesPrecedence()
    {
        var custom = new StubModuleSnapshot();
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddSingleton<IFurionModuleSnapshot>(custom);
        builder.AddFurion(options => options.Modules.Assemblies = [s_fixtureAssembly]);
        using var app = builder.Build();
        app.UseFurion();

        await Assert.That(app.Services.GetRequiredService<IFurionModuleSnapshot>()).IsSameReferenceAs(custom);
    }

    /// <summary>
    /// 验证模块构建期异常即启动失败且带模块名与内层原因
    /// </summary>
    [Test]
    public async Task Host_BuilderPhaseException_FailsStartupWithModuleName()
    {
        var exception = (await Assert.That(() => FurionApp.CreateApp(
            new WebApplicationOptions { Args = ["--" + ModuleFixtureKeys.FailModule + "=" + nameof(ThrowingModule)] },
            options => options.Modules.Assemblies = [s_fixtureAssembly])).ThrowsExactly<FurionModuleException>())!;

        await Assert.That(exception.Code).IsEqualTo("module.failed");
        await Assert.That(exception.Message).Contains("ThrowingModule");
        await Assert.That(exception.Message).Contains("ConfigureBuilder");
        await Assert.That((await Assert.That(exception.InnerException).IsTypeOf<InvalidOperationException>())!.Message).IsEqualTo("Module fixture builder failure.");
    }

    /// <summary>
    /// 验证后继模块失败时释放已构造的前序模块实例
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SecondModuleFails_ReleasesFirstModuleInstance(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        ModuleFixtureReleaseProbe.Reset();
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = ["--" + ModuleFixtureKeys.FailModule + "=" + nameof(FailingSecondModule)]
        });

        var exception = (await Assert.That(() => builder.AddFurion(options => options.Modules.Assemblies = [s_fixtureAssembly]))
            .ThrowsExactly<FurionModuleException>())!;

        await Assert.That(exception.Code).IsEqualTo("module.failed");
        await Assert.That(ModuleFixtureReleaseProbe.DisposeCount).IsEqualTo(1)
            .Because("the modules constructed before the failing module must be released when assembly fails.");
    }

    /// <summary>
    /// 验证模块应用期异常即启动失败且带模块名与内层原因
    /// </summary>
    [Test]
    public async Task Host_AppPhaseException_FailsStartupWithModuleName()
    {
        var exception = (await Assert.That(() => FurionApp.CreateApp(
            new WebApplicationOptions { Args = ["--" + ModuleFixtureKeys.FailModule + "=" + nameof(ThrowingAppModule)] },
            options => options.Modules.Assemblies = [s_fixtureAssembly])).ThrowsExactly<FurionModuleException>())!;

        await Assert.That(exception.Code).IsEqualTo("module.failed");
        await Assert.That(exception.Message).Contains("ThrowingAppModule");
        await Assert.That(exception.Message).Contains("ConfigureApp");
        await Assert.That((await Assert.That(exception.InnerException).IsTypeOf<InvalidOperationException>())!.Message).IsEqualTo("Module fixture app failure.");
    }

    /// <summary>
    /// 验证模块构造挂死在装配限时内放弃并快速失败
    /// </summary>
    [Test]
    public async Task Host_HangingConstructor_FailsFastWithinTimeout()
    {
        var (exception, elapsed) = await RunHangingHost(() => ModuleFixtureHangs.ArmedConstructor = nameof(HangingConstructorModule));

        await Assert.That(exception.Code).IsEqualTo("module.failed");
        await Assert.That(exception.Message).Contains(nameof(HangingConstructorModule));
        await Assert.That(elapsed < s_hangBounded).IsTrue().Because($"The hung module must fail within the bounded time; actual elapsed {elapsed.TotalSeconds:0.##}s");
    }

    /// <summary>
    /// 验证模块构建期挂死在装配限时内放弃并快速失败
    /// </summary>
    [Test]
    public async Task Host_HangingBuilder_FailsFastWithinTimeout()
    {
        var (exception, elapsed) = await RunHangingHost(static () => { }, ["--" + ModuleFixtureKeys.HangModule + "=" + nameof(HangingBuilderModule)]);

        await Assert.That(exception.Code).IsEqualTo("module.failed");
        await Assert.That(exception.Message).Contains(nameof(HangingBuilderModule));
        await Assert.That(exception.Message).Contains("ConfigureBuilder");
        await Assert.That(elapsed < s_hangBounded).IsTrue().Because($"The hung module must fail within the bounded time; actual elapsed {elapsed.TotalSeconds:0.##}s");
    }

    /// <summary>
    /// 验证模块应用期挂死在装配限时内放弃并快速失败
    /// </summary>
    [Test]
    public async Task Host_HangingApp_FailsFastWithinTimeout()
    {
        var (exception, elapsed) = await RunHangingHost(static () => { }, ["--" + ModuleFixtureKeys.HangModule + "=" + nameof(HangingAppModule)]);

        await Assert.That(exception.Code).IsEqualTo("module.failed");
        await Assert.That(exception.Message).Contains(nameof(HangingAppModule));
        await Assert.That(exception.Message).Contains("ConfigureApp");
        await Assert.That(elapsed < s_hangBounded).IsTrue().Because($"The hung module must fail within the bounded time; actual elapsed {elapsed.TotalSeconds:0.##}s");
    }

    /// <summary>
    /// 验证模块注册的托管服务按模块序启动且晚于插件激活宿主注册
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Host_HostedServices_StartInModuleOrderAfterPluginActivation(CancellationToken cancellationToken)
    {
        ModuleFixtureProbe.Reset();
        var builder = WebApplication.CreateBuilder(["--urls", "http://127.0.0.1:0"]);
        builder.AddFurion(options => options.Modules.Assemblies = [s_fixtureAssembly]);
        using var app = builder.Build();
        app.UseFurion();

        var descriptors = builder.Services.ToArray();
        var activationIndex = Array.FindIndex(descriptors, descriptor => descriptor.ImplementationType == typeof(FurionPluginStartupHost));
        var hostedIndex = Array.FindIndex(descriptors, descriptor => descriptor.ImplementationType == typeof(ProbeHostedServiceAlpha));
        await Assert.That(activationIndex >= 0 && hostedIndex > activationIndex).IsTrue();

        await app.StartBoundedAsync(cancellationToken: cancellationToken);
        try
        {
            var events = ModuleFixtureProbe.Snapshot();
            var alpha = events.ToList().IndexOf(nameof(ProbeHostedServiceAlpha));
            var beta = events.ToList().IndexOf(nameof(ProbeHostedServiceBeta));
            await Assert.That(beta >= 0 && alpha > beta).IsTrue();
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
        }
    }

    /// <summary>
    /// 验证装配期模块在应用期挂的根端点与短路中间件随宿主启动生效
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Host_AppPhaseModule_WiresRootEndpointAndMiddleware(CancellationToken cancellationToken)
    {
        var builder = WebApplication.CreateBuilder(["--urls", "http://127.0.0.1:0"]);
        builder.AddFurion(options =>
        {
            options.Modules.Assemblies = [s_fixtureAssembly];
            options.Modules.LogOrder = false;
        });
        using var app = builder.Build();
        app.UseFurion();

        await app.StartBoundedAsync(cancellationToken: cancellationToken);
        try
        {
            using var client = new HttpClient();
            var baseUrl = app.Urls.First();
            await Assert.That(await client.GetStringAsync(baseUrl + "/fixture-wired-endpoint", cancellationToken)).IsEqualTo("endpoint-ok");
            await Assert.That(await client.GetStringAsync(baseUrl + "/fixture-wired-middleware", cancellationToken)).IsEqualTo("middleware-ok");
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
        }
    }

    /// <summary>
    /// 验证模块选项只认追加程序集与打印装配顺序两件事
    /// </summary>
    /// <remarks>
    /// 未知配置节不改变装配。
    /// </remarks>
    [Test]
    public async Task Host_ModuleOptions_IgnoreUnknownKeys()
    {
        using var app = FurionApp.CreateApp(
            new WebApplicationOptions { Args = ["--Furion:Modules:Enabled=false", "--Furion:Modules:LogOrder=false"] },
            options => options.Modules.Assemblies = [s_fixtureAssembly]);

        await Assert.That(Snapshot(app).GetModules()).IsNotEmpty();
        await Assert.That(typeof(FurionModuleOptions).GetProperty("Enabled")).IsNull();
    }

    /// <summary>
    /// 验证无宿主构建器的入口拒绝装配平台模块
    /// </summary>
    [Test]
    public async Task Host_ServiceCollectionEntry_WithoutBuilder_RefusesPlatformModules()
    {
        var builder = WebApplication.CreateBuilder();
        var exception = (await Assert.That(() => builder.Services.AddFurion(null, null)).ThrowsExactly<InvalidOperationException>())!;

        await Assert.That(exception.Message).Contains("FurionApp.Run");
        await Assert.That(exception.Message).Contains(FurionModuleDiscovery.Discover(typeof(FurionModuleAssembler).Assembly, null, [], NullLoggerFactory.Instance.CreateLogger("Furion.Tests"))[0].ModuleTypeName);
    }

    /// <summary>
    /// 验证无宿主构建器的入口失败并给出首个模块
    /// </summary>
    [Test]
    public async Task Host_ServiceCollectionEntry_WithDiscoveredModules_FailsReadably()
    {
        var logger = NullLoggerFactory.Instance.CreateLogger("Furion.Tests");
        var discovered = FurionModuleDiscovery.Discover(typeof(FurionModuleAssembler).Assembly, null, [s_fixtureAssembly], logger);
        var builder = WebApplication.CreateBuilder();
        var exception = (await Assert.That(() => builder.Services.AddFurion(options => options.Modules.Assemblies = [s_fixtureAssembly], null)).ThrowsExactly<InvalidOperationException>())!;

        await Assert.That(discovered).Contains(descriptor => descriptor.ModuleType == typeof(AlphaModule) && descriptor.Source == FurionModuleSource.Host);
        await Assert.That(exception.Message).Contains("FurionApp.Run");
        await Assert.That(exception.Message).Contains(discovered[0].ModuleTypeName);
    }

    /// <summary>
    /// 验证引擎服务期与应用期的空参数校验
    /// </summary>
    [Test]
    public async Task Engine_NullArguments_ThrowArgumentNullException()
    {
        await Assert.That(() => FurionModuleAssembler.RunServicePhase(null!, new FurionOptions(), null)).ThrowsExactly<ArgumentNullException>();
        await Assert.That(() => FurionModuleAssembler.RunServicePhase(new ServiceCollection(), null!, null)).ThrowsExactly<ArgumentNullException>();
        await Assert.That(() => FurionModuleAssembler.RunAppPhase(null!)).ThrowsExactly<ArgumentNullException>();
    }

    /// <summary>
    /// 验证模块缺少无参构造器与构造抛异常各自按码失败
    /// </summary>
    [Test]
    public async Task Engine_ConstructorFailures_ThrowModuleFailed()
    {
        await Assert.That(typeof(NoConstructorModule).GetConstructor(Type.EmptyTypes)).IsNull();
        await Assert.That(new NoConstructorModule("value").Value).IsEqualTo("value");

        var missing = (await Assert.That(() => RunServicePhase([Descriptor(typeof(NoConstructorModule))])).ThrowsExactly<FurionModuleException>())!;
        await Assert.That(missing.Code).IsEqualTo("module.failed");
        await Assert.That(missing.Message).Contains("NoConstructorModule");
        await Assert.That(missing.Message).Contains("parameterless constructor");
        await Assert.That(missing.Message).Contains("context.Services");
        await Assert.That(missing.InnerException).IsNull();

        var throwing = (await Assert.That(() => RunServicePhase([Descriptor(typeof(ThrowingConstructorModule))])).ThrowsExactly<FurionModuleException>())!;
        await Assert.That(throwing.Code).IsEqualTo("module.failed");
        await Assert.That(throwing.Message).Contains("ThrowingConstructorModule");
        await Assert.That((await Assert.That(throwing.InnerException).IsTypeOf<InvalidOperationException>())!.Message).IsEqualTo("Module fixture constructor failure.");
    }

    /// <summary>
    /// 验证模块装配超时后晚到的服务登记不修改宿主集合
    /// </summary>
    [Test]
    public async Task Engine_ConfigureBuilderTimeout_LateRegistrationDoesNotTouchHostServices()
    {
        var builder = WebApplication.CreateBuilder();
        var options = new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions { StartupTimeout = TimeSpan.FromMilliseconds(800) },
            Modules = new FurionModuleOptions { LogOrder = false }
        };

        var exception = (await Assert.That(() => FurionModuleAssembler.RunServicePhase(
            builder.Services,
            options,
            new FurionModuleSeed(builder),
            [Descriptor(typeof(SlowRegistrationModule))])).ThrowsExactly<FurionModuleException>())!;

        await Assert.That(exception.Code).IsEqualTo("module.failed");
        await Assert.That(exception.Message).Contains("did not complete");
        await Assert.That(exception.Message).Contains(nameof(SlowRegistrationModule));

        Thread.Sleep(2000); // furion-wait-discipline-ignore: bounded module timeout probe | 为何有界: 固定 2 秒，模块装配超时兜底

        await Assert.That(builder.Services).DoesNotContain(static registration => registration.ServiceType == typeof(ISlowRegisteredService));
    }

    /// <summary>
    /// 验证服务期模块共享同一份装配总预算
    /// </summary>
    /// <remarks>
    /// 两个慢速模块各自等待 600 毫秒，总预算 1000 毫秒。第二个模块只能用剩余预算并超时。
    /// </remarks>
    [Test]
    public async Task Engine_ModuleBudget_IsSharedAcrossModules()
    {
        var budget = TimeSpan.FromMilliseconds(1000);
        var builder = WebApplication.CreateBuilder(["--" + ModuleFixtureKeys.SlowBuilderMilliseconds + "=600"]);
        var options = new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions { StartupTimeout = budget },
            Modules = new FurionModuleOptions { LogOrder = false }
        };

        var stopwatch = Stopwatch.StartNew();
        var exception = (await Assert.That(() => FurionModuleAssembler.RunServicePhase(
            builder.Services,
            options,
            new FurionModuleSeed(builder),
            [Descriptor(typeof(SlowPhasedAlphaModule)), Descriptor(typeof(SlowPhasedBetaModule))])).ThrowsExactly<FurionModuleException>())!;
        stopwatch.Stop();

        await Assert.That(exception.Code).IsEqualTo("module.failed");
        await Assert.That(stopwatch.Elapsed).IsLessThan(TimeSpan.FromSeconds(5))
            .Because($"the second module must spend only the remaining shared budget; actual elapsed {stopwatch.Elapsed.TotalSeconds:0.##}s");
    }

    /// <summary>
    /// 验证单个构建期模块超出自身预算时装配失败
    /// </summary>
    /// <remarks>
    /// 慢速模块等待时长超过预算，装配按模块名超时。
    /// </remarks>
    [Test]
    public async Task Engine_ModuleBudget_SingleModuleOverBudget_TimesOut()
    {
        var budget = TimeSpan.FromMilliseconds(500);
        var builder = WebApplication.CreateBuilder(["--" + ModuleFixtureKeys.SlowBuilderMilliseconds + "=1500"]);
        var options = new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions { StartupTimeout = budget },
            Modules = new FurionModuleOptions { LogOrder = false }
        };

        var exception = (await Assert.That(() => FurionModuleAssembler.RunServicePhase(
            builder.Services,
            options,
            new FurionModuleSeed(builder),
            [Descriptor(typeof(SlowPhasedAlphaModule))])).ThrowsExactly<FurionModuleException>())!;

        await Assert.That(exception.Code).IsEqualTo("module.failed");
        await Assert.That(exception.Message).Contains("did not complete");
        await Assert.That(exception.Message).Contains(nameof(SlowPhasedAlphaModule));
    }

    /// <summary>
    /// 验证多个模块的应用期步骤共用同一份装配预算
    /// </summary>
    /// <remarks>
    /// 两个慢速模块各自等待接近预算的时长。
    /// 第二个模块只拿到剩余预算，应用期装配按时超时。
    /// 应用期总耗时不超过一份预算的两倍。
    /// </remarks>
    [Test]
    public async Task Engine_AppPhaseModuleBudget_SharedAcrossStages()
    {
        var budget = TimeSpan.FromMilliseconds(2000);
        var builder = WebApplication.CreateBuilder(["--" + ModuleFixtureKeys.SlowAppMilliseconds + "=1400"]);
        builder.AddFurion(options =>
        {
            options.Modules.Assemblies = [s_fixtureAssembly];
            options.Modules.LogOrder = false;
            options.PluginHost.StartupTimeout = budget;
        });
        using var app = builder.Build();

        var stopwatch = Stopwatch.StartNew();
        var exception = (await Assert.That(() => app.UseFurion()).ThrowsExactly<FurionModuleException>())!;
        stopwatch.Stop();

        await Assert.That(exception.Code).IsEqualTo("module.failed");
        await Assert.That(exception.Message).Contains("did not complete");
        await Assert.That(exception.Message).Contains(nameof(SlowPhasedBetaModule));
        await Assert.That(stopwatch.Elapsed < budget * 2).IsTrue().Because($"The whole app phase must stay inside the shared budget; actual elapsed {stopwatch.Elapsed.TotalSeconds:0.##}s");
    }

    /// <summary>
    /// 验证模块装配保留调用方的执行上下文
    /// </summary>
    [Test]
    public async Task Engine_ConfigureBuilder_FlowsExecutionContext()
    {
        var previous = AmbientProbeModule.Probe.Value;
        AmbientProbeModule.Observed = null;
        AmbientProbeModule.Probe.Value = "module-flow";
        try
        {
            _ = RunServicePhase([Descriptor(typeof(AmbientProbeModule))]);

            await Assert.That(AmbientProbeModule.Observed).IsEqualTo("module-flow");
        }
        finally
        {
            AmbientProbeModule.Probe.Value = previous;
            AmbientProbeModule.Observed = null;
        }
    }

    /// <summary>
    /// 验证插件与平台来源在顺序账与服务账里如实分组
    /// </summary>
    [Test]
    public async Task Engine_PluginAndPlatformSources_AreProjected()
    {
        var services = new ServiceCollection();
        var builder = WebApplication.CreateBuilder();
        var assembly = FurionModuleAssembler.RunServicePhase(services, new FurionOptions(), new FurionModuleSeed(builder), [
            Descriptor(typeof(PhaseAlphaModule), pluginId: "acme", source: FurionModuleSource.Plugin),
            Descriptor(typeof(PhaseBetaModule), source: FurionModuleSource.Platform)
        ]);

        var alphaStep = assembly.Plan.Steps.First(s => s.ModuleTypeName == typeof(PhaseAlphaModule).FullName);
        var betaStep = assembly.Plan.Steps.First(s => s.ModuleTypeName == typeof(PhaseBetaModule).FullName);
        await Assert.That(alphaStep.Source).IsEqualTo(FurionModuleSource.Plugin);
        await Assert.That(alphaStep.PluginId).IsEqualTo("acme");
        await Assert.That(betaStep.Source).IsEqualTo(FurionModuleSource.Platform);
        await Assert.That(betaStep.PluginId).IsNull();
        await Assert.That(assembly.Services).IsSameReferenceAs(services);
        await Assert.That(services.BuildServiceProvider().GetRequiredService<IFurionModuleSnapshot>()).IsSameReferenceAs(assembly.Snapshot);

        var projected = FurionServiceLedger.Project(services, assembly.Ranges);
        var alphaService = projected.Single(entry => entry.ServiceTypeName == typeof(PhaseAlphaMarker).FullName);
        var betaService = projected.Single(entry => entry.ServiceTypeName == typeof(PhaseBetaMarker).FullName);
        await Assert.That(alphaService.Source).IsEqualTo(FurionModuleSource.Plugin);
        await Assert.That(betaService.Source).IsEqualTo(FurionModuleSource.Platform);
    }

    /// <summary>
    /// 验证应用期结束后不再持有可回收模块的实例与类型
    /// </summary>
    [Test]
    public async Task Engine_AfterAppPhase_ReleasesModuleInstancesAndTypes()
    {
        var (instance, type, steps) = AssembleCollectibleModules();
        var hostSteps = steps.Where(step => step.Source == FurionModuleSource.Host).ToArray();

        await Assert.That(hostSteps).Count().IsEqualTo(8);
        for (var attempt = 0; attempt < 16 && (instance.IsAlive || type.IsAlive); attempt++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        await Assert.That(instance.IsAlive).IsFalse().Because("The module instance must be collected after all ConfigureApp calls complete.");
        await Assert.That(type.IsAlive).IsFalse().Because("The module type must be collected after all ConfigureApp calls complete.");
        await Assert.That(hostSteps.Select(step => step.ModuleTypeName).Distinct()).Count().IsEqualTo(8);
        foreach (var step in hostSteps)
        {
            await Assert.That(step.ModuleTypeName).Contains("EmittedModule");
        }
    }

    /// <summary>
    /// 验证百万级服务注册账按需扫描在 30 秒内完成
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Timeout(FurionTestTimeouts.Scale)]
    [Category(FurionTestCategories.Scale)]
    public async Task Engine_MillionRegistrations_ScanLinearlyOnDemand(CancellationToken cancellationToken)
    {
        const int registrations = 1_000_000;
        var builder = WebApplication.CreateBuilder(["--" + ModuleFixtureKeys.BulkRegistrations + "=" + registrations]);
        builder.AddFurion(options =>
        {
            options.Modules.Assemblies = [s_fixtureAssembly];
            options.Modules.LogOrder = false;
        });
        builder.Services.AddSingleton<IModuleFixtureLateService, ModuleFixtureLateService>();
        using var app = builder.Build();
        app.UseFurion();

        var snapshot = Snapshot(app);
        var start = Stopwatch.GetTimestamp();
        var ledger = snapshot.GetServices();
        var elapsed = Stopwatch.GetElapsedTime(start);

        var bulk = ledger.Single(entry => entry.ServiceTypeName == typeof(IModuleFixtureMarker).FullName);
        await Assert.That(bulk.Count).IsEqualTo(registrations + 2);
        await Assert.That(bulk.Source).IsEqualTo(FurionModuleSource.Host);
        var late = ledger.Single(entry => entry.ServiceTypeName == typeof(IModuleFixtureLateService).FullName);
        await Assert.That(late.Source).IsEqualTo(FurionModuleSource.Platform);
        TestContext.Current!.Output.WriteLine("service ledger scan of 1,000,000 registrations took " + elapsed.TotalMilliseconds.ToString("0.0") + " ms.");
        await Assert.That(elapsed < TimeSpan.FromSeconds(30)).IsTrue().Because($"Linear scan of the million-scale service registry took {elapsed.TotalMilliseconds:0.0} ms");
        await Assert.That(snapshot.GetServices()).IsSameReferenceAs(ledger);
    }

    /// <summary>
    /// 验证模块注册服务时服务期只全量重扫一次服务集合
    /// </summary>
    /// <remarks>
    /// 动态生成 28 个构建期注册服务的模块。
    /// 生存期索引在整个服务期只被观察一次。
    /// </remarks>
    [Test]
    public async Task Engine_ModulesRegisteringServices_RemainLinear()
    {
        const int moduleCount = 28;
        var assemblyName = "Furion.Tests.RegisteringModules." + Guid.NewGuid().ToString("N");
        var emitted = ModuleEmitter.Emit(assemblyName, moduleCount, typeof(RegisteringModule));
        var services = new ServiceCollection();
        var lifetimes = new FurionHostServiceLifetimes(services);
        services.AddSingleton(lifetimes);
        var builder = WebApplication.CreateBuilder();
        var assembly = FurionModuleAssembler.RunServicePhase(
            services,
            new FurionOptions { Modules = new FurionModuleOptions { Assemblies = [assemblyName], LogOrder = false } },
            new FurionModuleSeed(builder));

        var hostSteps = assembly.Plan.Steps.Where(step => step.AssemblyName == assemblyName).ToArray();
        var ledger = FurionServiceLedger.Project(services, assembly.Ranges);
        var marker = ledger.Single(entry => entry.ServiceTypeName == typeof(EmittedModuleMarker).FullName);

        await Assert.That(hostSteps).Count().IsEqualTo(moduleCount);
        await Assert.That(marker.Count).IsEqualTo(moduleCount);
        await Assert.That(marker.Source).IsEqualTo(FurionModuleSource.Host);
        await Assert.That(lifetimes.ObservationCount).IsEqualTo(1);
        GC.KeepAlive(emitted);
    }

    /// <summary>
    /// 验证万级模块真实宿主完成两期装配与顺序账
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Timeout(FurionTestTimeouts.Scale)]
    [Category(FurionTestCategories.Scale)]
    public async Task Engine_TenThousandModules_AssembleInRealHost(CancellationToken cancellationToken)
    {
        const int moduleCount = 10_000;
        var assemblyName = "Furion.Tests.ScaleModules." + Guid.NewGuid().ToString("N");
        var scaleAssembly = ModuleEmitter.Emit(assemblyName, moduleCount);
        ModuleInvocationCounter.Reset();
        var start = Stopwatch.GetTimestamp();
        using var app = FurionApp.CreateApp(
            new WebApplicationOptions { Args = ["--urls", "http://127.0.0.1:0"] },
            options =>
            {
                options.Modules.Assemblies = [assemblyName];
                options.Modules.LogOrder = false;
            });
        await app.StartBoundedAsync(cancellationToken: cancellationToken);
        var steps = Snapshot(app).GetModules();
        await app.StopBoundedAsync(cancellationToken: cancellationToken);
        var elapsed = Stopwatch.GetElapsedTime(start);
        var hostSteps = steps.Where(step => step.Source == FurionModuleSource.Host).ToArray();
        TestContext.Current!.Output.WriteLine($"10,000 modules: discovery + sort + two phases + real host start/stop took {elapsed.TotalMilliseconds:0.0} ms, ledger {steps.Count} entries.");
        await Assert.That(hostSteps.Length).IsEqualTo(moduleCount).Because($"A real host completed discovery, sorting, two-phase execution and ordering accounting for 10,000 modules in {elapsed.TotalMilliseconds:0.0} ms; host step ordering records: {hostSteps.Length}");
        await Assert.That(ModuleInvocationCounter.BuilderCalls).IsEqualTo(moduleCount);
        await Assert.That(ModuleInvocationCounter.AppCalls).IsEqualTo(moduleCount);
        GC.KeepAlive(scaleAssembly);
    }

    /// <summary>
    /// 验证模块发现与排序的每模块均摊成本随规模线性
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Timeout(FurionTestTimeouts.Scale)]
    [Category(FurionTestCategories.Scale)]
    public async Task Engine_AmortizedCost_StaysLinearBetweenTwoAndFourThousandModules(CancellationToken cancellationToken)
    {
        if (TestHelpers.IsDebugBuild())
        {
            TestContext.Current!.Output.WriteLine("Amortized module cost timing is skipped in Debug; Release is the only timing gate.");
            return;
        }

        var smallCount = TestHelpers.ScaleSize(2_000, 500);
        var largeCount = TestHelpers.ScaleSize(4_000, 1_000);
        var smallAssembly = "Furion.Tests.RatioSmall." + Guid.NewGuid().ToString("N");
        var largeAssembly = "Furion.Tests.RatioLarge." + Guid.NewGuid().ToString("N");
        var smallAsm = ModuleEmitter.Emit(smallAssembly, smallCount);
        var largeAsm = ModuleEmitter.Emit(largeAssembly, largeCount);

        var warmup = "Furion.Tests.RatioWarmup." + Guid.NewGuid().ToString("N");
        var warmupAsm = ModuleEmitter.Emit(warmup, 200);
        _ = MeasureServicePhase(warmup);

        var small = Smaller(MeasureServicePhase(smallAssembly), Smaller(MeasureServicePhase(smallAssembly), MeasureServicePhase(smallAssembly)));
        var large = Smaller(MeasureServicePhase(largeAssembly), Smaller(MeasureServicePhase(largeAssembly), MeasureServicePhase(largeAssembly)));
        var ratio = large.TotalMilliseconds / largeCount / (small.TotalMilliseconds / smallCount);

        TestContext.Current!.Output.WriteLine($"amortized ratio {ratio:0.###}: 2,000 modules {small.TotalMilliseconds:0.00} ms, 4,000 modules {large.TotalMilliseconds:0.00} ms.");
        await Assert.That(ratio <= 1.6).IsTrue().Because($"Per-module amortized cost ratio {ratio:0.###} exceeds 1.6; measured 2,000 modules {small.TotalMilliseconds:0.00} ms, 4,000 modules {large.TotalMilliseconds:0.00} ms");
        GC.KeepAlive(smallAsm); GC.KeepAlive(largeAsm); GC.KeepAlive(warmupAsm);
    }

    /// <summary>
    /// 验证原生宿主构建选项入口装配真实宿主
    /// </summary>
    [Test]
    public async Task Entry_CreateAppWithNativeOptions_AppliesHostOptions()
    {
        var contentRoot = Path.Combine(Path.GetTempPath(), "furion-modules-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(contentRoot);
        try
        {
            var applicationName = typeof(FurionModuleAssemblyTests).Assembly.GetName().Name!;
            using var app = FurionApp.CreateApp(new WebApplicationOptions { ContentRootPath = contentRoot, ApplicationName = applicationName, EnvironmentName = "Test" }, options => options.Modules.LogOrder = false);

            await Assert.That(app.Environment.ApplicationName).IsEqualTo(applicationName);
            await Assert.That(app.Environment.ContentRootPath).IsEqualTo(contentRoot);
            await Assert.That(Snapshot(app).GetModules().Select(step => step.ModuleTypeName).OrderBy(static name => name, StringComparer.Ordinal)).IsEquivalentTo(s_platformModuleTypes, CollectionOrdering.Matching);
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(contentRoot, wait: true);
        }

        await Assert.That(() => FurionApp.CreateApp((WebApplicationOptions)null!)).ThrowsExactly<ArgumentNullException>();
        await Assert.That(() => FurionApp.Run((WebApplicationOptions)null!, null, CancellationToken.None)).ThrowsExactly<ArgumentNullException>();
    }

    /// <summary>
    /// 验证宿主构建器入口装配平台模块全集并保持服务期相对次序
    /// </summary>
    [Test]
    public async Task Entry_BuilderEntry_AssemblesPlatformModules()
    {
        var builder = WebApplication.CreateBuilder();
        var returned = builder.AddFurion();

        await Assert.That(returned).IsSameReferenceAs(builder);
        using var app = builder.Build();
        app.UseFurion();

        var allSteps = Snapshot(app).GetModules();
        var steps = allSteps.Where(static step => step.Source == FurionModuleSource.Platform).ToList();
        await Assert.That(steps).Count().IsEqualTo(s_platformModuleTypes.Length);
        await Assert.That(steps.Select(step => step.ModuleTypeName).OrderBy(static name => name, StringComparer.Ordinal)).IsEquivalentTo(s_platformModuleTypes, CollectionOrdering.Matching);
        await Assert.That(steps).All(step => step.Source == FurionModuleSource.Platform);
        await Assert.That(typeof(FurionModuleAssembler).Assembly.GetTypes()).DoesNotContain(static type => type.Name == "FurionCapabilityFactoryModule");

        var order = steps.ToDictionary(step => step.ModuleTypeName, step => step.Index);
        await Assert.That(order[typeof(FurionCoreServicesModule).FullName!]).IsEqualTo(1);
        await Assert.That(order[typeof(FurionCoreServicesModule).FullName!] < order[typeof(FurionProductionSafetyModule).FullName!]).IsTrue().Because("The core services module is the single platform root, so the production safety module must be assembled after it.");
        await Assert.That(order[typeof(FurionProductionSafetyModule).FullName!] < order[typeof(FurionAuthenticationEntryModule).FullName!]).IsTrue().Because("The authentication entry module reads the safety facts instance registered by the production safety module.");
        await Assert.That(order[typeof(FurionProductionSafetyModule).FullName!] < order[typeof(FurionStartupModule).FullName!]).IsTrue().Because("The production safety gate must be registered before the plugin startup host so an unsafe host is refused before any plugin activates.");
        await Assert.That(order[typeof(FurionCoreServicesModule).FullName!] < order[typeof(FurionControllersSetupModule).FullName!]).IsTrue();
        await Assert.That(order[typeof(FurionControllersSetupModule).FullName!] < order[typeof(FurionStartupModule).FullName!]).IsTrue();
        await Assert.That(order[typeof(FurionStartupModule).FullName!] < order[typeof(FurionBundledPluginsModule).FullName!]).IsTrue();
        await Assert.That(order[typeof(FurionRoutingModule).FullName!] < order[typeof(FurionPluginFrontendModule).FullName!]).IsTrue();
        await Assert.That(order[typeof(FurionRootMountModule).FullName!] < order[typeof(FurionPluginFrontendModule).FullName!]).IsTrue();
        await Assert.That(order[typeof(FurionPluginFrontendModule).FullName!] < order[typeof(FurionAuthenticationModule).FullName!]).IsTrue();
        await Assert.That(order[typeof(FurionAuthenticationModule).FullName!] < order[typeof(FurionTenantModule).FullName!]).IsTrue();
        await Assert.That(order[typeof(FurionTenantModule).FullName!] < order[typeof(FurionAuthenticationGateModule).FullName!]).IsTrue();
    }

    /// <summary>
    /// 验证能力模块按类型引用声明依赖并落在各自依赖模块之后
    /// </summary>
    [Test]
    public async Task Entry_CapabilityModules_DeclareDependenciesByTypeReference()
    {
        var builder = WebApplication.CreateBuilder();
        builder.AddFurion();
        using var app = builder.Build();
        app.UseFurion();

        var steps = Snapshot(app).GetModules();
        var platform = steps.Where(step => step.Source == FurionModuleSource.Platform).ToArray();

        foreach (var (module, after, before) in s_capabilityModuleDeclarations)
        {
            var step = (await Assert.That(platform).HasSingleItem(item => item.ModuleTypeName == module.FullName))!;
            await Assert.That(step.AfterTypeNames).IsEquivalentTo([.. after.Select(static type => type.FullName!)], CollectionOrdering.Matching);
            await Assert.That(step.BeforeTypeNames).IsEquivalentTo([.. before.Select(static type => type.FullName!)], CollectionOrdering.Matching);
        }

        var order = platform.ToDictionary(step => step.ModuleTypeName, step => step.Index);
        foreach (var (module, after, before) in s_capabilityModuleDeclarations)
        {
            await Assert.That(after).All(afterModule => order[module.FullName!] > order[afterModule.FullName!]);

            await Assert.That(before).All(beforeModule => order[module.FullName!] < order[beforeModule.FullName!]);
        }
    }

    /// <summary>
    /// 验证能力契约在服务账中各登记一次且生命周期为单例
    /// </summary>
    [Test]
    public async Task Entry_ServiceLedger_CapabilityContractsRegisterOnce()
    {
        var builder = WebApplication.CreateBuilder();
        builder.AddFurion();
        using var app = builder.Build();
        app.UseFurion();

        var ledger = Snapshot(app).GetServices();
        var registered = ledger.Select(static item => item.ServiceTypeName).ToHashSet(StringComparer.Ordinal);
        var missing = s_capabilityContracts.Where(contract => !registered.Contains(contract.FullName!)).Select(static contract => contract.FullName!).ToArray();
        await Assert.That(missing).Count().IsEqualTo(0);

        foreach (var contract in s_capabilityContracts)
        {
            var entry = (await Assert.That(ledger).HasSingleItem(item => item.ServiceTypeName == contract.FullName))!;
            await Assert.That(entry.Count).IsEqualTo(1);
            await Assert.That(entry.Lifetime).IsEqualTo(ServiceLifetime.Singleton);
        }
    }

    /// <summary>
    /// 验证原生宿主构建选项入口按停机令牌优雅停机
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Entry_RunWithNativeOptions_StopsGracefully(CancellationToken cancellationToken)
    {
        var port = TestHelpers.GetFreePort();
        using var cts = new CancellationTokenSource();
        var task = Task.Run(() => FurionApp.Run(new WebApplicationOptions { Args = ["--urls", "http://127.0.0.1:" + port] }, null, cts.Token), cancellationToken);
        try
        {
            using var client = new HttpClient();
            var response = await TestHelpers.RetryOnTimeoutAsync(() => PollServingAsync(client, port));
            await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
        }
        finally
        {
            cts.Cancel();
            await task.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);
        }
    }

    /// <summary>
    /// 验证精简构建器可用并能正常提供端点
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Entry_SlimBuilder_AssemblesAndServes(CancellationToken cancellationToken)
    {
        var port = TestHelpers.GetFreePort();
        var builder = WebApplication.CreateSlimBuilder(["--urls", "http://127.0.0.1:" + port]);
        builder.AddFurion(options => options.Modules.LogOrder = false);
        using var app = builder.Build();
        app.UseFurion();

        await app.StartBoundedAsync(cancellationToken: cancellationToken);
        try
        {
            await Assert.That(app.Services.GetRequiredService<IFurionPluginRegistry>()).IsNotNull();
            await Assert.That(Snapshot(app).GetModules().Select(step => step.ModuleTypeName).OrderBy(static name => name, StringComparer.Ordinal)).IsEquivalentTo(s_platformModuleTypes, CollectionOrdering.Matching);
            using var client = new HttpClient();
            var response = await client.GetAsync("http://127.0.0.1:" + port + "/furion/missing-plugin/probe", cancellationToken);
            await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
        }
    }

    /// <summary>
    /// 验证空构建器按可读消息拒绝
    /// </summary>
    [Test]
    public async Task Entry_EmptyBuilder_FailsReadably()
    {
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions());
        var exception = (await Assert.That(() => builder.Services.AddFurion(null, null)).ThrowsExactly<NotSupportedException>())!;

        await Assert.That(exception.Message).Contains("CreateBuilder");
        await Assert.That(exception.Message).Contains("CreateEmptyBuilder");
    }

    /// <summary>
    /// 验证两类非空构建器形态经形态校验放行
    /// </summary>
    /// <remarks>
    /// 形态校验只读服务描述符，不解析实例。
    /// </remarks>
    [Test]
    public async Task Entry_NonEmptyBuilderShapes_PassShapeGuard()
    {
        var plain = new ServiceCollection();
        var plainException = (await Assert.That(() => plain.AddFurion(null, null)).ThrowsExactly<InvalidOperationException>())!;
        await Assert.That(plainException.Message).DoesNotContain("CreateEmptyBuilder");
        await Assert.That(plainException.Message).Contains("WebApplicationBuilder");

        var hosted = new ServiceCollection();
        hosted.AddSingleton<IWebHostEnvironment>(static _ => throw new NotSupportedException());
        hosted.AddSingleton<IServer>(static _ => throw new NotSupportedException());
        var hostedException = (await Assert.That(() => hosted.AddFurion(null, null)).ThrowsExactly<InvalidOperationException>())!;
        await Assert.That(hostedException.Message).DoesNotContain("CreateEmptyBuilder");
        await Assert.That(hostedException.Message).Contains("WebApplicationBuilder");
    }

    /// <summary>
    /// 轮询宿主分发面直至可用
    /// </summary>
    /// <param name="client">HTTP 客户端</param>
    /// <param name="port">端口号</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>分发面响应</returns>
    /// <exception cref="TimeoutException">10 秒内宿主未开始提供端点时抛出</exception>
    private static async Task<HttpResponseMessage> PollServingAsync(HttpClient client, int port, CancellationToken cancellationToken = default)
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            try
            {
                return await client.GetAsync("http://127.0.0.1:" + port + "/furion/missing-plugin/probe", cancellationToken);
            }
            catch (HttpRequestException)
            {
                await Task.Delay(100, cancellationToken);
            }
        }

        throw new TimeoutException("Host did not start serving within 10 seconds.");
    }

    /// <summary>
    /// 装配可回收模块集合并取弱引用
    /// </summary>
    /// <returns>模块实例与类型的弱引用以及顺序账</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (WeakReference Instance, WeakReference Type, IReadOnlyList<FurionModuleStep> Steps) AssembleCollectibleModules()
    {
        var assemblyName = "Furion.Tests.CollectibleModules." + Guid.NewGuid().ToString("N");
        var collectibleAsm = ModuleEmitter.Emit(assemblyName, 8);
        var builder = WebApplication.CreateBuilder();
        builder.AddFurion(options =>
        {
            options.Modules.Assemblies = [assemblyName];
            options.Modules.LogOrder = false;
        });
        WeakReference instance;
        WeakReference type;
        using (var probe = builder.Services.BuildServiceProvider())
        {
            var executor = probe.GetRequiredService<FurionModuleComposition>().Plan.Executors.First(item => item.ModuleTypeName.Contains("EmittedModule", StringComparison.Ordinal));
            instance = new WeakReference(executor.Instance);
            type = new WeakReference(executor.ModuleType);
        }
        GC.KeepAlive(collectibleAsm);

        using var app = builder.Build();
        app.UseFurion();
        var steps = Snapshot(app).GetModules();
        return (instance, type, steps);
    }

    /// <summary>
    /// 只运行模块服务期并测量耗时
    /// </summary>
    /// <param name="assemblyName">模块程序集简单名</param>
    /// <returns>服务期耗时</returns>
    private static TimeSpan MeasureServicePhase(string assemblyName)
    {
        var builder = WebApplication.CreateBuilder();
        var seed = new FurionModuleSeed(builder);
        var start = Stopwatch.GetTimestamp();
        var engine = FurionModuleAssembler.RunServicePhase(builder.Services, new FurionOptions { Modules = new FurionModuleOptions { Assemblies = [assemblyName], LogOrder = false } }, seed);
        var elapsed = Stopwatch.GetElapsedTime(start);
        engine.Release();
        return elapsed;
    }

    /// <summary>
    /// 取较小耗时
    /// </summary>
    /// <param name="left">左耗时</param>
    /// <param name="right">右耗时</param>
    /// <returns>较小耗时</returns>
    private static TimeSpan Smaller(TimeSpan left, TimeSpan right) => left <= right ? left : right;

    /// <summary>
    /// 挂死装配测试的限时耗时上限
    /// </summary>
    private static readonly TimeSpan s_hangBounded = TimeSpan.FromSeconds(30);

    /// <summary>
    /// 装配挂死模块并以短装配限时启动宿主
    /// </summary>
    /// <remarks>
    /// 挂死模块在同步门处阻塞，守卫超时后宿主快速失败。
    /// </remarks>
    /// <param name="arm">设置挂死模块的动作</param>
    /// <param name="args">宿主命令行参数，默认空</param>
    /// <returns>装配失败异常与实际耗时</returns>
    private static async Task<(FurionModuleException Exception, TimeSpan Elapsed)> RunHangingHost(Action arm, string[]? args = null)
    {
        arm();
        var stopwatch = Stopwatch.StartNew();
        try
        {
            var exception = (await Assert.That(() => FurionApp.CreateApp(
                new WebApplicationOptions { Args = args ?? [] },
                options =>
                {
                    options.Modules.Assemblies = [s_fixtureAssembly];
                    options.PluginHost.StartupTimeout = TimeSpan.FromMilliseconds(200);
                })).ThrowsExactly<FurionModuleException>())!;
            return (exception, stopwatch.Elapsed);
        }
        finally
        {
            stopwatch.Stop();
            ModuleFixtureHangs.Release();
        }
    }

    /// <summary>
    /// 运行模块服务期
    /// </summary>
    /// <param name="descriptors">模块描述符</param>
    /// <returns>模块装配对象</returns>
    private static FurionModuleComposition RunServicePhase(IReadOnlyList<FurionModuleDescriptor> descriptors)
    {
        var builder = WebApplication.CreateBuilder();
        return FurionModuleAssembler.RunServicePhase(builder.Services, new FurionOptions { Modules = new FurionModuleOptions { LogOrder = false } }, new FurionModuleSeed(builder), descriptors);
    }

    /// <summary>
    /// 创建装配夹具模块的真实宿主
    /// </summary>
    /// <param name="configure">附加配置，默认空</param>
    /// <returns>已装配的宿主</returns>
    private static WebApplication CreateFixtureHost(Action<FurionOptions>? configure = null)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddSingleton<IModuleFixtureLateService>(new ModuleFixtureLateService());
        builder.AddFurion(options =>
        {
            options.Modules.Assemblies = [s_fixtureAssembly];
            options.Modules.LogOrder = false;
            configure?.Invoke(options);
        });
        var app = builder.Build();
        app.UseFurion();
        return app;
    }

    /// <summary>
    /// 取装配快照
    /// </summary>
    /// <param name="app">已装配的宿主</param>
    /// <returns>装配快照</returns>
    private static IFurionModuleSnapshot Snapshot(WebApplication app) => app.Services.GetRequiredService<IFurionModuleSnapshot>();

    /// <summary>
    /// 构造模块描述符
    /// </summary>
    /// <param name="moduleType">模块类型</param>
    /// <param name="after">后置依赖，默认空</param>
    /// <param name="before">前置依赖，默认空</param>
    /// <param name="pluginId">插件标识，默认空</param>
    /// <param name="source">来源，默认 <see cref="FurionModuleSource.Host" /></param>
    /// <returns>模块描述符</returns>
    private static FurionModuleDescriptor Descriptor(Type moduleType, Type[]? after = null, Type[]? before = null, string? pluginId = null, FurionModuleSource source = FurionModuleSource.Host)
    {
        var declaration = after is null && before is null
            ? moduleType.GetCustomAttribute<FurionModuleAttribute>(inherit: false)
            : new FurionModuleAttribute { After = after ?? [], Before = before ?? [] };
        return new FurionModuleDescriptor(moduleType, pluginId, source, declaration);
    }

    /// <summary>
    /// 验证装配计划释放后仍保留宿主侧模块类型
    /// </summary>
    [Test]
    public async Task Composition_AfterRelease_KeepsHostModuleTypes()
    {
        var plan = FurionModulePlanner.Create([Descriptor(typeof(AlphaModule)), Descriptor(typeof(GammaModule))]);
        var composition = new FurionModuleComposition(
            new ServiceCollection(),
            new FurionOptions(),
            new ConfigurationBuilder().Build(),
            NullLoggerFactory.Instance,
            plan,
            [],
            new FurionModuleConstructorCache());

        composition.Release();

        await Assert.That(plan.Descriptors).IsEmpty();
        await Assert.That(composition.HostModuleTypeNames).Contains(typeof(AlphaModule).FullName!);
        await Assert.That(composition.HostModuleTypeNames).Contains(typeof(GammaModule).FullName!);
    }

    /// <summary>
    /// 验证配置节重复登记平台或入口程序集时按引用去重
    /// </summary>
    /// <remarks>
    /// <c>Modules.Assemblies</c> 与平台、入口登记同一程序集时只发现一次。
    /// 重复发现会按 <c>module.duplicate</c> 误报。
    /// </remarks>
    [Test]
    public async Task Discovery_ConfiguredAssemblyAlsoScanned_IsDeduplicated()
    {
        var platformAssembly = typeof(FurionModuleDiscovery).Assembly;
        var sameConfigured = platformAssembly.GetName().Name!;

        var descriptors = FurionModuleDiscovery.Discover(platformAssembly, platformAssembly, [sameConfigured], NullLogger.Instance);

        await Assert.That(descriptors).IsNotEmpty();
        await Assert.That(descriptors.Select(static descriptor => descriptor.ModuleType).Distinct().Count()).IsEqualTo(descriptors.Count);
    }

    /// <summary>
    /// 验证首次装配失败后再次调用会重新装配
    /// </summary>
    /// <remarks>
    /// 幂等标记只在装配成功后写入，失败尝试不得让下一次调用静默返回半初始化宿主。
    /// 裸服务集合没有宿主构建器，第二次调用仍应在模块装配阶段失败。
    /// 配置委托必须再次执行。
    /// </remarks>
    [Test]
    public async Task Entry_AddFurionAfterFailedAttempt_RetriesAssembly()
    {
        var services = new ServiceCollection();
        var attempts = 0;

        await Assert.That(() => services.AddFurion(options =>
        {
            attempts++;
            options.RoutePrefix = " ";
        }, null)).ThrowsExactly<ArgumentException>();

        await Assert.That(attempts).IsEqualTo(1);
        await Assert.That(services.Any(static descriptor => descriptor.ServiceType == typeof(FurionBrainMarker))).IsFalse();

        await Assert.That(() => services.AddFurion(_ => attempts++, null)).ThrowsExactly<InvalidOperationException>()
            .Because("the retry must run assembly again instead of silently returning a half-initialized collection.");

        await Assert.That(attempts).IsEqualTo(2);
        await Assert.That(services.Any(static descriptor => descriptor.ServiceType == typeof(FurionBrainMarker))).IsFalse();
    }

    /// <summary>
    /// 验证宿主模块按锚点插入平台阶段之间
    /// </summary>
    /// <remarks>
    /// 断言锚点、平台模块与宿主模块的相对顺序。
    /// </remarks>
    [Test]
    public async Task PipelineAnchors_PlaceHostModuleBetweenPlatformStages()
    {
        var descriptors = typeof(FurionCoreServicesModule).Assembly.GetTypes()
            .Where(static type => type.GetCustomAttribute<FurionModuleAttribute>(inherit: false) is not null)
            .Select(static type => Descriptor(type))
            .Append(Descriptor(typeof(PipelineProbeModule)))
            .ToArray();
        var plan = FurionModulePlanner.Create(descriptors);
        var order = plan.Steps
            .Select((step, position) => (step.ModuleTypeName, Position: position))
            .ToDictionary(static item => item.ModuleTypeName, static item => item.Position);

        await Assert.That(order[typeof(FurionPipelineAnchors.BeforeRouting).FullName!] < order[typeof(FurionRoutingModule).FullName!]).IsTrue();
        await Assert.That(order[typeof(FurionPipelineAnchors.AfterRouting).FullName!] > order[typeof(FurionRoutingModule).FullName!]).IsTrue();
        await Assert.That(order[typeof(FurionPipelineAnchors.BeforeAuthentication).FullName!] < order[typeof(FurionAuthenticationModule).FullName!]).IsTrue();
        await Assert.That(order[typeof(FurionPipelineAnchors.AfterAuthentication).FullName!] > order[typeof(FurionAuthenticationModule).FullName!]).IsTrue();
        await Assert.That(order[typeof(FurionPipelineAnchors.BeforeAuthorization).FullName!] < order[typeof(FurionAuthenticationGateModule).FullName!]).IsTrue();
        await Assert.That(order[typeof(FurionPipelineAnchors.AfterAuthorization).FullName!] > order[typeof(FurionAuthenticationGateModule).FullName!]).IsTrue();
        await Assert.That(order[typeof(FurionPipelineAnchors.AfterPluginScope).FullName!] > order[typeof(FurionPluginServiceScopeModule).FullName!]).IsTrue();
        await Assert.That(order[typeof(FurionPipelineAnchors.AfterEndpoints).FullName!] > order[typeof(FurionEndpointDataSourcesModule).FullName!]).IsTrue();
        await Assert.That(order[typeof(PipelineProbeModule).FullName!] > order[typeof(FurionPipelineAnchors.AfterRouting).FullName!]).IsTrue();
        await Assert.That(order[typeof(PipelineProbeModule).FullName!] < order[typeof(FurionPipelineAnchors.BeforeAuthentication).FullName!]).IsTrue();
    }

    /// <summary>
    /// 锚点插入探针模块
    /// </summary>
    [FurionModule(
        After = [typeof(FurionPipelineAnchors.AfterRouting)],
        Before = [typeof(FurionPipelineAnchors.BeforeAuthentication)])]
    private sealed class PipelineProbeModule;

    /// <summary>
    /// 模块装配快照的空假实现
    /// </summary>
    /// <remarks>
    /// 取模块清单与服务清单都返回空列表，不读真实装配结果。
    /// 测试用它代替宿主装配好的快照，隔离模块排序等专项行为。
    /// </remarks>
    private sealed class StubModuleSnapshot : IFurionModuleSnapshot
    {
        /// <summary>
        /// 取顺序账
        /// </summary>
        /// <returns>空顺序账</returns>
        public IReadOnlyList<FurionModuleStep> GetModules() => [];

        /// <summary>
        /// 取服务账
        /// </summary>
        /// <returns>空服务账</returns>
        public IReadOnlyList<FurionServiceRegistration> GetServices() => [];
    }
}

/// <summary>
/// 后置注册的服务契约
/// </summary>
/// <remarks>
/// 只有契约没有成员。
/// </remarks>
public interface IModuleFixtureLateService;

/// <summary>
/// 后置注册的服务实现
/// </summary>
/// <remarks>
/// 无状态实现，直接登记到服务容器。
/// </remarks>
public sealed class ModuleFixtureLateService : IModuleFixtureLateService;
