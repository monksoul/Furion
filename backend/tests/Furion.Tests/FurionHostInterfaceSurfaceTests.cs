// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Furion.Tests;

/// <summary>
/// 宿主接口描述清单的测试
/// </summary>
/// <remarks>
/// 按样例宿主形态启动，接口描述必须覆盖宿主原生端点与最小 API。
/// 宿主是否再显式登记原生端点接口描述不影响路径集合。
/// 同一路径与方法出现重复的接口描述即判失败。
/// </remarks>
public sealed class FurionHostInterfaceSurfaceTests
{
    /// <summary>
    /// 认证入口路径集合
    /// </summary>
    private static readonly string[] s_authPaths =
    [
        "/furion/auth/{provider}/login",
        "/furion/auth/{provider}/refresh",
        "/furion/auth/{provider}/logout",
        "/furion/auth/{provider}/challenge",
        "/furion/auth/{provider}/callback",
        "/furion/auth/{provider}/exchange",
        "/furion/auth/me",
        "/furion/auth/providers"
    ];

    /// <summary>
    /// 验证认证入口响应禁止缓存
    /// </summary>
    /// <remarks>
    /// 登录、续期、当前用户与登出的响应不得进入共享缓存与浏览器历史。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task AuthEntry_Responses_AreNotCacheable(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        await using var app = await StartHostAsync(contentRoot, explicitEndpointsApiExplorer: false, cancellationToken: cancellationToken);
        try
        {
            using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };
            foreach (var path in new[] { "/furion/auth/providers", "/furion/auth/me", "/furion/auth/missing/login" })
            {
                using var response = await client.GetAsync(path, cancellationToken);
                await Assert.That(response.Headers.CacheControl?.ToString()).IsEqualTo("no-store");
                await Assert.That(response.Headers.Pragma.Select(static value => value.Name)).Contains("no-cache");
            }
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 验证接口描述覆盖认证入口与宿主最小 API
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SampleHostShape_DescribesAuthEntryAndHostMinimalApi(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        await using var app = await StartHostAsync(contentRoot, explicitEndpointsApiExplorer: false, cancellationToken: cancellationToken);
        try
        {
            var descriptions = Descriptions(app);
            foreach (var path in s_authPaths)
            {
                await Assert.That(descriptions).Contains(description => Normalize(description) == path);
            }

            await Assert.That(descriptions).Contains(static description => description.HttpMethod == "GET" && Normalize(description) == "/probe-host-endpoint");

            var login = (await Assert.That(descriptions.Where(static description => description.HttpMethod == "POST" && Normalize(description) == "/furion/auth/{provider}/login").ToList()).HasSingleItem())!;
            await Assert.That(login.ParameterDescriptions).Contains(static parameter => parameter.Name == "provider" && parameter.Source == BindingSource.Path);

            await AssertNoDuplicateOperation(descriptions);
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 验证显式登记接口描述不改变路径集合
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SampleHostShape_IsIdenticalWithAndWithoutExplicitEndpointsApiExplorer(CancellationToken cancellationToken)
    {
        var baseline = await ReadOperationsAsync(explicitEndpointsApiExplorer: false, cancellationToken);
        var explicitRegistration = await ReadOperationsAsync(explicitEndpointsApiExplorer: true, cancellationToken);

        await Assert.That(explicitRegistration).IsEquivalentTo(baseline, CollectionOrdering.Matching);
        foreach (var path in s_authPaths)
        {
            await Assert.That(baseline).Contains(operation => operation.EndsWith(" " + path, StringComparison.Ordinal));
        }

        await Assert.That(baseline).Contains("GET /probe-host-endpoint");
    }

    /// <summary>
    /// 启动样例宿主形态的真实宿主
    /// </summary>
    /// <param name="contentRoot">内容根目录</param>
    /// <param name="explicitEndpointsApiExplorer">是否在宿主再显式登记一次原生端点接口描述</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>已启动的 Web 宿主</returns>
    private static async Task<WebApplication> StartHostAsync(string contentRoot, bool explicitEndpointsApiExplorer, CancellationToken cancellationToken)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = contentRoot, EnvironmentName = "Production" });
        builder.AddFurion(options =>
        {
            options.Modules.LogOrder = false;
            options.PluginHost.PackageTrustPolicy = FurionPackageTrustPolicy.Warn;
        });
        if (explicitEndpointsApiExplorer)
        {
            builder.Services.AddEndpointsApiExplorer();
        }

        var app = builder.Build();
        app.MapGet("/probe-host-endpoint", static () => "host-endpoint-ok");
        app.UseFurion();
        app.Urls.Clear();
        app.Urls.Add("http://127.0.0.1:0");
        await app.StartBoundedAsync(cancellationToken: cancellationToken);
        return app;
    }

    /// <summary>
    /// 读取宿主接口描述
    /// </summary>
    /// <param name="app">已启动的 Web 宿主</param>
    /// <returns>接口描述清单</returns>
    private static List<ApiDescription> Descriptions(WebApplication app)
        => app.Services.GetRequiredService<IApiDescriptionGroupCollectionProvider>().ApiDescriptionGroups.Items.SelectMany(static group => group.Items).ToList();

    /// <summary>
    /// 按方法与路径读出接口操作集合
    /// </summary>
    /// <param name="explicitEndpointsApiExplorer">是否在宿主再显式登记一次原生端点接口描述</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>排序后的操作集合</returns>
    private static async Task<string[]> ReadOperationsAsync(bool explicitEndpointsApiExplorer, CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        await using var app = await StartHostAsync(contentRoot, explicitEndpointsApiExplorer, cancellationToken);
        try
        {
            return Descriptions(app)
                .Select(static description => description.HttpMethod + " " + Normalize(description))
                .OrderBy(static operation => operation, StringComparer.Ordinal)
                .ToArray();
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
            TestHelpers.TryDeleteDirectory(contentRoot);
        }
    }

    /// <summary>
    /// 把接口相对路径规范为以斜杠开头
    /// </summary>
    /// <param name="description">接口描述</param>
    /// <returns>带前导斜杠的相对路径</returns>
    private static string Normalize(ApiDescription description)
        => "/" + (description.RelativePath ?? string.Empty).TrimStart('/');

    /// <summary>
    /// 断言不存在相同路径与方法重复的接口描述
    /// </summary>
    /// <param name="descriptions">接口描述清单</param>
    private static async Task AssertNoDuplicateOperation(IReadOnlyList<ApiDescription> descriptions)
    {
        var duplicates = descriptions
            .GroupBy(static description => description.HttpMethod + " " + Normalize(description))
            .Where(static group => group.Count() > 1)
            .Select(static group => group.Key + " x" + group.Count())
            .OrderBy(static item => item, StringComparer.Ordinal)
            .ToList();

        await Assert.That(duplicates).IsEmpty();
    }
}
