// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using BenchmarkDotNet.Attributes;
using Furion.Plugins.Scope;
using Microsoft.Extensions.DependencyInjection;

namespace Furion.Benchmarks.Runtime;

/// <summary>
/// 动态服务按类型重复登记基准
/// </summary>
/// <remarks>
/// 同类型多次登记不应随登记数平方增长。
/// 只在跑基准时使用，不参与产品运行。
/// </remarks>
[MemoryDiagnoser]
public class PluginScopeRegistrationBenchmarks
{
    /// <summary>
    /// 同类型登记次数，取值 1000 或 10000
    /// </summary>
    [Params(1000, 10000)]
    public int RegistrationCount { get; set; }

    /// <summary>
    /// 基准用插件标识
    /// </summary>
    private const string PluginId = "bench-scope";

    /// <summary>
    /// 被测动态服务注册表
    /// </summary>
    private FurionDynamicServiceRegistry _registry = default!;

    /// <summary>
    /// 基准开始前创建注册表
    /// </summary>
    [GlobalSetup]
    public void Setup() => _registry = new FurionDynamicServiceRegistry(new ServiceCollection().BuildServiceProvider());

    /// <summary>
    /// 每次迭代重建注册表，登记数不跨迭代累计
    /// </summary>
    [IterationSetup(Target = nameof(RegisterSameServiceType))]
    public void ResetRegistry()
    {
        _registry = new FurionDynamicServiceRegistry(new ServiceCollection().BuildServiceProvider());
        GC.Collect();
        GC.WaitForPendingFinalizers();
    }

    /// <summary>
    /// 按登记次数重复登记同一服务类型
    /// </summary>
    /// <returns>归属插件数量</returns>
    [Benchmark]
    public int RegisterSameServiceType()
    {
        for (var index = 0; index < RegistrationCount; index++)
        {
            _registry.Register(PluginId, ServiceDescriptor.Singleton<IBenchScopeMarker, BenchScopeMarker>());
        }

        return _registry.GetOwners(typeof(IBenchScopeMarker))?.Length ?? 0;
    }

    /// <summary>
    /// 基准结束后移除登记
    /// </summary>
    [GlobalCleanup]
    public void Cleanup() => _registry.RemovePlugin(PluginId);
}

/// <summary>
/// 动态服务解析基准
/// </summary>
/// <remarks>
/// 登记完成后解析一次已登记服务。
/// 只在跑基准时使用，不参与产品运行。
/// </remarks>
[MemoryDiagnoser]
public class PluginScopeResolveBenchmarks
{
    /// <summary>
    /// 登记数，取值 1000 或 10000
    /// </summary>
    [Params(1000, 10000)]
    public int RegistrationCount { get; set; }

    /// <summary>
    /// 基准用插件标识
    /// </summary>
    private const string PluginId = "bench-scope";

    /// <summary>
    /// 被测动态服务注册表
    /// </summary>
    private FurionDynamicServiceRegistry _registry = default!;

    /// <summary>
    /// 基准开始前登记并预热解析
    /// </summary>
    [GlobalSetup]
    public void Setup()
    {
        _registry = new FurionDynamicServiceRegistry(new ServiceCollection().BuildServiceProvider());
        for (var index = 0; index < RegistrationCount; index++)
        {
            _registry.Register(PluginId, ServiceDescriptor.Singleton<IBenchScopeMarker, BenchScopeMarker>());
        }

        _ = _registry.GetService(typeof(IBenchScopeMarker));
    }

    /// <summary>
    /// 解析已登记的服务
    /// </summary>
    /// <returns>服务实例</returns>
    [Benchmark(Baseline = true)]
    public object? ResolveRegisteredService() => _registry.GetService(typeof(IBenchScopeMarker));

    /// <summary>
    /// 基准结束后移除登记
    /// </summary>
    [GlobalCleanup]
    public void Cleanup() => _registry.RemovePlugin(PluginId);
}

/// <summary>
/// 基准用服务契约
/// </summary>
public interface IBenchScopeMarker;

/// <summary>
/// 基准用服务实现
/// </summary>
public sealed class BenchScopeMarker : IBenchScopeMarker;
