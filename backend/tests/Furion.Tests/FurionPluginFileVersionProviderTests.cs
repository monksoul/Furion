// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Web.Frontend;
using Microsoft.AspNetCore.Mvc.ViewFeatures;

namespace Furion.Tests;

/// <summary>
/// 验证插件静态文件版本提供器的单元测试
/// </summary>
/// <remarks>
/// 插件前缀资产与根前端资产按内容补版本，宿主资产走默认实现。
/// 资产内容变化后补出的版本号随之变化。
/// </remarks>
public sealed class FurionPluginFileVersionProviderTests
{
    /// <summary>
    /// 验证宿主以实例登记原生文件版本提供器时启动仍成功
    /// </summary>
    [Test]
    public async Task InstanceRegisteredFileVersionProvider_IsWrappedOnStartup()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddSingleton<IFileVersionProvider>(new FixedFileVersionProvider());
        builder.AddFurion();
        await using var app = builder.Build();

        var provider = app.Services.GetRequiredService<IFileVersionProvider>();

        await Assert.That(provider).IsTypeOf<FurionPluginFileVersionProvider>();
        await Assert.That(provider.AddFileVersionToPath(default, "/native.txt")).IsEqualTo("native.txt")
            .Because("the plugin wrapper must delegate host paths to the instance-registered native provider.");
    }

    /// <summary>
    /// 固定返回原路径的原生文件版本提供器
    /// </summary>
    private sealed class FixedFileVersionProvider : IFileVersionProvider
    {
        /// <inheritdoc />
        public string AddFileVersionToPath(PathString requestPathBase, string path) => path.TrimStart('/');
    }

    /// <summary>
    /// 验证插件前缀内存在的资产补内容版本
    /// </summary>
    [Test]
    public async Task PluginPrefix_ExistingAsset_AppendsContentVersion()
    {
        using var testContext = new RegistryTestContext();
        var (provider, _) = CreateProvider(testContext);
        var installPath = InstallFrontendPlugin(testContext, "site", rootMount: false);
        WriteAsset(installPath, "app.css", "body{}");

        var result = provider.AddFileVersionToPath(default, "/furion/site/app.css");

        await Assert.That(result).Contains("?v=");
    }

    /// <summary>
    /// 验证根前端资产补内容版本
    /// </summary>
    [Test]
    public async Task RootMount_ExistingAsset_AppendsContentVersion()
    {
        using var testContext = new RegistryTestContext();
        var (provider, _) = CreateProvider(testContext);
        var installPath = InstallFrontendPlugin(testContext, "root-site", rootMount: true);
        WriteAsset(installPath, "app.css", "body{}");

        var result = provider.AddFileVersionToPath(default, "/app.css");

        await Assert.That(result).Contains("?v=");
    }

    /// <summary>
    /// 验证资产内容变化时版本随之变化
    /// </summary>
    [Test]
    public async Task RootMount_AssetContentChanged_ChangesVersion()
    {
        using var testContext = new RegistryTestContext();
        var (provider, _) = CreateProvider(testContext);
        var installPath = InstallFrontendPlugin(testContext, "root-site", rootMount: true);
        WriteAsset(installPath, "app.css", "body{}");
        var first = provider.AddFileVersionToPath(default, "/app.css");

        WriteAsset(installPath, "app.css", "body{color:red}");
        var second = provider.AddFileVersionToPath(default, "/app.css");

        await Assert.That(second).IsNotEqualTo(first);
    }

    /// <summary>
    /// 验证宿主挂载 <c>PathBase</c> 时插件与根前端资产仍补版本
    /// </summary>
    [Test]
    public async Task PathBase_PluginAndRootAssets_AppendVersion()
    {
        using var testContext = new RegistryTestContext();
        var (provider, _) = CreateProvider(testContext);
        var pluginPath = InstallFrontendPlugin(testContext, "site-base", rootMount: false);
        WriteAsset(pluginPath, "app.css", "body{}");
        var rootPath = InstallFrontendPlugin(testContext, "root-base", rootMount: true);
        WriteAsset(rootPath, "root.css", "body{}");

        var plugin = provider.AddFileVersionToPath("/app", "/app/furion/site-base/app.css");
        var root = provider.AddFileVersionToPath("/app", "/app/root.css");

        await Assert.That(plugin).Contains("?v=");
        await Assert.That(root).Contains("?v=");
    }

    /// <summary>
    /// 验证既非插件前缀也非根前端的资产走默认实现
    /// </summary>
    [Test]
    public async Task HostAsset_FallsBackToInnerProvider()
    {
        using var testContext = new RegistryTestContext();
        var (provider, _) = CreateProvider(testContext);

        var result = provider.AddFileVersionToPath(default, "/host.css");

        await Assert.That(result).IsEqualTo("/host.css?fallback=1");
    }

    /// <summary>
    /// 验证同一资产重复调用返回稳定版本号
    /// </summary>
    [Test]
    public async Task CachedVersion_RepeatedCalls_AreStable()
    {
        using var testContext = new RegistryTestContext();
        var (provider, _) = CreateProvider(testContext);
        var installPath = InstallFrontendPlugin(testContext, "site-cache", rootMount: false);
        WriteAsset(installPath, "app.css", "body{}");

        var first = provider.AddFileVersionToPath(default, "/furion/site-cache/app.css");
        var second = provider.AddFileVersionToPath(default, "/furion/site-cache/app.css");

        await Assert.That(second).IsEqualTo(first);
        await Assert.That(first).Contains("?v=");
    }

    /// <summary>
    /// 验证资产消失后回退默认实现且不留陈旧版本
    /// </summary>
    [Test]
    public async Task MissingAsset_EvictsCachedVersion_AndFallsBack()
    {
        using var testContext = new RegistryTestContext();
        var (provider, _) = CreateProvider(testContext);
        var installPath = InstallFrontendPlugin(testContext, "site-evict", rootMount: false);
        var file = Path.Combine(installPath, "wwwroot", "app.css");
        WriteAsset(installPath, "app.css", "body{}");
        _ = provider.AddFileVersionToPath(default, "/furion/site-evict/app.css");

        File.Delete(file);
        var result = provider.AddFileVersionToPath(default, "/furion/site-evict/app.css");

        await Assert.That(result).IsEqualTo("/furion/site-evict/app.css?fallback=1");
    }

    /// <summary>
    /// 构建版本提供器
    /// </summary>
    /// <param name="testContext">注册中心测试夹具</param>
    /// <returns>版本提供器与默认实现</returns>
    private static (IFileVersionProvider Provider, FallbackVersionProvider Inner) CreateProvider(RegistryTestContext testContext)
    {
        var inner = new FallbackVersionProvider();
        var pluginProvider = new FurionPluginMountFileProvider(testContext.Registry, testContext.Bus, testContext.Admin);
        var rootProvider = new FurionRootMountFileProvider(testContext.Registry, testContext.Bus);
        return (new FurionPluginFileVersionProvider(inner, pluginProvider, rootProvider), inner);
    }

    /// <summary>
    /// 安装纯前端插件并返回安装目录
    /// </summary>
    /// <param name="testContext">注册中心测试夹具</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="rootMount">是否挂在宿主根地址</param>
    /// <returns>插件安装目录</returns>
    private static string InstallFrontendPlugin(RegistryTestContext testContext, string pluginId, bool rootMount)
    {
        var manifest = new FurionPluginManifest
        {
            Id = pluginId,
            Name = pluginId,
            Version = "1.0.0",
            Shape = FurionPluginShape.Frontend,
            MountAt = rootMount ? FurionPluginMountSlot.Root : FurionPluginMountSlot.Plugin,
            Frontend = new FurionPluginFrontend { Path = "wwwroot", Entry = "index.html" }
        };

        testContext.InstallAsync(manifest).WaitAsync(TimeSpan.FromSeconds(30)).GetAwaiter().GetResult();
        return testContext.Registry.Find(pluginId)!.InstallPath;
    }

    /// <summary>
    /// 写入前端资产
    /// </summary>
    /// <param name="installPath">插件安装目录</param>
    /// <param name="fileName">资产文件名</param>
    /// <param name="content">资产内容</param>
    private static void WriteAsset(string installPath, string fileName, string content)
    {
        var directory = Path.Combine(installPath, "wwwroot");
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, fileName), content);
    }

    /// <summary>
    /// 测试用默认文件版本提供器替身
    /// </summary>
    /// <remarks>
    /// 替换宿主默认实现，返回路径固定拼 <c>?fallback=1</c>。
    /// </remarks>
    private sealed class FallbackVersionProvider : IFileVersionProvider
    {
        /// <inheritdoc />
        public string AddFileVersionToPath(PathString requestPathBase, string path) => path + "?fallback=1";
    }
}
