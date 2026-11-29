// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Authentication;
using System.Net;
using System.Text;

namespace Furion.Tests;

/// <summary>
/// 插件受限视图对宿主请求级只读环境契约的解析测试
/// </summary>
/// <remarks>
/// 身份插件的令牌签发器经构造注入读取签发授权。
/// 受限视图必须放行宿主请求作用域的那一份只读实例，插件才能判定自己是否处于认证调用链内。
/// </remarks>
public sealed class FurionAuthenticationGrantAccessorTests
{
    /// <summary>
    /// 验证插件服务经受限视图解析到宿主请求级授权，且请求内读到激活状态
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PluginService_ResolvesHostScopedAccessorInsideRequest(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        var hostServices = new ServiceCollection();
        hostServices.AddScoped<FurionAuthenticationGrantAccessor>();
        hostServices.AddScoped<IFurionAuthenticationGrantAccessor>(static provider => provider.GetRequiredService<FurionAuthenticationGrantAccessor>());
        using var root = hostServices.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });

        var registry = new FurionDynamicServiceRegistry(root);
        registry.Register("acme-grant-plugin", ServiceDescriptor.Scoped<IGrantAwareIssuer, GrantAwareIssuer>());

        using var requestScope = root.CreateScope();
        var grantAccessor = requestScope.ServiceProvider.GetRequiredService<FurionAuthenticationGrantAccessor>();
        using (grantAccessor.Begin())
        using (registry.BeginRequestHostScope(new FurionRequestHostHandle(requestScope.ServiceProvider)))
        using (var pluginScope = registry.CreatePluginScope("acme-grant-plugin"))
        {
            var issuer = (IGrantAwareIssuer)pluginScope.ServiceProvider.GetRequiredService<IGrantAwareIssuer>();

            await Assert.That(issuer.Accessor).IsSameReferenceAs(grantAccessor).Because("The plugin must see the host request-scoped accessor, not a copy.");
            await Assert.That(issuer.Accessor!.IsActive).IsTrue().Because("The issuer must observe the active authentication call inside the request.");
        }

        await Assert.That(grantAccessor.IsActive).IsFalse();
    }

    /// <summary>
    /// 验证真实身份插件的签发器在请求内读到授权，登录因此成功
    /// </summary>
    /// <remarks>
    /// 插件激活期先做认证方式元数据探测，此时没有请求作用域，授权按无处理。
    /// 请求期签发器读到宿主本请求的授权实例，授权未开启时签发被拒。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task IdentityIssuer_ObservesGrantInsideRequest(CancellationToken cancellationToken)
    {
        const string pluginId = "furion-identity";
        var contentRoot = TestHelpers.CreateTempDirectory();
        await File.WriteAllTextAsync(
            Path.Combine(contentRoot, "appsettings.json"),
            $$"""
            { "Furion": { "Plugins": { "{{pluginId}}": { "TokenSigningSecret": "q83vSEbT0mUfYaZ4tXQ2rLWlD9KcNpVbGjHnEsAo1Cw=" } } } }
            """,
            cancellationToken);
        try
        {
            using var host = TestHelpers.CreateApp(contentRoot, environmentName: "Development");
            await using var package = await TestHelpers.PackStagingAsync(pluginId, cancellationToken: cancellationToken);
            await Assert.That(await host.Registry.TryInstallBundledAsync(package, cancellationToken)).IsTrue();

            var providerLogins = host.App.Services.GetRequiredService<FurionProviderLoginRegistry>();
            var registration = (await Assert.That(providerLogins.Snapshot()).HasSingleItem(entry => entry.PluginId == pluginId))!;
            await Assert.That(registration.LoginRequestType).IsNotNull().Because("Activation metadata resolution must survive the missing request scope and still describe the login body.");

            await host.StartAsync("http://127.0.0.1:0", cancellationToken);
            using var client = new HttpClient { BaseAddress = new Uri(FurionViewsPluginTestHost.GetServerAddress(host.App)) };
            using var login = await client.PostAsync(
                $"/furion/auth/{pluginId}/login",
                new StringContent($"{{\"username\":\"furion\",\"password\":\"{TestHelpers.ReadInitialAdminPassword(contentRoot)}\"}}", Encoding.UTF8, "application/json"),
                cancellationToken);

            await Assert.That(login.StatusCode).IsEqualTo(HttpStatusCode.OK).Because("The identity token issuer only signs when the host request-scoped grant accessor reports an active authentication call.");
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 验证公开授权契约只有只读状态，没有开启入口
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task GrantAccessor_Contract_IsReadOnly(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        var type = typeof(IFurionAuthenticationGrantAccessor);
        var property = (await Assert.That(type.GetProperties(BindingFlags.Public | BindingFlags.Instance)).HasSingleItem())!;

        await Assert.That(property.Name).IsEqualTo("IsActive");
        await Assert.That(property.GetGetMethod(nonPublic: false)).IsNotNull();
        await Assert.That(property.GetSetMethod(nonPublic: true)).IsNull();
        await Assert.That(type.GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Where(static method => !method.IsSpecialName)).IsEmpty().Because("Plugins may only read IsActive; Begin must stay internal to the brain.");
    }

    /// <summary>
    /// 读取宿主请求级授权发起签发的插件服务
    /// </summary>
    private interface IGrantAwareIssuer
    {
        /// <summary>
        /// 宿主请求级签发授权
        /// </summary>
        IFurionAuthenticationGrantAccessor? Accessor { get; }
    }

    /// <summary>
    /// 读取宿主请求级授权发起签发的插件服务实现
    /// </summary>
    /// <param name="accessor">宿主请求级签发授权</param>
    private sealed class GrantAwareIssuer(IFurionAuthenticationGrantAccessor accessor) : IGrantAwareIssuer
    {
        /// <inheritdoc />
        public IFurionAuthenticationGrantAccessor? Accessor { get; } = accessor;
    }
}
