// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Plugins.Registry.Events;
using Furion.Plugins.Storage;
using Furion.Web.Frontend;
using System.Collections.Concurrent;

namespace Furion.Tests;

/// <summary>
/// 前端挂载文件提供器的路径解析测试
/// </summary>
/// <remarks>
/// 覆盖根缓存驱逐、文件与目录解析与 basePath 作用域。
/// 覆盖 SPA 深链接回退、路径穿越与缺失拒绝。
/// </remarks>
public sealed class FurionPluginMountFileProviderTests
{
    /// <summary>
    /// 验证空注册中心抛出参数空异常
    /// </summary>
    [Test]
    public async Task Ctor_NullRegistry_ThrowsArgumentNullException()
    {
        using var testContext = new RegistryTestContext();
        var exception = (await Assert.That(() => new FurionPluginMountFileProvider(null!, testContext.Bus, testContext.Admin)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("registry");
        var exception2 = (await Assert.That(() => new FurionPluginMountFileProvider(testContext.Registry, null!, testContext.Admin)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception2.ParamName).IsEqualTo("eventBus");
        var exception3 = (await Assert.That(() => new FurionPluginMountFileProvider(testContext.Registry, testContext.Bus, null!)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception3.ParamName).IsEqualTo("admin");
    }

    /// <summary>
    /// 验证缓存里的根被并发释放后按缓存缺失重建，不把异常抛给在途请求
    /// </summary>
    /// <remarks>
    /// 卸载会把物理根释放掉，此时仍持有旧引用的请求会调用已释放的提供器。
    /// 解析入口必须把已释放的根当成缓存缺失并重建，读文件因此仍然成功。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task GetFileInfo_CachedRootDisposed_RecreatesWithoutThrowing(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(FrontendManifest());
        var root = Path.Combine(testContext.Storage.GetInstallPath("demo"), "wwwroot");
        Directory.CreateDirectory(root);
        await File.WriteAllTextAsync(Path.Combine(root, "index.html"), "<html>", cancellationToken);
        var provider = new FurionPluginMountFileProvider(testContext.Registry, testContext.Bus, testContext.Admin);
        await Assert.That(provider.GetFileInfo("demo/index.html").Exists).IsTrue();

        var roots = (ConcurrentDictionary<string, FurionPluginFrontendRoot>)typeof(FurionPluginMountFileProvider)
            .GetField("_roots", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(provider)!;
        roots["demo"].Dispose();

        await Assert.That(provider.GetFileInfo("demo/index.html").Exists).IsTrue();
        await Assert.That(provider.CachedRootCount).IsEqualTo(1);
        await Assert.That(roots["demo"].IsDisposed).IsFalse();
    }

    /// <summary>
    /// 验证卸载事件主动驱逐根缓存
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task UninstalledEvent_EvictsCachedRoot(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(FrontendManifest());
        var root = Path.Combine(testContext.Storage.GetInstallPath("demo"), "wwwroot");
        Directory.CreateDirectory(root);
        await File.WriteAllTextAsync(Path.Combine(root, "index.html"), "<html>", cancellationToken);
        var provider = new FurionPluginMountFileProvider(testContext.Registry, testContext.Bus, testContext.Admin);
        await Assert.That(provider.GetFileInfo("demo/index.html").Exists).IsTrue();
        await Assert.That(provider.CachedRootCount).IsEqualTo(1);
        await testContext.Bus.PublishAsync(new FurionPluginUninstalledEvent("demo", "1.0.0", true, null), cancellationToken);
        await Assert.That(provider.CachedRootCount).IsEqualTo(0);
    }

    /// <summary>
    /// 验证空与空白子路径按提供器契约回退未找到
    /// </summary>
    [Test]
    public async Task GetFileInfo_BlankSubpath_ReturnsNotFound()
    {
        using var testContext = new RegistryTestContext();
        var provider = new FurionPluginMountFileProvider(testContext.Registry, testContext.Bus, testContext.Admin);

        await Assert.That(provider.GetFileInfo("").Exists).IsFalse();
        await Assert.That(provider.GetFileInfo(" ").Exists).IsFalse();
        await Assert.That(provider.GetDirectoryContents("").Exists).IsFalse();
        await Assert.That(provider.GetDirectoryContents(" ").Exists).IsFalse();
    }

    /// <summary>
    /// 验证已装管理控制台时，根路径空串与斜杠回退入口页，单段控制台路由回退入口页，多段路径与带扩展名缺失不回退
    /// </summary>
    /// <remarks>
    /// 多段路径不回退到控制台入口页。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task GetFileInfo_RootPath_WithAdmin_ServesEntry(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(new FurionPluginManifest
        {
            Id = "studio",
            Name = "控制台",
            Version = "1.0.0",
            Shape = FurionPluginShape.Frontend,
            MountAt = FurionPluginMountSlot.Admin,
            Frontend = new FurionPluginFrontend { Path = "wwwroot", Entry = "index.html" }
        });
        var root = Path.Combine(testContext.Storage.GetInstallPath("studio"), "wwwroot");
        Directory.CreateDirectory(root);
        await File.WriteAllTextAsync(Path.Combine(root, "index.html"), "<html>", cancellationToken);
        var provider = new FurionPluginMountFileProvider(testContext.Registry, testContext.Bus, testContext.Admin);

        await Assert.That(provider.GetFileInfo("").Exists).IsTrue();
        await Assert.That(provider.GetFileInfo("").Name).IsEqualTo("index.html");
        await Assert.That(provider.GetFileInfo("/").Exists).IsTrue();
        await Assert.That(provider.GetFileInfo("/").Name).IsEqualTo("index.html");
        await Assert.That(provider.GetDirectoryContents("").Exists).IsTrue();
        await Assert.That(provider.GetDirectoryContents("/").Exists).IsTrue();

        await Assert.That(provider.GetFileInfo("login").Exists).IsTrue();
        await Assert.That(provider.GetFileInfo("login").Name).IsEqualTo("index.html");
        await Assert.That(provider.GetFileInfo("missing.css").Exists).IsFalse();
        await Assert.That(provider.GetFileInfo("some/deep-route").Exists).IsFalse();
        await Assert.That(provider.GetFileInfo("static/app.js").Exists).IsFalse();
    }

    /// <summary>
    /// 验证未安装插件、未声明前端与穿越路径返回未找到
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task GetFileInfo_UninstalledNoDeclarationOrTraversal_ReturnsNotFound(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(TestHelpers.Manifest("plain"));
        await testContext.InstallAsync(FrontendManifest());
        var root = Path.Combine(testContext.Storage.GetInstallPath("demo"), "wwwroot");
        Directory.CreateDirectory(root);
        await File.WriteAllTextAsync(Path.Combine(root, "index.html"), "<html>", cancellationToken);
        var provider = new FurionPluginMountFileProvider(testContext.Registry, testContext.Bus, testContext.Admin);
        await Assert.That(provider.GetFileInfo("ghost/index.html").Exists).IsFalse();
        await Assert.That(provider.GetFileInfo("plain/index.html").Exists).IsFalse();
        await Assert.That(provider.GetFileInfo("demo/../secret.txt").Exists).IsFalse();
        await Assert.That(provider.GetFileInfo("demo/C:/x.txt").Exists).IsFalse();
    }

    /// <summary>
    /// 验证未声明前端但含 wwwroot 的插件按约定提供静态资源，且不做无扩展名深链接回退
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task GetFileInfo_WwwrootConvention_ServesAssetsWithoutDeepLinkFallback(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(TestHelpers.Manifest("mvc-demo"));
        var root = Path.Combine(testContext.Storage.GetInstallPath("mvc-demo"), "wwwroot");
        Directory.CreateDirectory(root);
        await File.WriteAllTextAsync(Path.Combine(root, "app.css"), "body { }", cancellationToken);
        var provider = new FurionPluginMountFileProvider(testContext.Registry, testContext.Bus, testContext.Admin);

        var file = provider.GetFileInfo("mvc-demo/app.css");
        await Assert.That(file.Exists).IsTrue();
        await Assert.That(file.Name).IsEqualTo("app.css");
        await Assert.That(provider.GetDirectoryContents("mvc-demo").Exists).IsTrue();
        await Assert.That(provider.GetFileInfo("mvc-demo/deep-route").Exists).IsFalse();
    }

    /// <summary>
    /// 验证有效文件与目录内容解析
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task GetFileInfoAndDirectoryContents_ResolveFiles(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(FrontendManifest());
        var root = Path.Combine(testContext.Storage.GetInstallPath("demo"), "wwwroot");
        Directory.CreateDirectory(Path.Combine(root, "js"));
        await File.WriteAllTextAsync(Path.Combine(root, "index.html"), "<html>", cancellationToken);
        await File.WriteAllTextAsync(Path.Combine(root, "app.js"), "console.log(1);", cancellationToken);
        var provider = new FurionPluginMountFileProvider(testContext.Registry, testContext.Bus, testContext.Admin);
        var file = provider.GetFileInfo("demo/index.html");
        await Assert.That(file.Exists).IsTrue();
        await Assert.That(file.Name).IsEqualTo("index.html");
        await Assert.That(provider.GetFileInfo("demo/app.js").Exists).IsTrue();
        var directory = provider.GetDirectoryContents("demo");
        await Assert.That(directory.Exists).IsTrue();
        await Assert.That(directory).Contains(static item => item.Name == "index.html");
        await Assert.That(provider.GetDirectoryContents("demo/js").Exists).IsTrue();
        await Assert.That(provider.GetDirectoryContents("ghost").Exists).IsFalse();
    }

    /// <summary>
    /// 验证资源目录缺失时按未找到处理
    /// </summary>
    [Test]
    public async Task GetFileInfo_MissingDirectory_ReturnsNotFound()
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(FrontendManifest());
        var provider = new FurionPluginMountFileProvider(testContext.Registry, testContext.Bus, testContext.Admin);
        await Assert.That(provider.GetFileInfo("demo/index.html").Exists).IsFalse();
        await Assert.That(provider.GetDirectoryContents("demo").Exists).IsFalse();
    }

    /// <summary>
    /// 验证目录浏览与变更监视禁用
    /// </summary>
    [Test]
    public async Task Watch_ReturnsNullChangeToken()
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(FrontendManifest());
        var provider = new FurionPluginMountFileProvider(testContext.Registry, testContext.Bus, testContext.Admin);
        await Assert.That(provider.Watch("demo/**/*.*")).IsTypeOf<NullChangeToken>();
    }

