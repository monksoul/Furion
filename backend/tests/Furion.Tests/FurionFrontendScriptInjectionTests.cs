// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Plugins.Registry.Events;
using Furion.Web.Frontend;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 前端脚本注入的规则、目录、注入与端到端测试
/// </summary>
/// <remarks>
/// 覆盖配置节解析、脚本作用范围、缓存版本失效与卸载清理。
/// 覆盖 CSP 自动补充脚本哈希与外部地址来源。
/// </remarks>
public sealed class FurionFrontendScriptInjectionTests
{
    /// <summary>
    /// 验证 head 与 body 片段插入到真实结束标签前
    /// </summary>
    [Test]
    public async Task Inject_InsertsHeadAndBody_IgnoresTagTextInsideScripts()
    {
        const string html = "<html><head><script>var headText = '</head>';</script><meta charset=\"utf-8\"></head><body><script>var bodyText = '</body>';</script></body></html>";

        var updated = FurionHtmlScriptInjector.Inject(html,
        [
            new FurionFrontendScript("<script>head()</script>"),
            new FurionFrontendScript("<script>body()</script>", FurionFrontendScriptPlacement.Body),
        ]);

        await Assert.That(updated).Contains("var headText = '</head>';</script><meta charset=\"utf-8\"><script>head()</script></head>");
        await Assert.That(updated).Contains("var bodyText = '</body>';</script><script>body()</script></body>");
    }

    /// <summary>
    /// 验证缺少 head 与 body 标签时片段仍能插入
    /// </summary>
    [Test]
    public async Task Inject_FragmentWithoutStructure_StillPrependsAndAppends()
    {
        var updated = FurionHtmlScriptInjector.Inject("<div>page</div>",
        [
            new FurionFrontendScript("<script>head()</script>"),
            new FurionFrontendScript("<script>body()</script>", FurionFrontendScriptPlacement.Body),
        ]);

        await Assert.That(updated).StartsWith("<script>head()</script>");
        await Assert.That(updated).EndsWith("<script>body()</script>");
    }

