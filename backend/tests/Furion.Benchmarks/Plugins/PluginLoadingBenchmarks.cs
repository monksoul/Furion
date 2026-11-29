// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using BenchmarkDotNet.Attributes;
using Furion.Plugins.Loading;

namespace Furion.Benchmarks.Plugins;

/// <summary>
/// 插件装载基准，测把插件程序集装进装载上下文再卸载要多久
/// </summary>
/// <remarks>
/// 装载上下文是可回收程序集加载上下文，简称 ALC，是 .NET 装插件 dll 的独立容器。
/// 一个插件一个容器，卸载插件时整容器一起释放内存。
/// 程序集取自基准输出目录里的测试插件，缺文件直接报错。
/// 本基准只做装载与卸载，不执行插件的业务方法。
/// 只在跑基准时使用，不参与产品运行。
/// </remarks>
[MemoryDiagnoser]
public class PluginLoadingBenchmarks
{
    /// <summary>
    /// 插件入口程序集路径
    /// </summary>
    private string _entryPath = string.Empty;

    /// <summary>
    /// 基准开始前定位测试插件程序集
    /// </summary>
    /// <exception cref="FileNotFoundException">测试插件程序集不在基准输出目录时抛出</exception>
    [GlobalSetup]
    public void Setup()
    {
        var candidate = Path.Combine(AppContext.BaseDirectory, "Furion.TestPlugin.dll");
        if (!File.Exists(candidate))
        {
            throw new FileNotFoundException("The plugin fixture assembly is required for the loading benchmark.", candidate);
        }

        _entryPath = candidate;
    }

    /// <summary>
    /// 装载一次程序集并卸载装载上下文
    /// </summary>
    [Benchmark(Baseline = true)]
    public void LoadAndUnload()
    {
        var context = new FurionPluginLoadContext("acme-bench-plugin", _entryPath);
        try
        {
            _ = context.LoadFromAssemblyPath(_entryPath);
        }
        finally
        {
            context.Unload();
        }
    }
}