    /// <summary>
    /// 验证升级换根后按新资源目录解析
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task GetFileInfo_UpgradeChangesRoot(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var environment = new TestHelpers.FakeEnvironment(directory);
            using (var testContext = new RegistryTestContext(tempDirectory: directory, store: new FurionFileSystemPluginStore(new FurionOptions(), environment)))
            {
                await testContext.InstallAsync(FrontendManifest("wwwroot"));
                var root = Path.Combine(testContext.Storage.GetInstallPath("demo"), "wwwroot");
                Directory.CreateDirectory(root);
                await File.WriteAllTextAsync(Path.Combine(root, "index.html"), "v1", cancellationToken);
                var provider = new FurionPluginMountFileProvider(testContext.Registry, testContext.Bus, testContext.Admin);
                await Assert.That(provider.GetFileInfo("demo/index.html").Exists).IsTrue();
                await testContext.InstallAsync(FrontendManifest("dist"), new FurionInstallOptions { ReplaceExisting = true });
                var newRoot = Path.Combine(testContext.Storage.GetInstallPath("demo"), "dist");
                Directory.CreateDirectory(newRoot);
                await File.WriteAllTextAsync(Path.Combine(newRoot, "index.html"), "v2", cancellationToken);
                var upgraded = provider.GetFileInfo("demo/index.html");
                await Assert.That(upgraded.Exists).IsTrue();
                using (var reader = new StreamReader(upgraded.CreateReadStream()))
                {
                    await Assert.That(reader.ReadToEnd()).IsEqualTo("v2");
                }
            }
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证禁用即释放，根缓存驱逐且前端资产不可访问
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Disabled_EvictsCachedRootAndHidesAssets(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(FrontendManifest());
        var root = Path.Combine(testContext.Storage.GetInstallPath("demo"), "wwwroot");
        Directory.CreateDirectory(root);
        await File.WriteAllTextAsync(Path.Combine(root, "index.html"), "<html>", cancellationToken);
        var provider = new FurionPluginMountFileProvider(testContext.Registry, testContext.Bus, testContext.Admin);
        await Assert.That(provider.GetFileInfo("demo/index.html").Exists).IsTrue();
        await Assert.That(provider.CachedRootCount).IsEqualTo(1);

        await testContext.Registry.DisableAsync("demo", null, cancellationToken);

        await Assert.That(provider.CachedRootCount).IsEqualTo(0);
        await Assert.That(provider.GetFileInfo("demo/index.html").Exists).IsFalse();
        await Assert.That(provider.GetDirectoryContents("demo").Exists).IsFalse();
        var exception = (await Assert.That(() => provider.Evict(" ")).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("pluginId");
    }

    /// <summary>
    /// 验证无扩展名深链接回退入口页、带扩展名缺失文件如实拒绝
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task GetFileInfo_DeepRoute_FallsBackToEntry(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(FrontendManifest());
        var root = Path.Combine(testContext.Storage.GetInstallPath("demo"), "wwwroot");
        Directory.CreateDirectory(root);
        await File.WriteAllTextAsync(Path.Combine(root, "index.html"), "<html>", cancellationToken);
        var provider = new FurionPluginMountFileProvider(testContext.Registry, testContext.Bus, testContext.Admin);

        var page = provider.GetFileInfo("demo/database-demo");
        await Assert.That(page.Exists).IsTrue();
        await Assert.That(page.Name).IsEqualTo("index.html");
        await Assert.That(provider.GetFileInfo("demo/menu/child").Exists).IsTrue();
        await Assert.That(provider.GetFileInfo("demo/app.js").Exists).IsFalse();

        var evilManifest = new FurionPluginManifest
        {
            Id = "demo",
            Name = "演示",
            Version = "1.0.0",
            Shape = FurionPluginShape.Frontend,
            Frontend = new FurionPluginFrontend { Path = "wwwroot", Entry = "../evil.html" }
        };
        var exception = (await Assert.That(async () => await
            testContext.InstallAsync(evilManifest, new FurionInstallOptions { ReplaceExisting = true })).ThrowsExactly<FurionPluginPackageException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.package.invalid_manifest");
        await Assert.That((IReadOnlyList<string>)exception.Details!).Contains(detail => detail.Contains("Frontend 'entry'", StringComparison.Ordinal));
        await Assert.That(provider.GetFileInfo("demo/database-demo").Exists).IsTrue();
    }

    /// <summary>
    /// 验证 basePath 作用域，子路径命中服务、基路径即根、越界拒绝
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task GetFileInfo_BasePath_ScopesRequests(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(new FurionPluginManifest
        {
            Id = "demo",
            Name = "演示",
            Version = "1.0.0",
            Shape = FurionPluginShape.Frontend,
            Frontend = new FurionPluginFrontend { Path = "wwwroot", Entry = "index.html", BasePath = "console" }
        });
        var root = Path.Combine(testContext.Storage.GetInstallPath("demo"), "wwwroot");
        Directory.CreateDirectory(root);
        await File.WriteAllTextAsync(Path.Combine(root, "index.html"), "<html>", cancellationToken);
        var provider = new FurionPluginMountFileProvider(testContext.Registry, testContext.Bus, testContext.Admin);

        await Assert.That(provider.GetDirectoryContents("demo/console").Exists).IsTrue();
        var page = provider.GetFileInfo("demo/console/database-demo");
        await Assert.That(page.Exists).IsTrue();
        await Assert.That(page.Name).IsEqualTo("index.html");
        await Assert.That(provider.GetFileInfo("demo/other/database-demo").Exists).IsFalse();
        await Assert.That(provider.GetFileInfo("demo/database-demo").Exists).IsFalse();
        await Assert.That(provider.GetDirectoryContents("demo").Exists).IsFalse();
        await Assert.That(provider.GetFileInfo("demo").Exists).IsFalse();
    }

    /// <summary>
    /// 验证已装控制台时卸载插件后其前端深链接返回未找到
    /// </summary>
    /// <remarks>
    /// 卸载后这个路径不回退到控制台入口页。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task GetFileInfo_UninstalledPluginDeepLink_ReturnsNotFoundDespiteAdminMount(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(new FurionPluginManifest
        {
            Id = "studio",
            Name = "控制台",
            Version = "1.0.0",
            Shape = FurionPluginShape.Frontend,
            MountAt = FurionPluginMountSlot.Admin,
            Frontend = new FurionPluginFrontend { Path = "wwwroot", Entry = "index.html" }
        });
        await testContext.InstallAsync(FrontendManifest());
        var adminRoot = Path.Combine(testContext.Storage.GetInstallPath("studio"), "wwwroot");
        Directory.CreateDirectory(adminRoot);
        await File.WriteAllTextAsync(Path.Combine(adminRoot, "index.html"), "<html>console", cancellationToken);
        var pluginRoot = Path.Combine(testContext.Storage.GetInstallPath("demo"), "wwwroot");
        Directory.CreateDirectory(pluginRoot);
        await File.WriteAllTextAsync(Path.Combine(pluginRoot, "index.html"), "<html>demo", cancellationToken);
        var provider = new FurionPluginMountFileProvider(testContext.Registry, testContext.Bus, testContext.Admin);

        var installed = provider.GetFileInfo("demo/home/index");
        await Assert.That(installed.Exists).IsTrue();
        await Assert.That(installed.Name).IsEqualTo("index.html");
        using (var reader = new StreamReader(installed.CreateReadStream()))
        {
            await Assert.That(reader.ReadToEnd()).IsEqualTo("<html>demo");
        }

        await testContext.Registry.UninstallAsync("demo", new FurionUninstallOptions(), cancellationToken);

        await Assert.That(provider.GetFileInfo("demo/home/index").Exists).IsFalse();
        await Assert.That(provider.GetFileInfo("demo").Exists).IsFalse();
        await Assert.That(provider.GetDirectoryContents("demo").Exists).IsFalse();
        await Assert.That(provider.GetFileInfo("login").Exists).IsTrue();
    }

    /// <summary>
    /// 创建前端插件清单
    /// </summary>
    /// <param name="path">资源目录，默认 wwwroot</param>
    /// <returns>插件清单</returns>
    private static FurionPluginManifest FrontendManifest(string path = "wwwroot") => new()
    {
        Id = "demo",
        Name = "演示",
        Version = "1.0.0",
        Shape = FurionPluginShape.Frontend,
        Frontend = new FurionPluginFrontend { Path = path, Entry = "index.html" }
    };
}
