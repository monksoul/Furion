// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Authentication;
using Microsoft.AspNetCore.Authorization;
using System.Security.Claims;

namespace Furion.Tests;

/// <summary>
/// 授权租户一致性测试
/// </summary>
/// <remarks>
/// 请求进入租户作用域时令牌必须带同一租户声明，缺失或不一致都拒绝。
/// 请求不在租户作用域时不比对。
/// </remarks>
public sealed class FurionAuthorizationTenantTests
{
    /// <summary>
    /// 验证租户不一致时拒绝
    /// </summary>
    [Test]
    public async Task Authorize_TenantMismatch_Denies() =>
        await Assert.That(await AuthorizeAsync("tenant-a", "tenant-b")).IsFalse();

    /// <summary>
    /// 验证租户一致时放行
    /// </summary>
    [Test]
    public async Task Authorize_TenantMatch_Succeeds() =>
        await Assert.That(await AuthorizeAsync("tenant-a", "tenant-a")).IsTrue();

    /// <summary>
    /// 验证令牌缺租户声明而请求有租户时拒绝
    /// </summary>
    [Test]
    public async Task Authorize_ClaimTenantMissing_Denies()
    {
        await Assert.That(await AuthorizeAsync(null, "tenant-a")).IsFalse();
    }

    /// <summary>
    /// 验证请求无租户声明时不比对令牌租户
    /// </summary>
    [Test]
    public async Task Authorize_RequestTenantMissing_Succeeds()
    {
        await Assert.That(await AuthorizeAsync("tenant-a", null)).IsTrue();
        await Assert.That(await AuthorizeAsync(null, null)).IsTrue();
    }

    /// <summary>
    /// 走真实授权管线判定
    /// </summary>
    /// <param name="claimedTenant">令牌租户声明，空表示不带</param>
    /// <param name="requestTenant">请求租户，空表示无租户来源</param>
    /// <returns>授权是否通过</returns>
    private static async Task<bool> AuthorizeAsync(string? claimedTenant, string? requestTenant)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddHttpContextAccessor();
        services.AddSingleton<IAuthorizationHandler, FurionAuthorizationHandler>();
        if (requestTenant is not null)
        {
            services.AddSingleton<IFurionTenant>(new StubTenant(requestTenant));
        }

        services.AddAuthorization(options => options.AddPolicy("furion-tenant-test", policy => policy.AddRequirements(FurionAuthorizationRequirement.Instance)));
        var provider = services.BuildServiceProvider();
        var http = new DefaultHttpContext { RequestServices = provider };
        provider.GetRequiredService<IHttpContextAccessor>().HttpContext = http;

        var claims = new List<Claim> { new(ClaimTypes.Name, "tester") };
        if (claimedTenant is not null)
        {
            claims.Add(new Claim(FurionDefaults.TenantClaimType, claimedTenant));
        }

        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
        var result = await provider.GetRequiredService<IAuthorizationService>().AuthorizeAsync(principal, null, "furion-tenant-test");
        return result.Succeeded;
    }

    /// <summary>
    /// 写死租户标识的租户替身
    /// </summary>
    /// <remarks>
    /// 租户是一套插件配置与数据的隔离单位，不同租户互不可见。
    /// Current 返回空，标识与键前缀按构造传入的租户名拼出。
    /// </remarks>
    private sealed class StubTenant : IFurionTenant
    {
        /// <summary>
        /// 租户标识
        /// </summary>
        private readonly string _tenantId;

        /// <summary>
        /// 构造测试用租户
        /// </summary>
        /// <param name="tenantId">租户标识</param>
        public StubTenant(string tenantId) => _tenantId = tenantId;

        /// <inheritdoc />
        public FurionTenantIdentity? Current => null;

        /// <inheritdoc />
        public string? TenantId => _tenantId;

        /// <inheritdoc />
        public string? KeyPrefix => _tenantId + "@";

        /// <inheritdoc />
        public string QualifyKey(string key) => _tenantId + "@" + key;

        /// <inheritdoc />
        public string QualifyPath(string path) => _tenantId + "/" + path;
    }
}
