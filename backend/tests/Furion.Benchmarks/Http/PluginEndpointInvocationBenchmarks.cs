// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using BenchmarkDotNet.Attributes;
using Furion.Watchdog;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;

namespace Furion.Benchmarks.Http;

/// <summary>
/// 插件 HTTP 端点限时守卫基准
/// </summary>
/// <remarks>
/// 处理器立即完成，只测守卫自身的登记、限时等待与收尾开销。
/// 只在跑基准时使用，不参与产品运行。
/// </remarks>
[MemoryDiagnoser]
public class PluginEndpointInvocationBenchmarks
{
    /// <summary>
    /// 守卫限时，5 秒，测时不会超时
    /// </summary>
    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(5);

    /// <summary>
    /// 基准用插件标识
    /// </summary>
    private const string PluginId = "acme-bench-plugin";

    /// <summary>
    /// 限时内立即完成的处理器
    /// </summary>
    private static readonly Func<Task> s_handler = static () => Task.CompletedTask;

    /// <summary>
    /// 复用的宿主上下文替身
    /// </summary>
    private DefaultHttpContext _context = default!;

    /// <summary>
    /// 基准开始前创建宿主上下文替身
    /// </summary>
    [GlobalSetup]
    public void Setup()
    {
        _context = new DefaultHttpContext();
        _context.Response.Body = Stream.Null;
    }

    /// <summary>
    /// 守卫一次立即完成的端点处理
    /// </summary>
    /// <returns>限时内完成返回真</returns>
    [Benchmark]
    public Task<bool> GuardFastHandler()
        => FurionPluginWatchdog.GuardHttpRequestAsync(_context, s_handler, s_timeout, PluginId, NullLogger.Instance, TimeProvider.System);
}
