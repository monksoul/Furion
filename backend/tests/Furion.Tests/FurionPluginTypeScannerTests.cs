// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Loading;
using Furion.Plugins.Registry;
using Furion.Plugins.Registry.Events;
using Furion.Plugins.Runtime;
using Furion.Plugins.Scanning;
using Furion.Web.Authentication;

namespace Furion.Tests;

/// <summary>
/// 插件类型扫描能力测试
/// </summary>
/// <remarks>
/// 验证按契约接口和标注特性两种方式找出插件类型。
/// 覆盖开放泛型、抽象类型跳过、引用缺失程序集降级与参数校验。
/// </remarks>
public sealed class FurionPluginTypeScannerTests
{
    /// <summary>
    /// 验证已激活插件清单只含信息记录
    /// </summary>
    /// <remarks>
    /// 清单元素只带插件标识、版本与程序集简名，拿不到程序集句柄。
    /// </remarks>
    [Test]
    public async Task GetActivePluginAssemblies_ReturnsInfoOnly()
    {
        var info = new FurionActivePluginInfo("consumer", "1.0.0", "Furion.Tests");
        var host = new FakePluginHost { Info = [info] };
        var discovery = new FurionPluginTypeScanner(host, new FurionDiscoveryHub());

        var active = discovery.GetActivePluginAssemblies();

        await Assert.That((await Assert.That(active).HasSingleItem())!).IsEqualTo(info);
        await Assert.That(active[0].PluginId).IsEqualTo("consumer");
        await Assert.That(active[0].Version).IsEqualTo("1.0.0");
        await Assert.That(active[0].AssemblyName).IsEqualTo("Furion.Tests");

        var properties = typeof(FurionActivePluginInfo).GetProperties();
        await Assert.That(properties.All(static property => property.PropertyType == typeof(string))).IsTrue();
        await Assert.That(properties.Any(static property => property.PropertyType == typeof(Assembly))).IsFalse();
    }

    /// <summary>
    /// 验证具体契约发现与抽象类型跳过
    /// </summary>
    [Test]
    public async Task DiscoverTypes_ConcreteContract_FindsImplementors()
    {
        var discovery = await CreateDiscoveryAsync("consumer");

        var types = discovery.ScanTypes(new FurionPluginTypeScanRequest("consumer", typeof(IDiscoveryContract)));

        await Assert.That(types).Contains(typeof(DiscoveryContractImpl).FullName!);
        await Assert.That(types).DoesNotContain(typeof(AbstractDiscoveryContractImpl).FullName!);
    }

    /// <summary>
    /// 验证开放泛型契约发现
    /// </summary>
    [Test]
    public async Task DiscoverTypes_OpenGenericContract_FindsHandlers()
    {
        var discovery = await CreateDiscoveryAsync("consumer");

        var types = discovery.ScanTypes(new FurionPluginTypeScanRequest("consumer", typeof(IFurionEventHandler<>)));

        await Assert.That(types).Contains(typeof(DiscoveryEventHandler).FullName!);
    }

    /// <summary>
    /// 验证未装载插件返回空清单
    /// </summary>
    [Test]
    public async Task DiscoverTypes_UnknownPlugin_ReturnsEmpty()
    {
        var discovery = await CreateDiscoveryAsync("consumer");

        await Assert.That(discovery.ScanTypes(new FurionPluginTypeScanRequest("missing", typeof(IDiscoveryContract)))).IsEmpty();
    }

