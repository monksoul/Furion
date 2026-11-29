// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Hosting.PlatformModules;

/// <summary>
/// 生产安全门，启动前拒绝不安全的默认值
/// </summary>
/// <remarks>
/// 开发环境只告警并继续启动。
/// 非开发环境收集到任何不安全项，宿主中止启动。
/// </remarks>
/// <param name="facts">启动期已观测到的安全事实</param>
/// <param name="options">生产安全门选项</param>
/// <param name="environment">宿主环境</param>
/// <param name="logger">日志记录器</param>
internal sealed class FurionProductionSafetyHost(
    FurionProductionSafetyFacts facts,
    FurionProductionSafetyOptions options,
    IHostEnvironment environment,
    ILogger<FurionProductionSafetyHost> logger) : IHostedService
{
    /// <inheritdoc />
    /// <exception cref="FurionStartupRefusedException">非开发环境收集到不安全项时抛出</exception>
    public Task StartAsync(CancellationToken cancellationToken)
    {
        var problems = FurionProductionSafetyEvaluator.Collect(facts, options);
        if (problems.Count == 0)
        {
            logger.LogDebug("Production safety check passed.");
            return Task.CompletedTask;
        }

        var reason = string.Join("; ", problems);
        if (environment.IsDevelopment())
        {
            logger.LogWarning("Development host started with unsafe key handling: {Reason}. Configure a writable key ring directory before deploying.", reason);
            return Task.CompletedTask;
        }

        logger.LogCritical("Refusing to start in environment {EnvironmentName}: {Reason}.", environment.EnvironmentName, reason);
        throw new FurionStartupRefusedException(reason);
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
