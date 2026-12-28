// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Plugins.Storage;
using Furion.Web.Frontend;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.Extensions.Primitives;
using System.Text;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 根槽前端插件测试
/// </summary>
/// <remarks>
/// 根槽指插件前端资源直接占用宿主根地址，同一时刻只允许一个插件占用。
/// 覆盖根地址互斥占位、根文件提供器、状态语义与穿越路径拒绝。
/// </remarks>
public sealed class FurionRootMountTests
{
    /// <summary>
    /// 验证深链回退只处理 GET 与 HEAD，其余方法交回管道
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Fallback_NonReadMethod_DoesNotServeEntryPage(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(RootManifest("site"));
        var frontendDirectory = Path.Combine(testContext.Storage.GetInstallPath("site"), "wwwroot");
        Directory.CreateDirectory(frontendDirectory);
        await File.WriteAllTextAsync(Path.Combine(frontendDirectory, "index.html"), "<html>site</html>", cancellationToken);

        var provider = new FurionRootMountFileProvider(testContext.Registry, testContext.Bus, options: testContext.Options);
        var fallback = new FurionRootMountFallback(provider, testContext.Options);
        fallback.Synchronize();
        var nextCalled = false;
        var context = new DefaultHttpContext
        {
            Request = { Method = HttpMethods.Post, Path = "/deep/link" },
            Response = { Body = new MemoryStream() }
        };
        context.Request.Headers.Accept = "text/html";

        await fallback.InvokeAsync(context, _ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        });

