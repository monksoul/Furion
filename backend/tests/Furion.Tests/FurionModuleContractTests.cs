// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Modules.Activation;
using Furion.Plugins.Runtime;
using Furion.Tests.ModuleFixtures;

namespace Furion.Tests;

/// <summary>
/// 模块契约类型的测试
/// </summary>
/// <remarks>
/// 覆盖模块上下文、构建期上下文、应用期上下文与模块选项。
/// 默认值与异常参数名由契约面固定，改动即破坏兼容。
/// </remarks>
public sealed class FurionModuleContractTests
{
    /// <summary>
    /// 验证模块上下文三类空参数各自抛出参数空异常
    /// </summary>
    [Test]
    public async Task ModuleContext_NullArguments_ThrowArgumentNullException()
    {
        var configuration = new ConfigurationBuilder().Build();
        var options = new FurionOptions();
        var loggerFactory = NullLoggerFactory.Instance;

        await Assert.That((await Assert.That(() => new ProbeModuleContext(null!, null!, options, loggerFactory)).ThrowsExactly<ArgumentNullException>())!.ParamName).IsEqualTo("configuration");
        await Assert.That((await Assert.That(() => new ProbeModuleContext(null!, configuration, null!, loggerFactory)).ThrowsExactly<ArgumentNullException>())!.ParamName).IsEqualTo("options");
        await Assert.That((await Assert.That(() => new ProbeModuleContext(null!, configuration, options, null!)).ThrowsExactly<ArgumentNullException>())!.ParamName).IsEqualTo("loggerFactory");
    }

    /// <summary>
    /// 验证模块上下文如实投影两期共有面
    /// </summary>
    [Test]
    public async Task ModuleContext_Properties_ProjectDeclaredValues()
    {
        var configuration = new ConfigurationBuilder().Build();
        var pluginConfiguration = new ConfigurationBuilder().Build();
        var options = new FurionOptions();
        var loggerFactory = NullLoggerFactory.Instance;
        var environment = CreateEnvironment(pluginConfiguration);
        var context = new ProbeModuleContext(environment, configuration, options, loggerFactory);

        await Assert.That(context.PluginEnvironment).IsSameReferenceAs(environment);
        await Assert.That(context.Configuration).IsSameReferenceAs(configuration);
        await Assert.That(context.Options).IsSameReferenceAs(options);
        await Assert.That(context.LoggerFactory).IsSameReferenceAs(loggerFactory);
        await Assert.That(new ProbeModuleContext(null, configuration, options, loggerFactory).PluginEnvironment).IsNull();
    }

    /// <summary>
    /// 验证模块上下文的构造函数不对外公开，外部插件不能构造或派生
    /// </summary>
    /// <remarks>
    /// 插件模块只读取自己的环境与配置节，不能拿到宿主的大脑配置。
    /// </remarks>
    [Test]
    public async Task ModuleContext_PublicConstructor_DoesNotExposeOptions()
    {
        var publicConstructors = typeof(FurionModuleContext).GetConstructors(BindingFlags.Public | BindingFlags.Instance);
        await Assert.That(publicConstructors.Length).IsEqualTo(0);

        var nonPublicConstructors = typeof(FurionModuleContext).GetConstructors(BindingFlags.NonPublic | BindingFlags.Instance);
        await Assert.That(nonPublicConstructors.Length).IsEqualTo(1);
        await Assert.That(nonPublicConstructors[0].IsAssembly).IsTrue();
        await Assert.That(nonPublicConstructors[0].GetParameters().Any(static parameter => parameter.ParameterType == typeof(FurionOptions))).IsTrue();
    }