    /// <summary>
    /// 验证注入内容为页面 CSP 补充哈希与外部地址来源
    /// </summary>
    [Test]
    public async Task Inject_ExtendsContentSecurityPolicy_WithHashesAndOrigins()
    {
        const string inline = "console.log('analytics');";
        var hash = "'sha256-" + Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(inline))) + "'";
        const string html = "<html><head><meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'self'; script-src 'self'; img-src 'self'; connect-src 'self'\"></head><body></body></html>";

        var updated = FurionHtmlScriptInjector.Inject(html,
        [
            new FurionFrontendScript("<script>" + inline + "</script><script src=\"https://hm.baidu.com/hm.js?abc\"></script><script>var tracker = \"https://example.com/collect\";</script>"),
        ]);

        await Assert.That(updated).Contains(hash);
        await Assert.That(updated).Contains("https://hm.baidu.com");
        await Assert.That(updated).Contains("https://example.com");
        var policyStart = updated.IndexOf("content=\"", StringComparison.Ordinal);
        await Assert.That(policyStart).IsGreaterThanOrEqualTo(0);
        var policy = updated[(policyStart + "content=\"".Length)..];
        var policyEnd = policy.IndexOf('"', StringComparison.Ordinal);
        policy = policy[..policyEnd];
        var scriptDirectiveStart = policy.IndexOf("script-src", StringComparison.Ordinal);
        await Assert.That(scriptDirectiveStart).IsGreaterThanOrEqualTo(0);
        var scriptDirective = policy[scriptDirectiveStart..];
        var semicolon = scriptDirective.IndexOf(';', StringComparison.Ordinal);
        if (semicolon >= 0)
        {
            scriptDirective = scriptDirective[..semicolon];
        }

        await Assert.That(scriptDirective).Contains(hash);
        await Assert.That(scriptDirective).Contains("https://example.com");
        await Assert.That(scriptDirective).Contains("https://hm.baidu.com");
        await Assert.That(policy).Contains("img-src 'self' https://example.com https://hm.baidu.com");
        await Assert.That(policy).Contains("connect-src 'self' https://example.com https://hm.baidu.com");
    }

    /// <summary>
    /// 验证没有注入内容时 HTML 保持原样
    /// </summary>
    [Test]
    public async Task Inject_WithoutScripts_ReturnsSameInstance()
    {
        const string html = "<html><head></head><body></body></html>";

        var updated = FurionHtmlScriptInjector.Inject(html, []);

        await Assert.That(ReferenceEquals(html, updated)).IsTrue();
    }

    /// <summary>
    /// 验证管理面读写配置节并在重载后刷新目录快照
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Administration_ReplaceAndRead_RefreshesCatalogSnapshot(CancellationToken cancellationToken)
    {
        var configuration = new ConfigurationBuilder().AddFurionConfiguration().Build();
        using var catalog = new FurionFrontendScriptCatalog(configuration, null);
        var administration = new FurionFrontendScriptAdministration(configuration);
        await Assert.That(administration.IsAvailable).IsTrue();

        var changed = await administration.ReplaceAsync(
        [
            new FurionFrontendScript("<script>global()</script>"),
            new FurionFrontendScript("<script>only-demo()</script>", FurionFrontendScriptPlacement.Body, " demo ", " 统计 "),
        ], cancellationToken);

        await Assert.That(changed).IsGreaterThan(0);
        var scripts = await administration.ReadAsync(cancellationToken);
        await Assert.That(scripts.Count).IsEqualTo(2);
        await Assert.That(scripts[1].TargetPluginId).IsEqualTo("demo");
        await Assert.That(scripts[1].Placement).IsEqualTo(FurionFrontendScriptPlacement.Body);
        await Assert.That(scripts[1].Title).IsEqualTo("统计");
        await Assert.That(scripts[0].Title).IsNull();

        var demo = catalog.GetScripts("demo", out var demoVersion);
        var other = catalog.GetScripts("other", out _);
        await Assert.That(demo.Count).IsEqualTo(2);
        await Assert.That(demo[1].Content).IsEqualTo("<script>only-demo()</script>");
        await Assert.That(demo[1].Title).IsEqualTo("统计");
        await Assert.That(other.Count).IsEqualTo(1);

        _ = await administration.ReplaceAsync([new FurionFrontendScript("<script>updated()</script>")], cancellationToken);

        var updated = catalog.GetScripts("demo", out var updatedVersion);
        await Assert.That(updated.Count).IsEqualTo(1);
        await Assert.That(updated[0].Content).IsEqualTo("<script>updated()</script>");
        await Assert.That(updatedVersion).IsNotEqualTo(demoVersion);
    }

    /// <summary>
    /// 验证管理面拒绝非法脚本清单
    /// </summary>
    /// <param name="placement">插入位置</param>
    /// <param name="content">脚本内容</param>
    /// <param name="target">目标插件标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Arguments(FurionFrontendScriptPlacement.Head, "", null)]
    [Arguments((FurionFrontendScriptPlacement)99, "<script>x()</script>", null)]
    [Arguments(FurionFrontendScriptPlacement.Head, "<script>x()</script>", "Bad_Id")]
    public async Task Administration_Replace_RejectsInvalidEntries(FurionFrontendScriptPlacement placement, string content, string? target, CancellationToken cancellationToken)
    {
        var configuration = new ConfigurationBuilder().AddFurionConfiguration().Build();
        var administration = new FurionFrontendScriptAdministration(configuration);

        var exception = (await Assert.That(() => administration.ReplaceAsync(
            [new FurionFrontendScript(content, placement, target)], cancellationToken)).ThrowsExactly<FurionConfigurationException>())!;

        await Assert.That(exception.Code).IsEqualTo(FurionConfigurationException.InvalidRequestCode);
    }

    /// <summary>
    /// 验证管理面拒绝超长标题
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Administration_Replace_RejectsOversizedTitle(CancellationToken cancellationToken)
    {
        var configuration = new ConfigurationBuilder().AddFurionConfiguration().Build();
        var administration = new FurionFrontendScriptAdministration(configuration);
        var title = new string('a', FurionDefaults.MaxFrontendScriptTitleLength + 1);

        var exception = (await Assert.That(() => administration.ReplaceAsync(
            [new FurionFrontendScript("<script>x()</script>", FurionFrontendScriptPlacement.Head, null, title)],
            cancellationToken)).ThrowsExactly<FurionConfigurationException>())!;

        await Assert.That(exception.Code).IsEqualTo(FurionConfigurationException.InvalidRequestCode);
    }

    /// <summary>
    /// 验证配置节读取标题并跳过超长标题项
    /// </summary>
    [Test]
    public async Task Catalog_ReadConfiguredScripts_ReadsTitle_AndSkipsOversizedTitle()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Furion:Frontend:Scripts:0:title"] = " 百度统计 ",
            ["Furion:Frontend:Scripts:0:content"] = "<script>a()</script>",
            ["Furion:Frontend:Scripts:1:title"] = new string('b', FurionDefaults.MaxFrontendScriptTitleLength + 1),
            ["Furion:Frontend:Scripts:1:content"] = "<script>b()</script>",
        }).Build();

        var scripts = FurionFrontendScriptCatalog.ReadConfiguredScripts(configuration, null);

        await Assert.That(scripts.Count).IsEqualTo(1);
        await Assert.That(scripts[0].Title).IsEqualTo("百度统计");
        await Assert.That(scripts[0].Content).IsEqualTo("<script>a()</script>");
    }

    /// <summary>
    /// 验证管理面拒绝超过条数上限的脚本清单
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Administration_Replace_RejectsTooManyEntries(CancellationToken cancellationToken)
    {
        var configuration = new ConfigurationBuilder().AddFurionConfiguration().Build();
        var administration = new FurionFrontendScriptAdministration(configuration);
        var scripts = Enumerable.Range(0, FurionDefaults.MaxFrontendScripts + 1)
            .Select(static _ => new FurionFrontendScript("<script>x()</script>"))
            .ToArray();

        var exception = (await Assert.That(() => administration.ReplaceAsync(scripts, cancellationToken)).ThrowsExactly<FurionConfigurationException>())!;

        await Assert.That(exception.Code).IsEqualTo(FurionConfigurationException.InvalidRequestCode);
    }

    /// <summary>
    /// 验证插件贡献随停用事件移除
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Catalog_PluginContribution_RemovedOnDeactivatedEvent(CancellationToken cancellationToken)
    {
        var bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance);
        using var catalog = new FurionFrontendScriptCatalog(null, bus);
        catalog.Collect("analytics-provider", [new FurionFrontendScript("<script>provided()</script>", FurionFrontendScriptPlacement.Body)]);

        await Assert.That(catalog.GetScripts("demo", out _).Count).IsEqualTo(1);

        await bus.PublishAsync(new FurionPluginDeactivatedEvent("analytics-provider"), cancellationToken);

        await Assert.That(catalog.GetScripts("demo", out _).Count).IsEqualTo(0);
    }

    /// <summary>
    /// 验证插件激活时收集脚本提供者并在停用后移除
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RuntimeHost_Activate_CollectsPluginScriptProvider_AndDeactivateRemovesIt(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var snippets = Path.Combine(directory, "snippets");
            Directory.CreateDirectory(snippets);
            File.WriteAllText(Path.Combine(snippets, "Plugin.cs"), """
                using System.Collections.Generic;
                using System.Threading;
                using System.Threading.Tasks;
                using Furion;
                using Furion.Modules;
                using Furion.Web.Frontend;
                using Microsoft.Extensions.DependencyInjection;

                public sealed class ScriptProviderPlugin : IFurionPlugin
                {
                    public Task StartAsync(IFurionPluginContext context, CancellationToken cancellationToken = default) => Task.CompletedTask;

                    public Task StopAsync(IFurionPluginContext context, CancellationToken cancellationToken = default) => Task.CompletedTask;
                }

                public sealed class ScriptProviderModule : IFurionModule
                {
                    public void ConfigureBuilder(FurionModuleBuilderContext context)
                    {
                        context.Services.AddSingleton<IFurionFrontendScriptProvider, DemoScriptProvider>();
                        context.Services.AddSingleton<IFurionFrontendScriptProvider, SecondScriptProvider>();
                    }
                }

                public sealed class DemoScriptProvider : IFurionFrontendScriptProvider
                {
                    public IReadOnlyList<FurionFrontendScript> GetScripts() =>
                        [new FurionFrontendScript("<script>providedByPlugin()</script>", FurionFrontendScriptPlacement.Body)];
                }

                public sealed class SecondScriptProvider : IFurionFrontendScriptProvider
                {
                    public IReadOnlyList<FurionFrontendScript> GetScripts() =>
                        [new FurionFrontendScript("<script>providedSecond()</script>")];
                }
                """);
            File.Copy(typeof(IFurionPlugin).Assembly.Location, Path.Combine(directory, "Furion.Abstractions.dll"));
            var entry = FurionTestPluginCompiler.Compile(directory, "script-provider", ["snippets/**"]);
            using var graph = await TestHost.Build();
            var record = new FurionPluginRecord
            {
                PluginId = "test-plugin",
                Manifest = TestHelpers.Manifest("test-plugin"),
                State = FurionPluginState.Enabled,
                InstallPath = directory,
                InstalledAtUtc = DateTimeOffset.UtcNow,
                Entry = entry,
            };
            var catalog = graph.Root.GetRequiredService<FurionFrontendScriptCatalog>();

            await graph.Host.ActivateAsync(record, cancellationToken);
            try
            {
                var scripts = catalog.GetScripts("test-plugin", out _);
                await Assert.That(scripts.Count).IsEqualTo(2);
                await Assert.That(scripts[0].Content).IsEqualTo("<script>providedByPlugin()</script>");
                await Assert.That(scripts[1].Content).IsEqualTo("<script>providedSecond()</script>");
            }
            finally
            {
                await graph.Host.DeactivateAsync(record, cancellationToken: cancellationToken);
            }

            await Assert.That(catalog.GetScripts("test-plugin", out _).Count).IsEqualTo(0);
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证插件前端页面的全局与按插件注入、配置热更新与卸载清理
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Http_FrontendScripts_ApplyByScope_ReactToUpdates_AndCleanOnUninstall(CancellationToken cancellationToken)
    {
        await using var host = await PluginHttpTestHost.StartAsync(
            cancellationToken,
            options => options.PluginHost.DeveloperScanEnabled = false);
        using var packageA = CreateFrontendPackage("script-a");
        using var packageB = CreateFrontendPackage("script-b");
        await host.Registry.InstallAsync(packageA, new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);
        await host.Registry.InstallAsync(packageB, new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);
        var administration = host.App.Services.GetRequiredService<IFurionFrontendScriptAdministration>();

        _ = await administration.ReplaceAsync(
        [
            new FurionFrontendScript("<script>window.globalHead = true;</script>"),
            new FurionFrontendScript("<script>window.onlyA = true;</script>", FurionFrontendScriptPlacement.Body, "script-a"),
        ], cancellationToken);

        var htmlA = await GetHtmlAsync(host.Client, "/furion/script-a/", cancellationToken);
        var htmlB = await GetHtmlAsync(host.Client, "/furion/script-b/", cancellationToken);
        await Assert.That(htmlA).Contains("window.globalHead = true;");
        await Assert.That(htmlA).Contains("window.onlyA = true;");
        await Assert.That(htmlB).Contains("window.globalHead = true;");
        await Assert.That(htmlB).DoesNotContain("window.onlyA = true;");

        _ = await administration.ReplaceAsync([new FurionFrontendScript("<script>window.updated = true;</script>")], cancellationToken);
        var updatedA = await GetHtmlAsync(host.Client, "/furion/script-a/", cancellationToken);
        var updatedB = await GetHtmlAsync(host.Client, "/furion/script-b/", cancellationToken);
        await Assert.That(updatedA).Contains("window.updated = true;");
        await Assert.That(updatedA).DoesNotContain("window.globalHead = true;");
        await Assert.That(updatedB).Contains("window.updated = true;");

        _ = await administration.ReplaceAsync(
        [
            new FurionFrontendScript("<script>window.globalHead = true;</script>"),
            new FurionFrontendScript("<script>window.onlyA = true;</script>", FurionFrontendScriptPlacement.Body, "script-a"),
        ], cancellationToken);
        await host.Registry.UninstallAsync("script-a", null, cancellationToken);

        var remaining = await administration.ReadAsync(cancellationToken);
        await Assert.That(remaining.Count).IsEqualTo(1);
        await Assert.That(remaining[0].TargetPluginId).IsNull();
    }

    /// <summary>
    /// 验证根槽页面与深链回退都注入脚本且缓存随配置更新失效
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Http_RootFrontend_InjectsScriptsAndReloadsCache(CancellationToken cancellationToken)
    {
        await using var host = await PluginHttpTestHost.StartAsync(
            cancellationToken,
            options => options.PluginHost.DeveloperScanEnabled = false);
        using var package = TestHelpers.Package(
            ("furion-plugin.json", JsonSerializer.Serialize(new FurionPluginManifest
            {
                Id = "root-script-site",
                Name = "root-script-site",
                Version = "1.0.0",
                Shape = FurionPluginShape.Frontend,
                MountAt = FurionPluginMountSlot.Root,
                Frontend = new FurionPluginFrontend { Path = "wwwroot", Entry = "index.html" }
            })),
            ("wwwroot/index.html", "<!DOCTYPE html><html><head><title>root</title></head><body>home</body></html>"));
        await host.Registry.InstallAsync(package,
            new FurionInstallOptions { ActivateAfterInstall = true, AllowUnsigned = true, OverrideReservedIdentity = true },
            cancellationToken);
        var administration = host.App.Services.GetRequiredService<IFurionFrontendScriptAdministration>();

        _ = await administration.ReplaceAsync([new FurionFrontendScript("<script>window.rootScript = true;</script>")], cancellationToken);
        var deepLink = await GetHtmlAsync(host.Client, "/any/deep/link", cancellationToken, acceptHtml: true);
        await Assert.That(deepLink).Contains("window.rootScript = true;");

        _ = await administration.ReplaceAsync([new FurionFrontendScript("<script>window.rootScript = 'updated';</script>")], cancellationToken);
        var updated = await GetHtmlAsync(host.Client, "/any/deep/link", cancellationToken, acceptHtml: true);
        await Assert.That(updated).Contains("window.rootScript = 'updated';");
        await Assert.That(updated).DoesNotContain("window.rootScript = true;");
    }

    /// <summary>
    /// 构造带入口页的纯前端测试包
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <returns>插件包流</returns>
    private static MemoryStream CreateFrontendPackage(string pluginId) =>
        TestHelpers.Package(
            ("furion-plugin.json", JsonSerializer.Serialize(new FurionPluginManifest
            {
                Id = pluginId,
                Name = pluginId,
                Version = "1.0.0",
                Shape = FurionPluginShape.Frontend,
                Frontend = new FurionPluginFrontend { Path = "wwwroot", Entry = "index.html" }
            })),
            ("wwwroot/index.html", "<!DOCTYPE html><html><head><title>" + pluginId + "</title></head><body>page</body></html>"));

    /// <summary>
    /// 请求页面并读取 HTML 文本
    /// </summary>
    /// <param name="client">HTTP 客户端</param>
    /// <param name="path">请求路径</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <param name="acceptHtml">是否声明接受 HTML，默认假</param>
    /// <returns>响应 HTML 文本</returns>
    private static async Task<string> GetHtmlAsync(HttpClient client, string path, CancellationToken cancellationToken, bool acceptHtml = false)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        if (acceptHtml)
        {
            request.Headers.TryAddWithoutValidation("Accept", "text/html");
        }

        using var response = await client.SendAsync(request, cancellationToken);
        await Assert.That(response.IsSuccessStatusCode).IsTrue();
        return await response.Content.ReadAsStringAsync(cancellationToken);
    }
}
