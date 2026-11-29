// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Data;
using Furion.Identity.Security;
using Furion.Plugins.Registry;
using Furion.Plugins.Scope;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Furion.Identity;

/// <summary>
/// 身份域插件入口
/// </summary>
/// <remarks>
/// 登录由大脑统一认证入口处理，本插件不提供登录端点。
/// </remarks>
public sealed class FurionIdentityPlugin : IFurionPlugin
{
    /// <inheritdoc />
    public async Task StartAsync(IFurionPluginContext context, CancellationToken cancellationToken = default)
    {
        using var scope = context.Services.GetRequiredService<IServiceScopeFactory>().CreateScope();
        var bootstrapper = scope.ServiceProvider.GetRequiredService<FurionIdentityBootstrapper>();
        await bootstrapper.StartAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public Task StopAsync(IFurionPluginContext context, CancellationToken cancellationToken = default)
    {
        FurionPermissionCatalog.Clear();
        try
        {
            FurionIdentitySqliteDatabase.CheckpointFromServices(context.Services);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            context.Services.GetService<ILogger<FurionIdentityPlugin>>()?.LogWarning(
                error,
                "The identity database WAL checkpoint failed during plugin shutdown; back up the database directory including the -wal file instead of the database file alone.");
        }

        return Task.CompletedTask;
    }
}