    /// <summary>
    /// 验证构建期上下文空服务集合抛出参数空异常
    /// </summary>
    [Test]
    public async Task ModuleBuilderContext_NullServices_ThrowsArgumentNullException()
    {
        var builder = WebApplication.CreateBuilder();
        var exception = (await Assert.That(() => new FurionModuleBuilderContext(null, null!, builder.Environment, builder.Logging, builder.Configuration, new FurionOptions(), NullLoggerFactory.Instance)).ThrowsExactly<ArgumentNullException>())!;

        await Assert.That(exception.ParamName).IsEqualTo("services");
    }

    /// <summary>
    /// 验证构建期上下文空环境抛出参数空异常
    /// </summary>
    [Test]
    public async Task ModuleBuilderContext_NullEnvironment_ThrowsArgumentNullException()
    {
        var builder = WebApplication.CreateBuilder();
        var exception = (await Assert.That(() => new FurionModuleBuilderContext(null, builder.Services, null!, builder.Logging, builder.Configuration, new FurionOptions(), NullLoggerFactory.Instance)).ThrowsExactly<ArgumentNullException>())!;

        await Assert.That(exception.ParamName).IsEqualTo("environment");
    }

    /// <summary>
    /// 验证构建期上下文快捷属性取自传入的原生对象
    /// </summary>
    [Test]
    public async Task ModuleBuilderContext_Shortcuts_ReadPassedValues()
    {
        var builder = WebApplication.CreateBuilder();
        var options = new FurionOptions();
        var context = new FurionModuleBuilderContext(null, builder.Services, builder.Environment, builder.Logging, builder.Configuration, options, NullLoggerFactory.Instance);

        await Assert.That(context.Services).IsSameReferenceAs(builder.Services);
        await Assert.That(context.Environment).IsSameReferenceAs(builder.Environment);
        await Assert.That(context.Logging).IsSameReferenceAs(builder.Logging);
        await Assert.That(context.Configuration).IsSameReferenceAs(builder.Configuration);
        await Assert.That(context.PluginEnvironment).IsNull();
        await Assert.That(context.Options).IsSameReferenceAs(options);

        var pluginConfiguration = new ConfigurationBuilder().Build();
        var environment = CreateEnvironment(pluginConfiguration);
        var pluginContext = new FurionModuleBuilderContext(environment, builder.Services, builder.Environment, builder.Logging, builder.Configuration, options, NullLoggerFactory.Instance);
        await Assert.That(pluginContext.Configuration).IsSameReferenceAs(builder.Configuration);
        await Assert.That(pluginContext.PluginEnvironment).IsSameReferenceAs(environment);
        await Assert.That(pluginContext.PluginEnvironment!.Configuration).IsSameReferenceAs(pluginConfiguration);
    }

    /// <summary>
    /// 验证应用期上下文空管道抛出参数空异常
    /// </summary>
    [Test]
    public async Task ModuleAppContext_NullApp_ThrowsArgumentNullException()
    {
        var exception = (await Assert.That(() => new FurionModuleAppContext(null, null!, new FurionOptions(), NullLoggerFactory.Instance)).ThrowsExactly<ArgumentNullException>())!;

        await Assert.That(exception.ParamName).IsEqualTo("pipeline");
    }

    /// <summary>
    /// 验证应用期上下文快捷属性取自原生宿主应用
    /// </summary>
    /// <remarks>
    /// 模块上下文不提供宿主生命周期属性。
    /// </remarks>
    [Test]
    public async Task ModuleAppContext_Shortcuts_ReadNativeApp()
    {
        using var app = WebApplication.CreateBuilder().Build();
        var pipeline = new FurionHostModulePipeline(app);
        var environment = CreateEnvironment();
        var context = new FurionModuleAppContext(environment, pipeline, new FurionOptions(), NullLoggerFactory.Instance);

        await Assert.That(context.App).IsSameReferenceAs(pipeline);
        await Assert.That(context.ApplicationServices).IsSameReferenceAs(app.Services);
        await Assert.That(context.Environment).IsSameReferenceAs(app.Environment);
        await Assert.That(typeof(FurionModuleAppContext).GetProperty("Lifetime")).IsNull();
        await Assert.That(context.Configuration).IsSameReferenceAs(app.Configuration);
        await Assert.That(context.PluginEnvironment).IsSameReferenceAs(environment);
        await Assert.That(context.PluginEnvironment!.PluginId).IsEqualTo("acme");

        var pluginConfiguration = new ConfigurationBuilder().Build();
        var pluginContext = new FurionModuleAppContext(CreateEnvironment(pluginConfiguration), pipeline, new FurionOptions(), NullLoggerFactory.Instance);
        await Assert.That(pluginContext.Configuration).IsSameReferenceAs(app.Configuration);
        await Assert.That(pluginContext.PluginEnvironment!.Configuration).IsSameReferenceAs(pluginConfiguration);
    }

