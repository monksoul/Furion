// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Data;
using Furion.Identity.Security;
using Furion.Tenancy;
using Furion.Web.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Furion.Identity.Tests;

/// <summary>
/// 身份插件容器装配冒烟测试
/// </summary>
/// <remarks>
/// 直接执行模块的服务登记，验证登录链路在最小容器里可解析。
/// </remarks>
public sealed class FurionIdentityModuleRegistrationTests
{
    /// <summary>
    /// 验证模块登记后登录链路、守门与存储可解析
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ConfigureIdentityServices_ResolvesLoginChain(CancellationToken cancellationToken)
    {
        var dataPath = Path.Combine(Path.GetTempPath(), "furion-identity-module-" + Guid.NewGuid().ToString("N"));
        _ = Directory.CreateDirectory(dataPath);
        try
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddHttpContextAccessor();
            services.AddAuthentication();
            services.AddSingleton(TimeProvider.System);
            services.AddSingleton<IFurionTenant>(HostTenant.Instance);
            FurionIdentityModule.ConfigureIdentityServices(services, "furion-identity", dataPath, new ConfigurationBuilder().Build());
            await using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });

            using var scope = provider.CreateScope();
            var scoped = scope.ServiceProvider;
            await Assert.That(scoped.GetService<IDbContextFactory<FurionIdentityDbContext>>()).IsNotNull();
            await Assert.That(scoped.GetService<IFurionAuthenticationScheme>()).IsNotNull();
            await Assert.That(scoped.GetService<IFurionTokenIssuer>()).IsNotNull();
            await Assert.That(scoped.GetService<IFurionAuthenticationGate>()).IsNotNull();
            await Assert.That(scoped.GetService<SignInManager<FurionIdentityUser>>()).IsNotNull();
            await Assert.That(provider.GetServices<IHostedService>()).Contains(service => service is FurionIdentityRetentionService);
            await Assert.That(File.Exists(Path.Combine(dataPath, FurionIdentitySigningSecretStore.FileName))).IsTrue()
                .Because("resolving the token service must materialize the persisted signing secret.");
        }
        finally
        {
            try
            {
                Directory.Delete(dataPath, recursive: true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                _ = exception;
            }
        }
    }

    /// <summary>
    /// 宿主域测试租户上下文
    /// </summary>
    private sealed class HostTenant : IFurionTenant
    {
        /// <summary>
        /// 共享实例
        /// </summary>
        public static HostTenant Instance { get; } = new();

        /// <inheritdoc />
        public FurionTenantIdentity? Current => null;

        /// <inheritdoc />
        public string? TenantId => null;

        /// <inheritdoc />
        public string? KeyPrefix => null;

        /// <inheritdoc />
        public string QualifyKey(string key) => key;

        /// <inheritdoc />
        public string QualifyPath(string path) => path;
    }
}
