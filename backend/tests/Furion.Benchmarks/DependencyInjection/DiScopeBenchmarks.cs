// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using BenchmarkDotNet.Attributes;
using Furion.Benchmarks.Runtime;
using Furion.Plugins.Scope;
using Microsoft.Extensions.DependencyInjection;

namespace Furion.Benchmarks.DependencyInjection;

/// <summary>
/// 依赖注入作用域解析基准
/// </summary>
/// <remarks>
/// 依赖注入指对象不自己创建依赖，改由容器按注册关系装配。
/// 作用域指一次容器切片，同一个作用域内复用同一个实例。
/// 只在跑基准时使用，不参与产品运行。
/// </remarks>
[MemoryDiagnoser]
public class DiScopeBenchmarks
{
    /// <summary>
    /// 根服务提供器，作用域由它创建
    /// </summary>
    private IServiceProvider _root = default!;

    /// <summary>
    /// 插件动态服务注册表
    /// </summary>
    private FurionDynamicServiceRegistry _furion = default!;

    /// <summary>
    /// 建立含单例、作用域与瞬态服务的容器，同时准备 Furion 插件容器
    /// </summary>
    [GlobalSetup]
    public void Setup()
    {
        var services = new ServiceCollection();
        services.AddSingleton<SingletonGreeter>();
        services.AddScoped<ScopedTimestamp>();
        services.AddScoped<ScopedGreeter>();
        services.AddTransient<TransientSuffix>();
        _root = services.BuildServiceProvider();

        _furion = new FurionDynamicServiceRegistry(_root);
        _furion.Register("bench-plugin", ServiceDescriptor.Singleton<IBenchScopeMarker, BenchScopeMarker>());
        _ = _furion.GetPluginProvider("bench-plugin");
    }

    /// <summary>
    /// 新建作用域并解析问候服务
    /// </summary>
    /// <returns>拼接出的问候语</returns>
    [Benchmark]
    public string CreateScopeAndResolve()
    {
        using var scope = _root.CreateScope();
        var greeter = scope.ServiceProvider.GetRequiredService<ScopedGreeter>();
        return greeter.Greet();
    }

    /// <summary>
    /// 在根容器直接解析单例，作为基线
    /// </summary>
    /// <returns>拼接出的问候语</returns>
    [Benchmark(Baseline = true)]
    public string ResolveSingletonOnly() => _root.GetRequiredService<SingletonGreeter>().Greet();

    /// <summary>
    /// 从 Furion 插件容器解析已登记服务
    /// </summary>
    /// <returns>服务实例</returns>
    [Benchmark]
    public object? ResolveFurionPluginService() => _furion.GetPluginService("bench-plugin", typeof(IBenchScopeMarker));

    /// <summary>
    /// 基准结束后释放根容器
    /// </summary>
    [GlobalCleanup]
    public void Cleanup()
    {
        _furion.RemovePlugin("bench-plugin");
        (_root as IDisposable)?.Dispose();
    }

    /// <summary>
    /// 单例假问候服务，每次返回固定问候语
    /// </summary>
    /// <remarks>
    /// 单例指整个容器只创建一次实例。
    /// </remarks>
    private sealed class SingletonGreeter
    {
        /// <summary>
        /// 返回固定问候语
        /// </summary>
        /// <returns>问候语</returns>
        public string Greet() => "hello";
    }

    /// <summary>
    /// 作用域时间戳假服务，记录作用域创建时刻
    /// </summary>
    private sealed class ScopedTimestamp
    {
        /// <summary>
        /// 作用域创建时刻的毫秒计数
        /// </summary>
        public long CreatedTicks { get; } = Environment.TickCount64;
    }

    /// <summary>
    /// 瞬态后缀假服务
    /// </summary>
    /// <remarks>
    /// 瞬态指每次向容器索要时都新建一个实例。
    /// </remarks>
    private sealed class TransientSuffix
    {
        /// <summary>
        /// 返回固定后缀
        /// </summary>
        /// <returns>后缀文本</returns>
        public string Suffix() => "furion";
    }

    /// <summary>
    /// 作用域问候假服务，拼接时间戳与后缀
    /// </summary>
    /// <param name="timestamp">作用域时间戳服务</param>
    /// <param name="suffix">瞬态后缀服务</param>
    private sealed class ScopedGreeter(ScopedTimestamp timestamp, TransientSuffix suffix)
    {
        /// <summary>
        /// 拼接时间戳与后缀输出问候语
        /// </summary>
        /// <returns>问候语</returns>
        public string Greet() => $"{timestamp.CreatedTicks}-{suffix.Suffix()}";
    }
}