    /// <summary>
    /// 验证类型发现参数校验
    /// </summary>
    [Test]
    public async Task DiscoverTypes_InvalidArguments_Throw()
    {
        var discovery = await CreateDiscoveryAsync("consumer");

        var exception = (await Assert.That(() => discovery.ScanTypes(null!)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("request");
        var exception2 = (await Assert.That(() => discovery.ScanTypes(new FurionPluginTypeScanRequest(" ", typeof(IDiscoveryContract)))).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception2.ParamName).IsEqualTo("request.PluginId");
        var exception3 = (await Assert.That(() => discovery.ScanTypes(new FurionPluginTypeScanRequest("consumer", null!))).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception3.ParamName).IsEqualTo("request.ContractType");
    }

    /// <summary>
    /// 验证特性发现与多实例、抽象跳过
    /// </summary>
    [Test]
    public async Task DiscoverAttributedTypes_FindsMarkedTypes()
    {
        var discovery = await CreateDiscoveryAsync("consumer");

        var found = discovery.ScanAttributedTypes(new FurionPluginAttributeScanRequest("consumer", typeof(DiscoveryMarkerAttribute)));

        await Assert.That(found).Count().IsEqualTo(3);
        await Assert.That(found).Contains(item => item.TypeFullName == typeof(SingleMarkedType).FullName);
        await Assert.That(found.Count(item => item.TypeFullName == typeof(MultiMarkedType).FullName)).IsEqualTo(2);
        await Assert.That(found).DoesNotContain(item => item.TypeFullName == typeof(AbstractMarkedType).FullName);
    }

    /// <summary>
    /// 验证特性发现结果带构造参数与命名参数载荷
    /// </summary>
    /// <remarks>
    /// 类型自身与声明方法上的特性都产出结果，载荷只含字符串数据。
    /// </remarks>
    [Test]
    public async Task DiscoverAttributedTypes_ReturnsAttributeData()
    {
        var discovery = await CreateDiscoveryAsync("consumer");

        var found = discovery.ScanAttributedTypes(new FurionPluginAttributeScanRequest("consumer", typeof(PayloadMarkerAttribute)));

        await Assert.That(found).Count().IsEqualTo(2);
        var typeLevel = (await Assert.That(found).HasSingleItem(item => item.AttributeData.Contains("\"name\":\"type-level\"", StringComparison.Ordinal)))!;
        await Assert.That(typeLevel.TypeFullName).IsEqualTo(typeof(PayloadMarkedType).FullName);
        await Assert.That(typeLevel.AttributeTypeName).IsEqualTo(typeof(PayloadMarkerAttribute).FullName);
        await Assert.That(typeLevel.AttributeData).IsEqualTo("""{"Note":"type note","name":"type-level","weight":"3"}""");
        var methodLevel = (await Assert.That(found).HasSingleItem(item => item.AttributeData.Contains("\"name\":\"method-level\"", StringComparison.Ordinal)))!;
        await Assert.That(methodLevel.TypeFullName).IsEqualTo(typeof(PayloadMarkedType).FullName);
        await Assert.That(methodLevel.AttributeData).IsEqualTo("""{"name":"method-level","weight":"7"}""");
    }

    /// <summary>
    /// 验证权限声明特性的载荷带权限短码键
    /// </summary>
    /// <remarks>
    /// 身份插件的权限目录按 permission 键读取，大脑下发的载荷必须保留这个键。
    /// </remarks>
    [Test]
    public async Task DiscoverAttributedTypes_PermissionAttributePayload_CarriesPermissionKey()
    {
        var discovery = await CreateDiscoveryAsync("consumer");

        var found = discovery.ScanAttributedTypes(new FurionPluginAttributeScanRequest("consumer", typeof(FurionPermissionAttribute)));

        var read = (await Assert.That(found).HasSingleItem(item => item.AttributeData.Contains("\"permission\":\"probe.read\"", StringComparison.Ordinal)))!;
        await Assert.That(read.AttributeTypeName).IsEqualTo(typeof(FurionPermissionAttribute).FullName);
        var invoke = (await Assert.That(found).HasSingleItem(item => item.AttributeData.Contains("\"permission\":\"probe.invoke\"", StringComparison.Ordinal)))!;
        await Assert.That(invoke.TypeFullName).Contains("FurionSignalRHubHardeningTests");
    }

    /// <summary>
    /// 验证非特性类型拒绝
    /// </summary>
    [Test]
    public async Task DiscoverAttributedTypes_NonAttributeType_Throws()
    {
        var discovery = await CreateDiscoveryAsync("consumer");

        var exception = (await Assert.That(() => discovery.ScanAttributedTypes(new FurionPluginAttributeScanRequest("consumer", typeof(string)))).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("request");
    }

    /// <summary>
    /// 验证未装载插件返回空清单
    /// </summary>
    [Test]
    public async Task DiscoverAttributedTypes_UnknownPlugin_ReturnsEmpty()
    {
        var discovery = await CreateDiscoveryAsync("consumer");

        await Assert.That(discovery.ScanAttributedTypes(new FurionPluginAttributeScanRequest("missing", typeof(DiscoveryMarkerAttribute)))).IsEmpty();
    }

    /// <summary>
    /// 验证特性发现参数校验
    /// </summary>
    [Test]
    public async Task DiscoverAttributedTypes_InvalidArguments_Throw()
    {
        var discovery = await CreateDiscoveryAsync("consumer");

        var exception = (await Assert.That(() => discovery.ScanAttributedTypes(null!)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("request");
        var exception2 = (await Assert.That(() => discovery.ScanAttributedTypes(new FurionPluginAttributeScanRequest(" ", typeof(DiscoveryMarkerAttribute)))).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception2.ParamName).IsEqualTo("request.PluginId");
        var exception3 = (await Assert.That(() => discovery.ScanAttributedTypes(new FurionPluginAttributeScanRequest("consumer", null!))).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception3.ParamName).IsEqualTo("request.AttributeType");
    }

    /// <summary>
    /// 验证引用缺失程序集按已装载类型降级发现
    /// </summary>
    [Test]
    public async Task Discover_PartiallyLoadableAssembly_KeepsLoadedTypes()
    {
        var host = new FakePluginHost();
        var assembly = await CreatePartiallyLoadableAssembly();
        host.Assemblies["consumer"] = assembly;
        var hub = new FurionDiscoveryHub();
        await hub.RegisterSourceAsync(FurionDiscoverySource.FromPluginAssembly("consumer", assembly));
        var discovery = new FurionPluginTypeScanner(host, hub);

        var types = discovery.ScanTypes(new FurionPluginTypeScanRequest("consumer", typeof(IDisposable)));
        var attributed = discovery.ScanAttributedTypes(new FurionPluginAttributeScanRequest("consumer", typeof(ObsoleteAttribute)));

        await Assert.That(types).Contains(static type => type.EndsWith("DiscoveryLoadedType", StringComparison.Ordinal));
        await Assert.That(types).DoesNotContain(static type => type.EndsWith("DiscoveryBrokenType", StringComparison.Ordinal));
        await Assert.That((await Assert.That(attributed).HasSingleItem())!.TypeFullName).EndsWith("DiscoveryLoadedType");
    }

    /// <summary>
    /// 创建引用缺失依赖的程序集
    /// </summary>
    /// <remarks>
    /// 依赖程序集只参与编译不参与装载。
    /// 装载期父类型解析失败即产出 ReflectionTypeLoadException。
    /// </remarks>
    /// <returns>部分类型可装载的程序集</returns>
    private static async Task<Assembly> CreatePartiallyLoadableAssembly()
    {
        var dependencyDirectory = TestHelpers.CreateTempDirectory();
        var pluginDirectory = TestHelpers.CreateTempDirectory();
        var isolatedDirectory = TestHelpers.CreateTempDirectory();
        File.WriteAllText(Path.Combine(dependencyDirectory, "dependency.cs"), "public class DiscoveryDependencyBase { }");
        var dependency = FurionTestPluginCompiler.Compile(dependencyDirectory, "discoverydependency", ["dependency.cs"]);
        File.Copy(Path.Combine(dependencyDirectory, dependency), Path.Combine(pluginDirectory, dependency));
        File.WriteAllText(Path.Combine(pluginDirectory, "plugin.cs"), PartiallyLoadableSource);
        var entry = FurionTestPluginCompiler.Compile(pluginDirectory, "discoveryplugin", ["plugin.cs"]);
        var entryPath = Path.Combine(isolatedDirectory, entry);
        File.Copy(Path.Combine(pluginDirectory, entry), entryPath);

        var assembly = new FurionPluginLoadContext("test-plugin", entryPath).LoadFromAssemblyPath(entryPath);

        await Assert.That(() => assembly.GetTypes()).ThrowsExactly<ReflectionTypeLoadException>();
        return assembly;
    }

    /// <summary>
    /// 引用缺失依赖的插件源码
    /// </summary>
    private const string PartiallyLoadableSource = """
        [System.Obsolete("loaded")]
        public sealed class DiscoveryLoadedType : System.IDisposable
        {
            public void Dispose()
            {
            }
        }

        public sealed class DiscoveryBrokenType : DiscoveryDependencyBase;
        """;

    /// <summary>
    /// 创建指向测试程序集的发现能力
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <returns>发现能力</returns>
    private static async Task<FurionPluginTypeScanner> CreateDiscoveryAsync(string pluginId)
    {
        var host = new FakePluginHost();
        var assembly = typeof(FurionPluginTypeScannerTests).Assembly;
        host.Assemblies[pluginId] = assembly;
        var hub = new FurionDiscoveryHub();
        await hub.RegisterSourceAsync(FurionDiscoverySource.FromPluginAssembly(pluginId, assembly));
        return new FurionPluginTypeScanner(host, hub);
    }

    /// <summary>
    /// 类型扫描用的空契约接口
    /// </summary>
    /// <remarks>
    /// 契约指插件与大脑之间约定的接口。
    /// 扫描器按这个接口找出所有实现它的插件类型。
    /// </remarks>
    private interface IDiscoveryContract;

    /// <summary>
    /// 契约的具体实现类
    /// </summary>
    /// <remarks>
    /// 非抽象实现，扫描后应被命中。
    /// </remarks>
    private sealed class DiscoveryContractImpl : IDiscoveryContract;

    /// <summary>
    /// 契约的抽象实现类
    /// </summary>
    /// <remarks>
    /// 抽象类不能直接实例化，扫描后应被跳过。
    /// </remarks>
    private abstract class AbstractDiscoveryContractImpl : IDiscoveryContract;

    /// <summary>
    /// 插件安装事件的空处理器
    /// </summary>
    /// <remarks>
    /// 实现事件处理器的开放泛型接口。
    /// HandleAsync 直接返回已完成任务。
    /// 断言开放泛型契约按事件类型命中处理器。
    /// </remarks>
    private sealed class DiscoveryEventHandler : IFurionEventHandler<FurionPluginInstalledEvent>
    {
        /// <inheritdoc />
        public Task HandleAsync(FurionEventHandlerContext<FurionPluginInstalledEvent> context, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    /// <summary>
    /// 类型扫描用的标记特性
    /// </summary>
    /// <remarks>
    /// 特性是可以贴在类上的标注。
    /// 允许同一类贴多个，继承不生效。
    /// </remarks>
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = true, Inherited = false)]
    private sealed class DiscoveryMarkerAttribute : Attribute;

    /// <summary>
    /// 贴了一次标记特性的类
    /// </summary>
    /// <remarks>
    /// 特性扫描后应命中一次。
    /// </remarks>
    [DiscoveryMarker]
    private sealed class SingleMarkedType;

    /// <summary>
    /// 贴了两次标记特性的类
    /// </summary>
    /// <remarks>
    /// 特性允许多贴，扫描后应命中两次。
    /// </remarks>
    [DiscoveryMarker]
    [DiscoveryMarker]
    private sealed class MultiMarkedType;

    /// <summary>
    /// 贴了标记特性的抽象类
    /// </summary>
    /// <remarks>
    /// 抽象类不能直接实例化，扫描后应被跳过。
    /// </remarks>
    [DiscoveryMarker]
    private abstract class AbstractMarkedType;

    /// <summary>
    /// 带构造参数与命名参数的标记特性
    /// </summary>
    /// <remarks>
    /// 构造参数用于验证位置载荷，命名参数用于验证成员名载荷。
    /// </remarks>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false, Inherited = false)]
    private sealed class PayloadMarkerAttribute : Attribute
    {
        /// <summary>
        /// 初始化标记特性
        /// </summary>
        /// <param name="name">标记名称</param>
        /// <param name="weight">标记权重</param>
        public PayloadMarkerAttribute(string name, int weight = 0)
        {
            Name = name;
            Weight = weight;
        }

        /// <summary>
        /// 标记名称
        /// </summary>
        public string Name { get; }

        /// <summary>
        /// 标记权重
        /// </summary>
        public int Weight { get; }

        /// <summary>
        /// 命名参数说明
        /// </summary>
        public string? Note { get; init; }
    }

    /// <summary>
    /// 同时带类型级与方法级标记特性的类
    /// </summary>
    /// <remarks>
    /// 类型级特性命中的是类自身，方法级特性命中的仍是声明类。
    /// </remarks>
    [PayloadMarker("type-level", 3, Note = "type note")]
    private sealed class PayloadMarkedType
    {
        /// <summary>
        /// 带方法级标记特性的方法
        /// </summary>
        [PayloadMarker("method-level", 7)]
        public void MarkedMethod()
        {
        }
    }

    /// <summary>
    /// 内存版假插件宿主
    /// </summary>
    /// <remarks>
    /// 宿主是装载并运行插件的进程。
    /// 用字典代替真实程序集清单。
    /// 按插件标识返回预设程序集，激活与停用方法一律抛出 NotSupportedException。
    /// </remarks>
    private sealed class FakePluginHost : IFurionPluginHost
    {
        /// <summary>
        /// 插件程序集映射
        /// </summary>
        public Dictionary<string, Assembly> Assemblies { get; } = [];

        /// <summary>
        /// 已激活插件信息清单
        /// </summary>
        public IReadOnlyList<FurionActivePluginInfo> Info { get; set; } = [];

        /// <inheritdoc />
        public Assembly? GetAssembly(string pluginId) => Assemblies.TryGetValue(pluginId, out var assembly) ? assembly : null;

        /// <inheritdoc />
        public IReadOnlyList<FurionActivePluginInfo> GetAssemblies() => Info;

        /// <inheritdoc />
        public Task ActivateAsync(FurionPluginRecord record, CancellationToken cancellationToken) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task ActivateDeveloperAsync(FurionPluginRecord record, CancellationToken cancellationToken) => throw new NotSupportedException();

        /// <inheritdoc />
        public Task DeactivateAsync(FurionPluginRecord record, FurionDiscoveryRetireReason reason = FurionDiscoveryRetireReason.Disabled, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        /// <inheritdoc />
        public object? GetPlugin(string pluginId) => throw new NotSupportedException();

        /// <inheritdoc />
        public bool IsQuarantined(string pluginId) => false;

        /// <inheritdoc />
        public FurionPluginActivationFailure? ConsumeActivationAttempt(string pluginId) => null;

    }
}