    /// <summary>
    /// 验证模块契约两个成员都有默认实现
    /// </summary>
    [Test]
    public async Task Module_DefaultMembers_AreNoOps()
    {
        IFurionModule module = new AlphaModule();
        var builder = WebApplication.CreateBuilder();
        using var app = builder.Build();
        var serviceCountBefore = builder.Services.Count;

        await Assert.That(() => module.ConfigureBuilder(new FurionModuleBuilderContext(null, builder.Services, builder.Environment, builder.Logging, builder.Configuration, new FurionOptions(), NullLoggerFactory.Instance))).ThrowsNothing();
        await Assert.That(() => module.ConfigureApp(new FurionModuleAppContext(null, new FurionHostModulePipeline(app), new FurionOptions(), NullLoggerFactory.Instance))).ThrowsNothing();
        await Assert.That(builder.Services.Count).IsEqualTo(serviceCountBefore)
            .Because("the default module members must not register services or touch the pipeline");
    }

    /// <summary>
    /// 验证模块声明特性默认无依赖
    /// </summary>
    [Test]
    public async Task ModuleAttribute_Defaults_DeclareNoDependency()
    {
        var declaration = new FurionModuleAttribute();

        await Assert.That(declaration.After).IsNull();
        await Assert.That(declaration.Before).IsNull();
        await Assert.That(typeof(FurionModuleAttribute).GetCustomAttribute<AttributeUsageAttribute>()!.ValidOn).IsEqualTo(AttributeTargets.Class);
        await Assert.That(typeof(FurionModuleAttribute).GetCustomAttribute<AttributeUsageAttribute>()!.AllowMultiple).IsFalse();
        await Assert.That(typeof(FurionModuleAttribute).GetCustomAttribute<AttributeUsageAttribute>()!.Inherited).IsFalse();
    }

    /// <summary>
    /// 验证模块选项默认值
    /// </summary>
    [Test]
    public async Task ModuleOptions_Defaults_AreEmptyAndLogOrder()
    {
        var options = new FurionModuleOptions();

        await Assert.That(options.Assemblies).IsEmpty();
        await Assert.That(options.LogOrder).IsTrue();
        await Assert.That(typeof(FurionModuleOptions).GetProperty("Enabled")).IsNull();
    }

    /// <summary>
    /// 验证模块选项空清单抛出参数空异常
    /// </summary>
    [Test]
    public async Task ModuleOptions_NullAssemblies_ThrowArgumentNullException()
    {
        var options = new FurionModuleOptions { Assemblies = null! };

        await Assert.That(() => options.Validate()).ThrowsExactly<ArgumentNullException>();
    }

    /// <summary>
    /// 验证模块选项空程序集名与重复声明各自抛出参数异常
    /// </summary>
    [Test]
    public async Task ModuleOptions_EmptyOrDuplicateAssemblies_ThrowArgumentException()
    {
        var empty = new FurionModuleOptions { Assemblies = [" "] };
        var duplicate = new FurionModuleOptions { Assemblies = ["Acme.Modules", "acme.modules"] };

        await Assert.That((await Assert.That(() => empty.Validate()).ThrowsExactly<ArgumentException>())!.ParamName).IsEqualTo("Assemblies");
        await Assert.That((await Assert.That(() => duplicate.Validate()).ThrowsExactly<ArgumentException>())!.ParamName).IsEqualTo("Assemblies");
    }

