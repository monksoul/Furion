// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Authentication;
using Furion.Web.Endpoints;
using Microsoft.AspNetCore.Authorization;
using System.Security.Claims;

namespace Furion.Tests;

/// <summary>
/// 插件作用域内的授权守门解析测试
/// </summary>
public sealed class FurionPluginScopeAuthorizationTests
{
    /// <summary>
    /// 验证插件作用域内的权限检查能解析认证守门
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Authorization_PluginScopeScopedGate_ResolvesThroughRequestOwnerScope(CancellationToken cancellationToken)
    {
        var hostServices = new ServiceCollection();
        hostServices.AddLogging();
        hostServices.AddSingleton(new FurionOptions());
        hostServices.AddSingleton(static services => new FurionDynamicServiceRegistry(services));
        using var host = hostServices.BuildServiceProvider();
        var registry = host.GetRequiredService<FurionDynamicServiceRegistry>();
        registry.Register("identity-plugin", ServiceDescriptor.Scoped<IFurionAuthenticationGate, ScopedGate>());
        var crossPluginResolver = new FurionCrossPluginResolver(registry);

        using var own = new ServiceCollection().BuildServiceProvider();
        using var requestServices = new FurionRequestServiceProvider(host, registry);
        var pluginScope = new FurionPluginServiceScope(
            "sandbox-plugin",
            () => own,
            host,
            crossPluginResolver: crossPluginResolver.Resolve,
            hostRequestServices: requestServices);

        var http = new DefaultHttpContext { RequestServices = pluginScope };
        http.User = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FurionDefaults.PermissionClaimType, ScopedGate.Permission)
        ], "furion"));
        http.SetEndpoint(new Endpoint(
            static _ => Task.CompletedTask,
            new EndpointMetadataCollection(new FurionPluginEndpointMetadata("sandbox-plugin", ScopedGate.Permission)),
            "test"));

        var handler = new FurionAuthorizationHandler(
            new HttpContextAccessor { HttpContext = http },
            NullLogger<FurionAuthorizationHandler>.Instance);
        ScopedGate.PermissionChecks = 0;
        var authorization = new AuthorizationHandlerContext(
            [FurionAuthorizationRequirement.Instance],
            http.User,
            null);

        await handler.HandleAsync(authorization).WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);

        await Assert.That(authorization.HasSucceeded).IsTrue();
        await Assert.That(ScopedGate.PermissionChecks).IsEqualTo(1);
    }

    /// <summary>
    /// 记录调用次数的插件作用域守门
    /// </summary>
    private sealed class ScopedGate : IFurionAuthenticationGate
    {
        /// <summary>
        /// 测试权限
        /// </summary>
        public const string Permission = "plugins.view";

        /// <summary>
        /// 权限检查次数
        /// </summary>
        public static int PermissionChecks;

        /// <inheritdoc />
        public Task<ClaimsPrincipal?> ValidateTokenAsync(string token, CancellationToken cancellationToken = default) =>
            Task.FromResult<ClaimsPrincipal?>(null);

        /// <inheritdoc />
        public Task<bool> CheckPermissionAsync(ClaimsPrincipal principal, string permission, CancellationToken cancellationToken = default)
        {
            Interlocked.Increment(ref PermissionChecks);
            return Task.FromResult(string.Equals(permission, Permission, StringComparison.Ordinal));
        }
    }
}
