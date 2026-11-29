// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Tests.BackgroundFixtures;
using System.Runtime.CompilerServices;

namespace Furion.Tests;

/// <summary>
/// 万级后台任务规模测试
/// </summary>
/// <remarks>
/// 一个模块注册一万个后台服务，验证启动与停止都限时完成、停止令牌全部取消、卸载后不残留。
/// 规模与构建配置挂钩，Release 跑一万，Debug 跑一千，行为断言两种配置都执行。
/// 绝对耗时断言只在 Release 判定，Debug 只打印实际耗时。
/// </remarks>
[Category(FurionTestCategories.Scale)]
public sealed class FurionBackgroundScaleTests
{
    /// <summary>
    /// 后台服务注册规模，缺省一万，可用环境变量 FURION_SCALE_BACKGROUND 覆盖
    /// </summary>
    /// <remarks>
    /// Debug 构建用缩小档，行为断言照跑，只是规模更小。
    /// </remarks>
    private static readonly int s_scale = TestHelpers.ScaleSize(ResolveScale(), 1_000);

    /// <summary>
    /// 单个后台服务夹具程序集简单名
    /// </summary>
    private static readonly string s_fixtureAssembly = typeof(BackgroundScaleModule).Assembly.GetName().Name!;

    /// <summary>
    /// 启动与停止的耗时上限
    /// </summary>
    private static readonly TimeSpan s_phaseCeiling = TimeSpan.FromSeconds(30);

    /// <summary>
    /// 整个用例的总时长上限
    /// </summary>
    private static readonly TimeSpan s_totalCeiling = TimeSpan.FromMinutes(5);

    /// <summary>
    /// 一万个后台服务都能启动并在停止时全部取消令牌且不残留
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>完成断言的任务</returns>
    [Test]
    [Timeout(FurionTestTimeouts.Scale)]
    public async Task TenThousandBackgroundServices_StartAndStopWithinBounds_NoResidue(CancellationToken cancellationToken)
    {
        await RunWithinTotalBudgetAsync(static async cancellationToken =>
        {
            BackgroundScaleTracker.Reset();
            await RunScaleHostAsync(cancellationToken);
            await AssertNoResidueAsync();
        });
    }

    /// <summary>
    /// 启动承载一万个后台服务的宿主并断言启停边界
    /// </summary>
    /// <remarks>
    /// 必须单独成方法且不内联，宿主与后台服务实例在这个方法返回后离开强引用，残留断言随后才判定。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>完成启停断言的任务</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task RunScaleHostAsync(CancellationToken cancellationToken)
    {
        var builder = WebApplication.CreateBuilder(["--urls", "http://127.0.0.1:0", "--" + BackgroundFixtureKeys.Scale + "=" + s_scale]);
        builder.AddFurion(options =>
        {
            options.Modules.Assemblies = [s_fixtureAssembly];
            options.Modules.LogOrderEnabled = false;
        });

        var app = builder.Build();
        var started = Stopwatch.StartNew();
        await app.StartBoundedAsync(cancellationToken: cancellationToken);
        started.Stop();

        try
        {
            await Assert.That(BackgroundScaleTracker.Failure).IsNull();
            await Assert.That(BackgroundScaleTracker.Started).IsEqualTo(s_scale);
            TestHelpers.AssertWithinTimingBudget(started.Elapsed, s_phaseCeiling, s_scale + " background services start");

            var services = app.Services.GetServices<IHostedService>().OfType<ScaleBackgroundService>().ToArray();
            await Assert.That(services).Count().IsEqualTo(s_scale);
            await Task.WhenAll(services.Select(static service => service.Started)).WaitAsync(s_phaseCeiling, cancellationToken);

            var stopped = Stopwatch.StartNew();
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
            stopped.Stop();

            await Assert.That(BackgroundScaleTracker.Stopped).IsEqualTo(s_scale);
            TestHelpers.AssertWithinTimingBudget(stopped.Elapsed, s_phaseCeiling, s_scale + " background services stop");
            await Assert.That(services).All(service => service.StoppingToken.IsCancellationRequested);
        }
        finally
        {
            await app.DisposeAsync();
        }
    }

    /// <summary>
    /// 断言宿主释放后不再持有任何后台服务实例
    /// </summary>
    /// <remarks>
    /// 从承载方法返回后夹具对象全部离开强引用，在限时内反复回收并逐个复查弱引用。
    /// 回收本身限时 30 秒，弱引用仍在即判定残留。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>完成断言的任务</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task AssertNoResidueAsync(CancellationToken cancellationToken = default)
    {
        var references = BackgroundScaleTracker.Instances.Select(static service => new WeakReference(service)).ToArray();
        BackgroundScaleTracker.Reset();
        var deadline = Environment.TickCount64 + (long)s_phaseCeiling.TotalMilliseconds;
        var polls = 0;
        while (references.Any(static reference => reference.IsAlive) && Environment.TickCount64 < deadline)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (polls++ % 5 == 0)
            {
                TestHelpers.ForceFullCollection();
            }

            await Task.Delay(20, cancellationToken);
        }

        await Assert.That(references).All(reference => !(reference.IsAlive));
    }

    /// <summary>
    /// 在总时长预算内执行用例
    /// </summary>
    /// <param name="body">用例体</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>完成执行的任务</returns>
    private static Task RunWithinTotalBudgetAsync(Func<CancellationToken, Task> body, CancellationToken cancellationToken = default)
    {
        return body(cancellationToken).WaitAsync(s_totalCeiling, cancellationToken);
    }

    /// <summary>
    /// 解析后台服务规模
    /// </summary>
    /// <remarks>
    /// 优先读取测试参数 scale-background，未提供时读取环境变量 FURION_SCALE_BACKGROUND。
    /// 两者都没有或非正数时用 10000。
    /// </remarks>
    /// <returns>后台服务规模</returns>
    private static int ResolveScale() => TestParameters.GetPositiveInt("scale-background", "FURION_SCALE_BACKGROUND") ?? 10_000;
}