    /// <summary>
    /// 验证大脑配置校验传播模块选项校验
    /// </summary>
    [Test]
    public async Task BrainOptions_NullModules_SetterThrows()
    {
        var missing = (await Assert.That(() => new FurionOptions { Modules = null! }).ThrowsExactly<ArgumentNullException>())!;
        var invalid = new FurionOptions { Modules = new FurionModuleOptions { Assemblies = ["Acme.Modules", "acme.modules"] } };

        await Assert.That(missing.ParamName).IsEqualTo("Modules");
        await Assert.That(() => invalid.Validate()).ThrowsExactly<ArgumentException>();
        new FurionOptions { Modules = new FurionModuleOptions { Assemblies = ["Acme.Modules"] } }.Validate();
    }

    /// <summary>
    /// 验证环异常消息给出完整链路与各节点所在程序集
    /// </summary>
    [Test]
    public async Task ModuleException_Cycle_ReportsChainAndAssemblies()
    {
        var exception = FurionModuleException.Cycle(["A", "B", "C"], ["AsmA", "AsmB", "AsmC"]);

        await Assert.That(exception.Code).IsEqualTo("module.cycle");
        await Assert.That(exception.Message).Contains("A → B → C → A");
        await Assert.That(exception.Message).Contains("A (AsmA)");
        await Assert.That(exception.Message).Contains("C (AsmC)");
    }

    /// <summary>
    /// 验证自依赖、缺失、重复与冲突四码消息
    /// </summary>
    [Test]
    public async Task ModuleException_RemainingCodes_ReportStableMessages()
    {
        var self = FurionModuleException.SelfDependency("A");
        var missing = FurionModuleException.Missing("A", "System.String", "After");
        var duplicate = FurionModuleException.Duplicate("A", ["AsmOne", "AsmTwo"]);
        var conflict = FurionModuleException.Conflict("A", "the platform gate owns this position");

        await Assert.That(self.Code).IsEqualTo("module.self_dependency");
        await Assert.That(self.Message).Contains("'A'");
        await Assert.That(missing.Code).IsEqualTo("module.missing");
        await Assert.That(missing.Message).Contains("System.String");
        await Assert.That(missing.Message).Contains("After");
        await Assert.That(duplicate.Code).IsEqualTo("module.duplicate");
        await Assert.That(duplicate.Message).Contains("AsmOne, AsmTwo");
        await Assert.That(conflict.Code).IsEqualTo("module.conflict");
        await Assert.That(conflict.Message).Contains("the platform gate owns this position");
    }

    /// <summary>
    /// 验证插件模块引用宿主模块按平台边界冲突归因
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ConflictOnHostModuleReference_DescribesPlatformBoundary(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        var descriptor = new FurionModuleDescriptor(typeof(ThrowingModule), "demo", FurionModuleSource.Plugin, null);
        var hostType = typeof(FurionModuleContractTests);
        var hostTypes = new HashSet<string>(StringComparer.Ordinal) { hostType.FullName! };

        var exception = (await Assert.That(() => FurionPluginRuntimeHost.ThrowIfHostModule(descriptor, hostType, hostTypes, "After", "demo")).ThrowsExactly<FurionModuleException>())!;

        await Assert.That(exception.Code).IsEqualTo("module.conflict");
        await Assert.That(exception.Message).Contains("platform boundary");
        await Assert.That(exception.Message).DoesNotContain("platform gate order");
    }

