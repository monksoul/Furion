// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using BenchmarkDotNet.Attributes;
using Microsoft.Extensions.DependencyInjection;

namespace Furion.Benchmarks.DependencyInjection;

/// <summary>
/// 依赖注入基准，测新建作用域并从容器解析服务要多久、分配多少内存
/// </summary>
/// <remarks>
/// 依赖注入指对象不自己创建依赖，改由容器按注册关系装配。
/// 作用域指一次容器切片，同一个作用域内复用同一个实例。
/// 单例指整个进程只有一个实例，瞬态指每次解析都新建实例。
/// 基准只用几个只做字符串拼接的假服务。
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
    /// 建立含单例、作用域与瞬态服务的容器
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
    }

    /// <summary>
    /// 新建作用域并解析一个依赖作用域与瞬态服务的对象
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
    /// 基准结束后释放根容器
    /// </summary>
    [GlobalCleanup]
    public void Cleanup() => (_root as IDisposable)?.Dispose();

    /// <summary>
    /// 单例假问候服务，每次返回固定问候语
    /// </summary>
    /// <remarks>
    /// 单例指整个进程只创建一次实例，谁解析都拿到同一个对象。
    /// 作为直接从根容器解析的基线，对比新建作用域再解析的额外开销。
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
    /// 作用域假时间戳服务，记录所在作用域创建的时刻
    /// </summary>
    /// <remarks>
    /// 作用域指一次容器切片，同一个作用域内复用同一个实例。
    /// CreatedTicks 记下作用域创建时刻的毫秒计数，每次新建作用域都会刷新。
    /// </remarks>
    private sealed class ScopedTimestamp
    {
        /// <summary>
        /// 作用域创建时刻的毫秒计数
        /// </summary>
        public long CreatedTicks { get; } = Environment.TickCount64;
    }

    /// <summary>
    /// 瞬态假后缀服务，每次被解析都新建一个实例
    /// </summary>
    /// <remarks>
    /// 瞬态指每次向容器索要时都新建一个实例，不被复用。
    /// 固定返回后缀 furion，让解析链路多一层依赖。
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
    /// 作用域假问候服务，把时间戳与后缀拼成一句话
    /// </summary>
    /// <remarks>
    /// 构造时由容器注入一个时间戳和一个后缀，Greet 把两者拼成一句话。
    /// 测的是从新建作用域到解析出本对象并跑一次问候的总开销。
    /// </remarks>
    /// <param name="timestamp">作用域时间戳服务</param>
    /// <param name="suffix">瞬态后缀服务</param>
    private sealed class ScopedGreeter(ScopedTimestamp timestamp, TransientSuffix suffix)
    {
        /// <summary>
        /// 组合依赖输出问候语
        /// </summary>
        /// <returns>问候语</returns>
        public string Greet() => $"{timestamp.CreatedTicks}-{suffix.Suffix()}";
    }
}
