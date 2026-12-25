// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Web.Frontend;

namespace Furion.Tests;

/// <summary>
/// 插件前端静态资源暴露面的测试集合
/// </summary>
/// <remarks>
/// 前端目录匿名可读，但构建残留、部署配置、密钥证书与点开头文件一律不外发。
/// 插件把编译输出整目录拷进前端目录时，这些文件同样不该被下载。
/// </remarks>
public sealed class FurionPluginFrontendAssetSurfaceTests
{
    /// <summary>
    /// 验证构建残留、部署配置、密钥证书与点开头文件一律不外发
    /// </summary>
    /// <param name="assetPath">逻辑资源路径</param>
    [Test]
    [Arguments("app.js.map")]
    [Arguments("nested/app.js.map")]
    [Arguments("MyPlugin.pdb")]
    [Arguments("docs.xml")]
    [Arguments("web.config")]
    [Arguments("runtime.log")]
    [Arguments("MyPlugin.csproj")]
    [Arguments("MyPlugin.csproj.user")]
    [Arguments(".env")]
    [Arguments(".env.local")]
    [Arguments(".gitignore")]
    [Arguments("appsettings.json")]
    [Arguments("appsettings.Production.json")]
    [Arguments("MyPlugin.deps.json")]
    [Arguments("certs/server.pem")]
    [Arguments("certs/server.key")]
    [Arguments("certs/site.pfx")]
    [Arguments("certs/site.p12")]
    public async Task IsDeniedAsset_RejectsBuildResidueAndConfiguration(string assetPath) =>
        await Assert.That(FurionFrontendAssetPolicy.IsDeniedAsset(assetPath)).IsTrue().Because($"'{assetPath}' must not be downloadable anonymously.");

    /// <summary>
    /// 验证站点资源照常放行
    /// </summary>
    /// <param name="assetPath">逻辑资源路径</param>
    [Test]
    [Arguments("app.js")]
    [Arguments("_next/static/chunks/main.js")]
    [Arguments("styles/site.css")]
    [Arguments("logo.png")]
    [Arguments("blazor.boot.json")]
    [Arguments("manifest.webmanifest")]
    [Arguments("dotnet.wasm")]
    [Arguments("index.html")]
    public async Task IsDeniedAsset_AllowsSiteAssets(string assetPath) =>
        await Assert.That(FurionFrontendAssetPolicy.IsDeniedAsset(assetPath)).IsFalse().Because($"'{assetPath}' is a site asset and must be served.");

    /// <summary>
    /// 验证插件槽提供器直接拒绝部署配置
    /// </summary>
    /// <remarks>
    /// 拒绝名单在提供器层同样生效，不能只靠中间件。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PluginMountProvider_DeniedAsset_ReturnsNotFound(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(new FurionPluginManifest
        {
            Id = "demo",
            Name = "演示",
            Version = "1.0.0",
            Shape = FurionPluginShape.Frontend,
            Frontend = new FurionPluginFrontend { Path = "wwwroot", Entry = "index.html" }
        });
        var root = Path.Combine(testContext.Storage.GetInstallPath("demo"), "wwwroot");
        Directory.CreateDirectory(root);
        await File.WriteAllTextAsync(Path.Combine(root, "app.js"), "console.log(1);", cancellationToken);
        await File.WriteAllTextAsync(Path.Combine(root, "appsettings.json"), "{}", cancellationToken);
        var provider = new FurionPluginMountFileProvider(testContext.Registry, testContext.Bus, testContext.Admin);

        await Assert.That(provider.GetFileInfo("demo/app.js").Exists).IsTrue();
        await Assert.That(provider.GetFileInfo("demo/appsettings.json").Exists).IsFalse()
            .Because("the provider itself must refuse deployment configuration when called directly.");
        await Assert.That(provider.GetDirectoryContents("demo").Exists).IsTrue();
    }

    /// <summary>
    /// 验证前端路由与静态资源按内容类型表区分
    /// </summary>
    /// <param name="path">相对路径</param>
    /// <param name="expected">期望是否为前端路由</param>
    [Test]
    [Arguments("zh-CN/packages/furion-sandbox/6.0.0-preview.29", true)]
    [Arguments("zh-CN/packages/furion-sandbox/6.0.0-preview.29/", true)]
    [Arguments("console/settings", true)]
    [Arguments("locale-redirect.js.br", false)]
    [Arguments("locale-redirect.js.gz", false)]
    [Arguments("app.js.br", false)]
    [Arguments("app.js.gz", false)]
    [Arguments("app.js", false)]
    [Arguments("styles/site.css", false)]
    [Arguments("index.html", false)]
    [Arguments("app.js.map", false)]
    [Arguments(".env", false)]
    public async Task IsFrontendRoutePath_DistinguishesRoutesFromAssets(string path, bool expected) =>
        await Assert.That(FurionFrontendAssetPolicy.IsFrontendRoutePath(path)).IsEqualTo(expected);

    /// <summary>
    /// 验证预压缩副本按去掉压缩后缀后的名字判定
    /// </summary>
    [Test]
    public async Task StripPrecompressedSuffix_RemovesCompressionSuffix()
    {
        await Assert.That(FurionFrontendAssetPolicy.StripPrecompressedSuffix("app.js.br")).IsEqualTo("app.js");
        await Assert.That(FurionFrontendAssetPolicy.StripPrecompressedSuffix("app.js.gz")).IsEqualTo("app.js");
        await Assert.That(FurionFrontendAssetPolicy.StripPrecompressedSuffix("app.js")).IsEqualTo("app.js");
    }

    /// <summary>
    /// 验证预压缩副本按逻辑资源名做拒绝判定
    /// </summary>
    [Test]
    public async Task IsDeniedAssetPath_StripsPrecompressedSuffix()
    {
        await Assert.That(FurionFrontendAssetPolicy.IsDeniedAssetPath("app.js.map.br")).IsTrue();
        await Assert.That(FurionFrontendAssetPolicy.IsDeniedAssetPath("app.js.br")).IsFalse();
    }
}
