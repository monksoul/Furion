// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Tests.BackgroundFixtures;

namespace Furion.Tests;

/// <summary>
/// 后台任务真实执行的采样测试
/// </summary>
/// <remarks>
/// 在小尺度上真实跑后台服务的工作循环。
/// 验证有界工作全部完成、停用令牌取消在途工作、停用被响应。
/// </remarks>
public sealed class FurionBackgroundExecutionTests
{
    /// <summary>
    /// 采样夹具程序集简单名
    /// </summary>
    private static readonly string s_fixtureAssembly = typeof(ExecutionSampleModule).Assembly.GetName().Name!;

    /// <summary>
    /// 验证多个后台服务真实完成各自的有界工作后响应停用
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task BackgroundServices_ExecuteBoundedWork_CompleteAll_AndStopOnCancellation(CancellationToken cancellationToken)
    {
        ExecutionSampleTracker.Reset(ExecutionSampleModule.ServiceCount * ExecutionSampleModule.WorkItemsPerService);

        var builder = WebApplication.CreateBuilder(["--urls", "http://127.0.0.1:0", "--" + BackgroundFixtureKeys.Scale + "=0"]);
        builder.AddFurion(options =>
        {
            options.Modules.Assemblies = [s_fixtureAssembly];
            options.Modules.LogOrderEnabled = false;
        });

        var app = builder.Build();
        app.UseFurion();

        try
        {
            await app.StartBoundedAsync(cancellationToken: cancellationToken);

            await ExecutionSampleTracker.WorkCompleted.WaitAsync(TimeSpan.FromSeconds(15), cancellationToken);
            await Assert.That(ExecutionSampleTracker.CompletedItems).IsEqualTo(ExecutionSampleModule.ServiceCount * ExecutionSampleModule.WorkItemsPerService);

            await app.StopBoundedAsync(cancellationToken: cancellationToken);
            await Assert.That(ExecutionSampleTracker.StoppedServices).IsEqualTo(ExecutionSampleModule.ServiceCount);
        }
        finally
        {
            await app.DisposeAsync();
        }
    }
}
