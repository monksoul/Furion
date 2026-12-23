// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Controllers;
using Furion.Identity.Data;
using Furion.Tenancy;
using Furion.Web.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Furion.Identity.Tests.Support;

/// <summary>
/// 身份管理端点的测试宿主
/// </summary>
/// <remarks>
/// 按插件真实注册面组装容器，控制器从容器解析。
/// 写操作经访问管理面契约实现，读操作经控制器注入的只读查询。
/// </remarks>
internal sealed class IdentityManagementHost : IAsyncDisposable
{
    /// <summary>
    /// 身份插件标识
    /// </summary>
    private const string PluginId = "furion-identity";

    /// <summary>
    /// 服务容器
    /// </summary>
    private readonly ServiceProvider _provider;

    /// <summary>
    /// 控制器所在作用域
    /// </summary>
    private readonly IServiceScope _scope;

    /// <summary>
    /// 初始化测试宿主
    /// </summary>
    /// <param name="provider">服务容器</param>
    /// <param name="scope">控制器所在作用域</param>
    /// <param name="dataPath">数据目录</param>
    /// <param name="factory">数据库上下文工厂</param>
    /// <param name="users">用户控制器</param>
    /// <param name="roles">角色控制器</param>
    private IdentityManagementHost(
        ServiceProvider provider,
        IServiceScope scope,
        string dataPath,
        IDbContextFactory<FurionIdentityDbContext> factory,
        UsersController users,
        RolesController roles)
    {
        _provider = provider;
        _scope = scope;
        DataPath = dataPath;
        Factory = factory;
        Users = users;
        Roles = roles;
    }

    /// <summary>
    /// 数据目录
    /// </summary>
    public string DataPath { get; }

    /// <summary>
    /// 数据库上下文工厂
    /// </summary>
    public IDbContextFactory<FurionIdentityDbContext> Factory { get; }

    /// <summary>
    /// 用户控制器
    /// </summary>
    public UsersController Users { get; }

    /// <summary>
    /// 角色控制器
    /// </summary>
    public RolesController Roles { get; }

    /// <summary>
    /// 控制器所在作用域的服务提供器
    /// </summary>
    public IServiceProvider Services => _scope.ServiceProvider;

    /// <summary>
    /// 组装测试宿主
    /// </summary>
    /// <param name="tenant">当前租户</param>
    /// <param name="accessor">请求上下文访问器</param>
    /// <param name="catalog">权限目录</param>
    /// <param name="configure">模块登记前的服务回调，用于覆盖模块默认登记</param>
    /// <param name="configureAfter">模块登记后的服务回调，用于追加登记</param>
    /// <param name="dataPath">数据目录，默认空时新建临时目录</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>测试宿主</returns>
    public static async Task<IdentityManagementHost> CreateAsync(
        IFurionTenant tenant,
        IHttpContextAccessor accessor,
        IFurionPermissionCatalog catalog,
        Action<IServiceCollection>? configure = null,
        Action<IServiceCollection>? configureAfter = null,
        string? dataPath = null,
        CancellationToken cancellationToken = default)
    {
        var directory = dataPath ?? Path.Combine(Path.GetTempPath(), "furion-identity-management-" + Guid.NewGuid().ToString("N"));
        _ = Directory.CreateDirectory(directory);

        var services = new ServiceCollection();
        _ = services.AddLogging(static logging => logging.SetMinimumLevel(LogLevel.Warning));
        _ = services.AddAuthentication();
        _ = services.AddSingleton(TimeProvider.System);
        _ = services.AddSingleton(tenant);
        _ = services.AddSingleton(accessor);
        _ = services.AddSingleton(catalog);
        configure?.Invoke(services);
        FurionIdentityModule.ConfigureIdentityServices(services, PluginId, directory, new ConfigurationBuilder().Build());
        configureAfter?.Invoke(services);

        var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = false });
        var scope = provider.CreateScope();
        var factory = scope.ServiceProvider.GetRequiredService<IDbContextFactory<FurionIdentityDbContext>>();
        await using (var db = await factory.CreateDbContextAsync(cancellationToken))
        {
            await db.Database.MigrateAsync(cancellationToken);
        }

        var users = ActivatorUtilities.CreateInstance<UsersController>(scope.ServiceProvider);
        var roles = ActivatorUtilities.CreateInstance<RolesController>(scope.ServiceProvider);
        return new IdentityManagementHost(provider, scope, directory, factory, users, roles);
    }

    /// <summary>
    /// 新建一个数据库上下文
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>数据库上下文</returns>
    public Task<FurionIdentityDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
        => Factory.CreateDbContextAsync(cancellationToken);

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        _scope.Dispose();
        await _provider.DisposeAsync();
        SqliteConnection.ClearAllPools();
        try
        {
            Directory.Delete(DataPath, recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _ = exception;
        }
    }
}