    /// <summary>
    /// 验证执行失败异常携带模块名、阶段与内层原因
    /// </summary>
    [Test]
    public async Task ModuleException_Failed_CarriesStageAndInnerException()
    {
        var inner = new InvalidOperationException("boom");
        var exception = FurionModuleException.Failed("A", "ConfigureBuilder", inner);
        var withoutInner = FurionModuleException.Failed("A", "ConfigureBuilder", null);

        await Assert.That(exception.Code).IsEqualTo("module.failed");
        await Assert.That(exception.Message).Contains("'A'");
        await Assert.That(exception.Message).Contains("ConfigureBuilder");
        await Assert.That(exception.InnerException).IsSameReferenceAs(inner);
        await Assert.That(withoutInner.InnerException).IsNull();
    }

    /// <summary>
    /// 验证顺序账与服务账只存字符串投影
    /// </summary>
    [Test]
    public async Task ModuleRecords_ProjectStringOnlyShape()
    {
        var step = new FurionModuleStep(1, "Ns.OrderModule", "Host", null, FurionModuleSource.Host, ["Ns.Z"], []);
        var pluginStep = new FurionModuleStep(2, step.ModuleTypeName, step.AssemblyName, "acme", FurionModuleSource.Plugin, step.AfterTypeNames, step.BeforeTypeNames);
        var registration = new FurionServiceRegistration("Ns.IService", "Ns.Service", ServiceLifetime.Singleton, FurionModuleSource.Plugin, 3, "Ns.Contracts");
        var withoutAssembly = new FurionServiceRegistration("Ns.IOther", null, ServiceLifetime.Transient, FurionModuleSource.Platform, 1);

        await Assert.That(pluginStep.Index).IsEqualTo(2);
        await Assert.That(pluginStep.PluginId).IsEqualTo("acme");
        await Assert.That(pluginStep.Source).IsEqualTo(FurionModuleSource.Plugin);
        await Assert.That(pluginStep).IsNotEqualTo(step);
        await Assert.That(registration.ServiceTypeName).IsEqualTo("Ns.IService");
        await Assert.That(registration.ImplementationTypeName).IsEqualTo("Ns.Service");
        await Assert.That(registration.ServiceAssemblyName).IsEqualTo("Ns.Contracts");
        await Assert.That(withoutAssembly.ServiceAssemblyName).IsEqualTo("");
        await Assert.That(registration.Lifetime).IsEqualTo(ServiceLifetime.Singleton);
        await Assert.That(registration.Source).IsEqualTo(FurionModuleSource.Plugin);
        await Assert.That(registration.Count).IsEqualTo(3);
        var unknownSource = (FurionModuleSource)0;
        var platformSource = (FurionModuleSource)1;
        var pluginSource = (FurionModuleSource)3;
        await Assert.That(unknownSource).IsEqualTo(FurionModuleSource.Unknown);
        await Assert.That(platformSource).IsEqualTo(FurionModuleSource.Platform);
        await Assert.That(pluginSource).IsEqualTo(FurionModuleSource.Plugin);
        await Assert.That(step.ModuleTypeName).IsEqualTo("Ns.OrderModule");
    }

    /// <summary>
    /// 测试用模块上下文
    /// </summary>
    /// <param name="pluginEnvironment">插件环境，宿主与平台模块为空</param>
    /// <param name="configuration">宿主根配置</param>
    /// <param name="options">大脑配置，插件模块传独立快照</param>
    /// <param name="loggerFactory">日志工厂</param>
    private sealed class ProbeModuleContext(
        IFurionPluginEnvironment? pluginEnvironment,
        IConfiguration configuration,
        FurionOptions options,
        ILoggerFactory loggerFactory)
        : FurionModuleContext(pluginEnvironment, configuration, options, loggerFactory);

    /// <summary>
    /// 创建测试用插件环境
    /// </summary>
    /// <param name="configuration">插件配置节，默认空配置</param>
    /// <returns>插件环境</returns>
    private static FurionPluginEnvironment CreateEnvironment(IConfiguration? configuration = null) =>
        new("acme", AppContext.BaseDirectory, Path.Combine(AppContext.BaseDirectory, "data"), configuration ?? new ConfigurationBuilder().Build());
}
