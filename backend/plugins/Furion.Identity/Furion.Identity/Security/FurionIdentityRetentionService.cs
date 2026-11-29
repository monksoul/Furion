// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Furion.Identity.Security;

/// <summary>
/// 身份域数据保留清理后台服务
/// </summary>
/// <remarks>
/// 周期清理过期或已吊销的刷新令牌与登录审计，两表不得无界增长。
/// 单轮失败只记日志，下一个周期继续重试，不影响宿主运行。
/// </remarks>
/// <param name="scopeFactory">服务作用域工厂</param>
/// <param name="logger">日志记录器</param>
internal sealed class FurionIdentityRetentionService(
    IServiceScopeFactory scopeFactory,
    ILogger<FurionIdentityRetentionService> logger) : BackgroundService
{
    /// <summary>
    /// 清理周期，1 小时
    /// </summary>
    private static readonly TimeSpan s_cleanupInterval = TimeSpan.FromHours(1);

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(s_cleanupInterval, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<FurionIdentityDbContext>();
                var retention = scope.ServiceProvider.GetRequiredService<FurionIdentityRetention>();
                await retention.PruneAsync(db, stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception error)
            {
                logger.LogWarning(error, "Scheduled identity retention cleanup failed; it will retry at the next interval.");
            }
        }
    }
}