        await Assert.That(nextCalled).IsTrue();
        await Assert.That(context.Response.Body.Length).IsEqualTo(0);
    }

    /// <summary>
    /// 验证根槽深链回退默认写不缓存页面响应头
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Fallback_DefaultCachePolicy_WritesNoCacheHeader(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(RootManifest("site"));
        var frontendDirectory = Path.Combine(testContext.Storage.GetInstallPath("site"), "wwwroot");
        Directory.CreateDirectory(frontendDirectory);
        await File.WriteAllTextAsync(Path.Combine(frontendDirectory, "index.html"), "<html>site</html>", cancellationToken);

        var provider = new FurionRootMountFileProvider(testContext.Registry, testContext.Bus, options: testContext.Options);
        var fallback = new FurionRootMountFallback(provider, testContext.Options);
        fallback.Synchronize();
        var context = new DefaultHttpContext
        {
            Request = { Method = HttpMethods.Get, Path = "/deep/link" },
            Response = { Body = new MemoryStream() }
        };
        context.Request.Headers.Accept = "text/html";

        await fallback.InvokeAsync(context, _ => throw new InvalidOperationException("The fallback must serve the entry page."));

        await Assert.That(context.Response.Headers.CacheControl.ToString()).IsEqualTo("no-cache");
    }

    /// <summary>
    /// 验证根槽声明禁止缓存时深链回退写禁止缓存响应头
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Fallback_NoStoreManifest_WritesNoStoreHeaders(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(RootManifest("site", cachePolicy: FurionPluginFrontend.NoStoreCachePolicy));
        var frontendDirectory = Path.Combine(testContext.Storage.GetInstallPath("site"), "wwwroot");
        Directory.CreateDirectory(frontendDirectory);
        await File.WriteAllTextAsync(Path.Combine(frontendDirectory, "index.html"), "<html>site</html>", cancellationToken);

        var provider = new FurionRootMountFileProvider(testContext.Registry, testContext.Bus, options: testContext.Options);
        var fallback = new FurionRootMountFallback(provider, testContext.Options);
        fallback.Synchronize();
        var context = new DefaultHttpContext
        {
            Request = { Method = HttpMethods.Get, Path = "/deep/link" },
            Response = { Body = new MemoryStream() }
        };
        context.Request.Headers.Accept = "text/html";

        await fallback.InvokeAsync(context, _ => throw new InvalidOperationException("The fallback must serve the entry page."));

        await Assert.That(context.Response.Headers.CacheControl.ToString()).Contains("no-store");
        await Assert.That(context.Response.Headers.Pragma.ToString()).IsEqualTo("no-cache");
    }

    /// <summary>
    /// 验证根槽深链回退按声明改写根绝对地址
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Fallback_RewritePaths_AppendsRequestPathBase(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(RootManifest("site", rewritePaths: ["/guide/"]));
        var frontendDirectory = Path.Combine(testContext.Storage.GetInstallPath("site"), "wwwroot");
        Directory.CreateDirectory(frontendDirectory);
        await File.WriteAllTextAsync(Path.Combine(frontendDirectory, "index.html"),
            "<html><head><title>site</title></head><body><a href=\"/guide/guide\">guide</a></body></html>", cancellationToken);

        var provider = new FurionRootMountFileProvider(testContext.Registry, testContext.Bus, options: testContext.Options);
        var fallback = new FurionRootMountFallback(provider, testContext.Options);
        fallback.Synchronize();
        var context = new DefaultHttpContext
        {
            Request = { Method = HttpMethods.Get, Path = "/deep/link", PathBase = "/market" },
            Response = { Body = new MemoryStream() }
        };
        context.Request.Headers.Accept = "text/html";

        await fallback.InvokeAsync(context, _ => throw new InvalidOperationException("The fallback must serve the entry page."));

        var html = Encoding.UTF8.GetString(((MemoryStream)context.Response.Body).ToArray());
        await Assert.That(html).Contains("<base href=\"/market/\">");
        await Assert.That(html).Contains("href=\"/market/guide/guide\"");
    }

    /// <summary>
    /// 验证根前端目录枚举不暴露平台保留路径
    /// </summary>
    /// <remarks>
    /// 静态文件提供器已拒绝保留路径，目录枚举必须同口径，否则目录浏览或默认文档探测仍能找到平台目录。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task GetDirectoryContents_ReservedSegment_ReturnsNotFound(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(RootManifest("site"));
        var frontendDirectory = Path.Combine(testContext.Storage.GetInstallPath("site"), "wwwroot");
        Directory.CreateDirectory(Path.Combine(frontendDirectory, "furion"));
        Directory.CreateDirectory(Path.Combine(frontendDirectory, "assets"));
        await File.WriteAllTextAsync(Path.Combine(frontendDirectory, "furion", "secret.txt"), "secret", cancellationToken);

        var provider = new FurionRootMountFileProvider(testContext.Registry, testContext.Bus, options: testContext.Options);

        await Assert.That(provider.GetDirectoryContents("furion").Exists).IsFalse();
        await Assert.That(provider.GetDirectoryContents("").Exists).IsTrue();
        await Assert.That(provider.GetDirectoryContents("assets").Exists).IsTrue();
    }

    /// <summary>
    /// 验证根槽入口深链回退注入绝对 base，相对资源可解析
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RootEntry_RelativeAssets_ResolveAfterDeepLink(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(RootManifest("site"));
        var frontendDirectory = Path.Combine(testContext.Storage.GetInstallPath("site"), "wwwroot");
        Directory.CreateDirectory(frontendDirectory);
        await File.WriteAllTextAsync(Path.Combine(frontendDirectory, "index.html"),
            "<html><head><title>site</title></head><body><img src=\"assets/logo.png\"></body></html>", cancellationToken);

        var provider = new FurionRootMountFileProvider(testContext.Registry, testContext.Bus, options: testContext.Options);
        var fallback = new FurionRootMountFallback(provider, testContext.Options);
        fallback.Synchronize();
        var context = new DefaultHttpContext
        {
            Request = { Method = HttpMethods.Get, Path = "/deep/link" },
            Response = { Body = new MemoryStream() }
        };
        context.Request.Headers.Accept = "text/html";

        await fallback.InvokeAsync(context, _ => throw new InvalidOperationException("The fallback must serve the entry page."));

        var html = Encoding.UTF8.GetString(((MemoryStream)context.Response.Body).ToArray());
        await Assert.That(html).Contains("<base href=\"/\">")
            .Because("the root entry needs an absolute base so relative assets resolve from the host root after a deep link.");
        await Assert.That(html).Contains("<meta name=\"furion-route-prefix\" content=\"/furion\">");
        await Assert.That(html).Contains("assets/logo.png");
    }

    /// <summary>
    /// 验证根槽深链回退按自定义路由前缀与请求基址写入路由前缀 meta
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RootEntry_CustomPrefixWithPathBase_InjectsRoutePrefixMeta(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(RootManifest("site"));
        var frontendDirectory = Path.Combine(testContext.Storage.GetInstallPath("site"), "wwwroot");
        Directory.CreateDirectory(frontendDirectory);
        await File.WriteAllTextAsync(Path.Combine(frontendDirectory, "index.html"),
            "<html><head><title>site</title></head><body></body></html>", cancellationToken);

        var options = new FurionOptions { RoutePrefix = "/studio" };
        var provider = new FurionRootMountFileProvider(testContext.Registry, testContext.Bus, options: options);
        var fallback = new FurionRootMountFallback(provider, options);
        fallback.Synchronize();
        var context = new DefaultHttpContext
        {
            Request = { Method = HttpMethods.Get, Path = "/deep/link", PathBase = "/market" },
            Response = { Body = new MemoryStream() }
        };
        context.Request.Headers.Accept = "text/html";

        await fallback.InvokeAsync(context, _ => throw new InvalidOperationException("The fallback must serve the entry page."));

        var html = Encoding.UTF8.GetString(((MemoryStream)context.Response.Body).ToArray());
        await Assert.That(html).Contains("<base href=\"/market/\">");
        await Assert.That(html).Contains("<meta name=\"furion-route-prefix\" content=\"/market/studio\">");
    }

    /// <summary>
    /// 验证根槽深链回退复用注入结果并在刷新或入口变化后重新注入
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RootEntry_RepeatedFallback_ReusesInjectedHtml(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(RootManifest("site"));
        var frontendDirectory = Path.Combine(testContext.Storage.GetInstallPath("site"), "wwwroot");
        Directory.CreateDirectory(frontendDirectory);
        var entryPath = Path.Combine(frontendDirectory, "index.html");
        await File.WriteAllTextAsync(entryPath,
            "<html><head><title>site</title></head><body>v1</body></html>", cancellationToken);

        var provider = new FurionRootMountFileProvider(testContext.Registry, testContext.Bus, options: testContext.Options);
        var fallback = new FurionRootMountFallback(provider, testContext.Options);
        fallback.Synchronize();

        var first = await InvokeRootFallbackAsync(fallback, "/deep/one", string.Empty);
        var second = await InvokeRootFallbackAsync(fallback, "/deep/two", string.Empty);
        await Assert.That(second).IsEqualTo(first);
        await Assert.That(fallback.InjectionCount).IsEqualTo(1);
        await Assert.That(fallback.HasCachedEntry).IsTrue();

        fallback.Synchronize();
        await Assert.That(fallback.HasCachedEntry).IsFalse();

        var otherBase = await InvokeRootFallbackAsync(fallback, "/deep/three", "/market");
        await Assert.That(otherBase).Contains("<base href=\"/market/\">");
        await Assert.That(fallback.InjectionCount).IsEqualTo(2);

        await File.WriteAllTextAsync(entryPath,
            "<html><head><title>site</title></head><body>longer-content</body></html>", cancellationToken);
        var changed = await InvokeRootFallbackAsync(fallback, "/deep/four", "/market");
        await Assert.That(changed).Contains("longer-content");
        await Assert.That(fallback.InjectionCount).IsEqualTo(3);
    }

    /// <summary>
    /// 验证根槽静态页面直出时注入宿主根基地址
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task StaticLocalePage_InjectsRootBase(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(RootManifest("site"));
        var frontendDirectory = Path.Combine(testContext.Storage.GetInstallPath("site"), "wwwroot");
        var localeDirectory = Path.Combine(frontendDirectory, "zh-CN");
        Directory.CreateDirectory(localeDirectory);
        await File.WriteAllTextAsync(Path.Combine(localeDirectory, "index.html"),
            "<html><head><title>site</title></head><body><link rel=\"stylesheet\" href=\"./_next/static/css/app.css\"></body></html>", cancellationToken);

        var rootProvider = new FurionRootMountFileProvider(testContext.Registry, testContext.Bus, options: testContext.Options);
        var htmlProvider = new FurionPluginHtmlBaseFileProvider(rootProvider, testContext.Registry, testContext.Options,
            new HttpContextAccessor(), slot: FurionPluginMountSlot.Root);

        var file = htmlProvider.GetFileInfo("zh-CN/index.html");
        using var stream = file.CreateReadStream();
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var html = await reader.ReadToEndAsync(cancellationToken);

        await Assert.That(html).Contains("<base href=\"/\">");
        await Assert.That(html).Contains("<meta name=\"furion-route-prefix\" content=\"/furion\">");
        await Assert.That(html).Contains("./_next/static/css/app.css");
    }

    /// <summary>
    /// 调用根槽深链回退并读取响应正文
    /// </summary>
    /// <param name="fallback">根槽深链回退</param>
    /// <param name="path">请求路径</param>
    /// <param name="pathBase">请求路径基址</param>
    /// <returns>响应正文</returns>
    /// <exception cref="InvalidOperationException">回退未返回入口页时抛出</exception>
    private static async Task<string> InvokeRootFallbackAsync(FurionRootMountFallback fallback, string path, string pathBase)
    {
        var context = new DefaultHttpContext
        {
            Request = { Method = HttpMethods.Get, Path = path, PathBase = pathBase },
            Response = { Body = new MemoryStream() }
        };
        context.Request.Headers.Accept = "text/html";

        await fallback.InvokeAsync(context, _ => throw new InvalidOperationException("The fallback must serve the entry page."));
        return Encoding.UTF8.GetString(((MemoryStream)context.Response.Body).ToArray());
    }

    /// <summary>
    /// 构建根前端清单
    /// </summary>
    /// <param name="id">插件标识</param>
    /// <param name="shape">插件形态，默认前端</param>
    /// <param name="cachePolicy">缓存策略，默认空</param>
    /// <param name="rewritePaths">根路径改写声明，默认空</param>
    /// <returns>根前端清单</returns>
    private static FurionPluginManifest RootManifest(string id, FurionPluginShape shape = FurionPluginShape.Frontend,
        string? cachePolicy = null, IReadOnlyList<string>? rewritePaths = null) => new()
        {
            Id = id,
            Name = id,
            Version = "1.0.0",
            Shape = shape,
            Entry = shape is FurionPluginShape.InProcess ? id + ".dll" : null,
            Frontend = new FurionPluginFrontend
            {
                Path = "wwwroot",
                Entry = "index.html",
                CachePolicy = cachePolicy,
                RewritePaths = rewritePaths ?? []
            },
            MountAt = FurionPluginMountSlot.Root
        };

    /// <summary>
    /// 验证根前端字段 JSON 往返保留
    /// </summary>
    [Test]
    public async Task Parse_RootMountField_RoundTrips()
    {
        var manifest = RootManifest("site");

        var parsed = FurionPluginManifestParser.Parse(JsonSerializer.Serialize(manifest));

        await Assert.That(parsed.MountAt).IsEqualTo(FurionPluginMountSlot.Root);
    }

    /// <summary>
    /// 验证根前端声明缺失前端资源时收集校验错误
    /// </summary>
    [Test]
    public async Task Validate_RootMountWithoutFrontend_CollectsError()
    {
        var manifest = new FurionPluginManifest { Id = "site", Name = "site", Version = "1.0.0", MountAt = FurionPluginMountSlot.Root };

        var errors = FurionPluginManifestParser.Validate(manifest);

        await Assert.That(errors).Contains(error => error.Contains("frontend", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// 验证合法根前端声明通过校验
    /// </summary>
    [Test]
    public async Task Validate_RootMountWithFrontend_Passes() => await Assert.That(FurionPluginManifestParser.Validate(RootManifest("site"))).IsEmpty();

    /// <summary>
    /// 验证根前端占位异常工厂
    /// </summary>
    [Test]
    public async Task RootMountOccupied_ExceptionFactory()
    {
        var exception = FurionPluginOperationException.RootMountOccupied("site");

        await Assert.That(exception.Code).IsEqualTo("plugin.root_mount_occupied");
        await Assert.That(exception.Message).Contains("site");
    }

    /// <summary>
    /// 验证安装根前端插件后占位缓存生效
    /// </summary>
    [Test]
    public async Task Install_RootMount_SetsActiveOccupier()
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(RootManifest("a"));

        await Assert.That(testContext.Registry.ActiveRootMountPluginId).IsEqualTo("a");
    }

    /// <summary>
    /// 验证第二根前端安装被拒绝并携带占位者
    /// </summary>
    [Test]
    public async Task Install_SecondRootMount_ThrowsRootMountOccupied()
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(RootManifest("a"));

        var exception = (await Assert.That(async () => await testContext.InstallAsync(RootManifest("b"))).ThrowsExactly<FurionPluginOperationException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.root_mount_occupied");
        await Assert.That(exception.Message).Contains("a");
    }

    /// <summary>
    /// 验证不激活安装第二根前端放行且启用期被拒绝
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Enable_SecondRootMount_ThrowsRootMountOccupied(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(RootManifest("a"));
        await testContext.InstallAsync(RootManifest("b"), new FurionInstallOptions { ActivateAfterInstall = false, ChannelTrusted = true });

        var exception = (await Assert.That(async () => await testContext.Registry.EnableAsync("b", cancellationToken)).ThrowsExactly<FurionPluginOperationException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.root_mount_occupied");
        await Assert.That(testContext.Registry.ActiveRootMountPluginId).IsEqualTo("a");

        await testContext.Registry.UninstallAsync("a", cancellationToken: cancellationToken);
        var enabled = await testContext.Registry.EnableAsync("b", cancellationToken);
        await Assert.That((await Assert.That(enabled).HasSingleItem())!.State).IsEqualTo(FurionPluginState.Enabled);
        await Assert.That(testContext.Registry.ActiveRootMountPluginId).IsEqualTo("b");
    }

    /// <summary>
    /// 验证卸载占位者释放根地址
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Uninstall_ReleasesOccupancy(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(RootManifest("a"));

        await testContext.Registry.UninstallAsync("a", cancellationToken: cancellationToken);
        await Assert.That(testContext.Registry.ActiveRootMountPluginId).IsNull();

        await testContext.InstallAsync(RootManifest("b"));
        await Assert.That(testContext.Registry.ActiveRootMountPluginId).IsEqualTo("b");
    }

    /// <summary>
    /// 验证禁用占位者释放根地址
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Disable_ReleasesOccupancy(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(RootManifest("a"));

        await testContext.Registry.DisableAsync("a", cancellationToken: cancellationToken);
        await Assert.That(testContext.Registry.ActiveRootMountPluginId).IsNull();

        await testContext.InstallAsync(RootManifest("b"));
        await Assert.That(testContext.Registry.ActiveRootMountPluginId).IsEqualTo("b");
    }

    /// <summary>
    /// 验证预存启用根前端记录经装载路径命中占位缓存
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Load_PersistedRootMount_SetsActiveOccupier(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.Store.SaveAsync(new FurionPluginRecord { PluginId = "site", Manifest = RootManifest("site"), State = FurionPluginState.Enabled, InstallPath = "p", InstalledAtUtc = DateTimeOffset.UtcNow }, cancellationToken);

        await testContext.Registry.InitializeAsync(cancellationToken);

        await Assert.That(testContext.Registry.ActiveRootMountPluginId).IsEqualTo("site");
    }

    /// <summary>
    /// 验证同插件升级不受互斥约束
    /// </summary>
    [Test]
    public async Task Upgrade_SameRootMount_Allowed()
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(RootManifest("a"));

        var records = await testContext.InstallAsync(RootManifest("a"), new FurionInstallOptions { ReplaceExisting = true, ActivateAfterInstall = true, ChannelTrusted = true });

        await Assert.That((await Assert.That(records).HasSingleItem())!.PluginId).IsEqualTo("a");
        await Assert.That(testContext.Registry.ActiveRootMountPluginId).IsEqualTo("a");
    }

    /// <summary>
    /// 验证带运行时的根前端安装后计入占位
    /// </summary>
    [Test]
    public async Task Install_RuntimeRootMount_Occupies()
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(RootManifest("a", FurionPluginShape.InProcess));
        await Assert.That(testContext.Registry.ActiveRootMountPluginId).IsEqualTo("a");

        var exception = (await Assert.That(async () => await testContext.InstallAsync(RootManifest("b"))).ThrowsExactly<FurionPluginOperationException>())!;
        await Assert.That(exception.Code).IsEqualTo("plugin.root_mount_occupied");
    }

    /// <summary>
    /// 验证只安装未启用的根前端记录不占位
    /// </summary>
    /// <remarks>
    /// 启动激活只处理已启用记录，只安装未启用的记录不会在重启后占用根槽位。
    /// </remarks>
    [Test]
    public async Task Install_InstalledButNotEnabledRootMountRecord_DoesNotOccupySlot()
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(RootManifest("b"), new FurionInstallOptions { ActivateAfterInstall = false, ChannelTrusted = true });

        await testContext.InstallAsync(RootManifest("c"));

        await Assert.That(testContext.Registry.ActiveRootMountPluginId).IsEqualTo("c");
    }

    /// <summary>
    /// 验证待重启台账条目本身不构成根前端占位
    /// </summary>
    /// <remarks>
    /// 占位只看注册中心里已启用的记录，台账里没有对应记录的条目被忽略。
    /// </remarks>
    [Test]
    public async Task Install_PendingLedgerEntriesWithoutRecord_DoNotOccupy()
    {
        using var testContext = new RegistryTestContext();
        testContext.Ledger.RegisterRestart("ghost", "1.0.0", FurionDefaults.PendingRestartReasonUnload);
        testContext.Ledger.RegisterRestart("ghost2", "1.0.0", FurionDefaults.PendingRestartReasonDisable);

        await testContext.InstallAsync(RootManifest("c"));

        await Assert.That(testContext.Registry.ActiveRootMountPluginId).IsEqualTo("c");
    }

    /// <summary>
    /// 验证占位者前端资源目录缺失时根文件提供器交回宿主
    /// </summary>
    [Test]
    public async Task Provider_OccupierWithoutFrontendDirectory_ReturnsNotFound()
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(RootManifest("site"));
        var provider = new FurionRootMountFileProvider(testContext.Registry, testContext.Bus);

        await Assert.That(testContext.Registry.ActiveRootMountPluginId).IsEqualTo("site");
        await Assert.That(provider.GetFileInfo("index.html").Exists).IsFalse();
        await Assert.That(provider.GetDirectoryContents("").Exists).IsFalse();
        await Assert.That(provider.CachedPluginId).IsNull();
    }

    /// <summary>
    /// 验证活跃根前端记录缺失前端资源声明时根文件提供器交回宿主
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Provider_RootMountRecordWithoutFrontendDeclaration_ReturnsNotFound(CancellationToken cancellationToken)
    {
        var store = new FurionInMemoryPluginStore();
        await store.SaveAsync(new FurionPluginRecord
        {
            PluginId = "site",
            Manifest = new FurionPluginManifest { Id = "site", Name = "site", Version = "1.0.0", MountAt = FurionPluginMountSlot.Root },
            State = FurionPluginState.Enabled,
            InstallPath = string.Empty,
            InstalledAtUtc = DateTimeOffset.UnixEpoch
        }, cancellationToken);
        using var testContext = new RegistryTestContext(store: store);
        await ((IFurionPluginRegistryLifecycle)testContext.Registry).InitializeAsync(cancellationToken);
        var provider = new FurionRootMountFileProvider(testContext.Registry, testContext.Bus);

        await Assert.That(testContext.Registry.ActiveRootMountPluginId).IsEqualTo("site");
        await Assert.That(provider.GetFileInfo("index.html").Exists).IsFalse();
        await Assert.That(provider.GetDirectoryContents("").Exists).IsFalse();
        await Assert.That(provider.CachedPluginId).IsNull();
    }

    /// <summary>
    /// 验证根文件提供器服务占位者前端资源
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Provider_ServesRootMountFiles(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        var manifest = RootManifest("site");
        await using var package = TestHelpers.Package(("furion-plugin.json", JsonSerializer.Serialize(manifest)), ("wwwroot/index.html", "<h1>hi</h1>"));
        await testContext.Registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = true, ChannelTrusted = true }, cancellationToken: cancellationToken);
        var provider = new FurionRootMountFileProvider(testContext.Registry, testContext.Bus);

        var file = provider.GetFileInfo("index.html");
        var contents = provider.GetDirectoryContents("");

        await Assert.That(file.Exists).IsTrue();
        using var reader = new StreamReader(file.CreateReadStream());
        await Assert.That(await reader.ReadToEndAsync(cancellationToken)).IsEqualTo("<h1>hi</h1>");
        await Assert.That(contents.Exists).IsTrue();
        await Assert.That(provider.CachedPluginId).IsEqualTo("site");
        await Assert.That(provider.Watch("*")).IsSameReferenceAs(NullChangeToken.Singleton);
    }

    /// <summary>
    /// 验证根槽不外发构建残留与部署配置
    /// </summary>
    /// <remarks>
    /// 根槽匿名可读且以 application/octet-stream 服务未知后缀。
    /// 插件把编译输出整目录拷进前端目录时，appsettings、符号、映射与 .env 同样不得下载。
    /// 判定口径与插件槽、管理槽共用同一份外发策略。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RootMount_DoesNotServeDeniedAssetExtensions(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        var manifest = RootManifest("site");
        await using var package = TestHelpers.Package(
            ("furion-plugin.json", JsonSerializer.Serialize(manifest)),
            ("wwwroot/index.html", "<h1>hi</h1>"),
            ("wwwroot/app.js", "console.log(1)"),
            ("wwwroot/MyPlugin.pdb", "pdb"),
            ("wwwroot/appsettings.json", "{}"),
            ("wwwroot/.env", "SECRET=1"),
            ("wwwroot/app.js.map", "{}"),
            ("wwwroot/app.js.map.br", "br"));
        await testContext.Registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = true, ChannelTrusted = true }, cancellationToken: cancellationToken);
        var provider = new FurionRootMountFileProvider(testContext.Registry, testContext.Bus);

        await Assert.That(provider.GetFileInfo("index.html").Exists).IsTrue();
        await Assert.That(provider.GetFileInfo("app.js").Exists).IsTrue();
        foreach (var denied in new[] { "MyPlugin.pdb", "appsettings.json", ".env", "app.js.map", "app.js.map.br" })
        {
            await Assert.That(provider.GetFileInfo(denied).Exists).IsFalse().Because($"root mount must not serve '{denied}'");
        }

        await Assert.That(provider.GetDirectoryContents("").Exists).IsTrue();
    }

    /// <summary>
    /// 验证根前端静态资源不遮蔽宿主端点首段，其余段照常提供
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Provider_HostRouteSegment_IsNotShadowedByRootAssets(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        var manifest = RootManifest("site");
        await using var package = TestHelpers.Package(
            ("furion-plugin.json", JsonSerializer.Serialize(manifest)),
            ("wwwroot/index.html", "x"),
            ("wwwroot/orders/index.html", "x"),
            ("wwwroot/catalog/index.html", "x"));
        await testContext.Registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = true, ChannelTrusted = true }, cancellationToken: cancellationToken);
        var provider = new FurionRootMountFileProvider(testContext.Registry, testContext.Bus, [new SingleRouteSource("/orders")]);

        await Assert.That(provider.GetFileInfo("index.html").Exists).IsTrue();
        await Assert.That(provider.GetFileInfo("orders/index.html").Exists).IsFalse();
        await Assert.That(provider.GetFileInfo("catalog/index.html").Exists).IsTrue();
    }

    /// <summary>
    /// 只暴露一条路由的端点数据源假件
    /// </summary>
    /// <remarks>
    /// 继承 <see cref="EndpointDataSource" />，固定返回一条按模板解析的路由。
    /// 变化令牌永不触发。
    /// </remarks>
    /// <param name="pattern">路由模板</param>
    private sealed class SingleRouteSource(string pattern) : EndpointDataSource
    {
        /// <inheritdoc />
        public override IReadOnlyList<Endpoint> Endpoints { get; } =
            [new RouteEndpoint(static _ => Task.CompletedTask, RoutePatternFactory.Parse(pattern), 0, new EndpointMetadataCollection(), "single-route")];

        /// <inheritdoc />
        public override IChangeToken GetChangeToken() => NullChangeToken.Singleton;
    }

    /// <summary>
    /// 验证无占位时根文件提供器全部交回宿主
    /// </summary>
    [Test]
    public async Task Provider_NoOccupier_ReturnsNotFound()
    {
        using var testContext = new RegistryTestContext();
        var provider = new FurionRootMountFileProvider(testContext.Registry, testContext.Bus);

        await Assert.That(provider.GetFileInfo("index.html").Exists).IsFalse();
        await Assert.That(provider.GetDirectoryContents("").Exists).IsFalse();
        await Assert.That(provider.CachedPluginId).IsNull();
    }

    /// <summary>
    /// 验证卸载事件驱逐占位者缓存
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Provider_UninstallEvent_EvictsCache(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        var manifest = RootManifest("site");
        await using var package = TestHelpers.Package(("furion-plugin.json", JsonSerializer.Serialize(manifest)), ("wwwroot/index.html", "x"));
        await testContext.Registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = true, ChannelTrusted = true }, cancellationToken: cancellationToken);
        var provider = new FurionRootMountFileProvider(testContext.Registry, testContext.Bus);
        await Assert.That(provider.GetFileInfo("index.html").Exists).IsTrue();
        await Assert.That(provider.CachedPluginId).IsEqualTo("site");

        await testContext.Registry.UninstallAsync("site", cancellationToken: cancellationToken);

        await Assert.That(provider.CachedPluginId).IsNull();
        await Assert.That(provider.GetFileInfo("index.html").Exists).IsFalse();
    }

    /// <summary>
    /// 验证禁用事件同款驱逐占位者缓存且根资产不可访问
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Provider_DisableEvent_EvictsCacheAndHidesAssets(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        var manifest = RootManifest("site");
        await using var package = TestHelpers.Package(("furion-plugin.json", JsonSerializer.Serialize(manifest)), ("wwwroot/index.html", "x"));
        await testContext.Registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = true, ChannelTrusted = true }, cancellationToken: cancellationToken);
        var provider = new FurionRootMountFileProvider(testContext.Registry, testContext.Bus);
        await Assert.That(provider.GetFileInfo("index.html").Exists).IsTrue();
        await Assert.That(provider.CachedPluginId).IsEqualTo("site");

        await testContext.Registry.DisableAsync("site", null, cancellationToken);

        await Assert.That(provider.CachedPluginId).IsNull();
        await Assert.That(provider.GetFileInfo("index.html").Exists).IsFalse();
        await Assert.That(provider.GetDirectoryContents("").Exists).IsFalse();
        var exception = (await Assert.That(() => provider.Evict(" ")).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("pluginId");
    }

    /// <summary>
    /// 验证穿越与空子路径被拒绝
    /// </summary>
    [Test]
    public async Task Provider_UnsafeOrBlankSubpath_Rejected()
    {
        using var testContext = new RegistryTestContext();
        var provider = new FurionRootMountFileProvider(testContext.Registry, testContext.Bus);

        await Assert.That(provider.GetFileInfo("../evil.txt").Exists).IsFalse();
        await Assert.That(provider.GetFileInfo(" ").Exists).IsFalse();
        await Assert.That(provider.GetDirectoryContents(" ").Exists).IsFalse();
    }

    /// <summary>
    /// 验证注册中心为空时抛出 <see cref="ArgumentNullException" />
    /// </summary>
    [Test]
    public async Task Provider_NullArguments_Throws()
    {
        var exception = (await Assert.That(() => new FurionRootMountFileProvider(null!, new FurionEventBus(NullLogger<FurionEventBus>.Instance))).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("registry");
    }

    /// <summary>
    /// 验证安装、禁用与启用三种状态下的运行时与产物语义
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task StateSemantics_InstalledDisabledEnabled(CancellationToken cancellationToken)
    {
        var host = new TestHelpers.FakePluginHost();
        using var testContext = new RegistryTestContext(host: host);
        var manifest = TestHelpers.Manifest("demo");

        await testContext.InstallAsync(manifest, new FurionInstallOptions { ActivateAfterInstall = false, ChannelTrusted = true });
        await Assert.That(host.Activated).IsEmpty();
        await Assert.That(testContext.Registry.Find("demo")!.State).IsEqualTo(FurionPluginState.Installed);
        var installPath = testContext.Registry.Find("demo")!.InstallPath;
        await Assert.That(Directory.Exists(installPath)).IsTrue();
        await File.WriteAllTextAsync(Path.Combine(installPath, "marker.txt"), "x", cancellationToken);

        await testContext.Registry.EnableAsync("demo", cancellationToken);
        await Assert.That((await Assert.That(host.Activated).HasSingleItem())!).IsEqualTo("demo");
        await Assert.That(testContext.Registry.Find("demo")!.State).IsEqualTo(FurionPluginState.Enabled);

        await testContext.Registry.DisableAsync("demo", cancellationToken: cancellationToken);
        await Assert.That((await Assert.That(host.Deactivated).HasSingleItem())!).IsEqualTo("demo");
        await Assert.That(testContext.Registry.Find("demo")!.State).IsEqualTo(FurionPluginState.Disabled);
        await Assert.That(Directory.Exists(installPath)).IsTrue();
        await Assert.That(File.Exists(Path.Combine(installPath, "marker.txt"))).IsTrue();

        await testContext.Registry.EnableAsync("demo", cancellationToken);
        await Assert.That(host.Activated).Count().IsEqualTo(2);
        await Assert.That(testContext.Registry.Find("demo")!.State).IsEqualTo(FurionPluginState.Enabled);
        await Assert.That(File.Exists(Path.Combine(installPath, "marker.txt"))).IsTrue();

        await testContext.Registry.UninstallAsync("demo", cancellationToken: cancellationToken);
        await testContext.Registry.DrainReclamationsAsync("demo", cancellationToken);
        await Assert.That(testContext.Registry.Find("demo")).IsNull();
        await Assert.That(Directory.Exists(installPath)).IsFalse();
    }
}
