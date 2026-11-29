// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Plugins.Runtime;
using Furion.Web.Endpoints;
using System.IO.Compression;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Text;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 真实插件包跨装载上下文互调测试
/// </summary>
/// <remarks>
/// 调用方与被调方是两个真实插件包，各自占一个可回收装载上下文，装在同一个真实宿主里。
/// 调用走大脑的端点调用客户端与真实 HTTP 回环，被调方读到的是验签通过的调用方标识。
/// 未列入允许清单的调用方被拒，卸载后两个上下文都可回收，端点与安装目录归零。
/// 非并行执行，运行时独占宿主资源。
/// </remarks>
[ParallelLimiter<FurionHostParallelLimit>]
public sealed class FurionPluginCrossAlcCallTests
{
    /// <summary>
    /// 插件包内随入口程序集一起装载的依赖程序集名
    /// </summary>
    private static readonly string[] s_bundleFiles =
    [
        EntryAssembly,
        "Furion.TestPlugin.deps.json",
        "Furion.TestPlugin.Dependency.dll"
    ];

    /// <summary>
    /// 真实插件程序集名
    /// </summary>
    private const string EntryAssembly = "Furion.TestPlugin.dll";

    /// <summary>
    /// 被调方插件标识
    /// </summary>
    private const string CalleePluginId = "call-beta";

    /// <summary>
    /// 允许互调的调用方插件标识
    /// </summary>
    private const string CallerPluginId = "call-alpha";

    /// <summary>
    /// 未列入允许清单的第三方插件标识
    /// </summary>
    private const string OutsiderPluginId = "call-gamma";

    /// <summary>
    /// 被调方端点声明的处理器
    /// </summary>
    private const string Handler = "Furion.TestPlugin.CrossAlcCallFixtures:WhoAmI";

    /// <summary>
    /// 标记类型全名
    /// </summary>
    private const string MarkerTypeName = "Furion.TestPlugin.CrossAlcMarker";

    /// <summary>
    /// 被调方端点路径
    /// </summary>
    private const string EndpointPath = "/whoami";

    /// <summary>
    /// 三个真实插件包装在同一个宿主里，允许的调用方互调成功并读到自己的标识，未列入清单的调用方被拒，卸载后零残留
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task CrossAlcCall_AllowedCallerSucceeds_OutsiderDenied_UninstallLeavesZeroResidue(CancellationToken cancellationToken)
    {
        using var app = TestHelpers.CreateApp();
        await app.StartAsync(cancellationToken: cancellationToken);
        var baseUrl = app.App.Urls.First();

        using (var caller = CreatePackage(CallerPluginId, interopCallers: null))
        using (var callee = CreatePackage(CalleePluginId, interopCallers: [CallerPluginId]))
        using (var outsider = CreatePackage(OutsiderPluginId, interopCallers: null))
        {
            await app.Registry.InstallAsync(caller, new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);
            await app.Registry.InstallAsync(callee, new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);
            await app.Registry.InstallAsync(outsider, new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);
        }

        await Assert.That(app.Registry.Installed).Count().IsEqualTo(3);
        await Assert.That(app.RuntimeHost.GetAssemblies()).Count().IsEqualTo(3);

        var (callerContext, calleeContext) = await CaptureCrossContextIdentity(app.RuntimeHost);

        var report = await CreateClient(app, CallerPluginId).GetAsync<CrossAlcReport>(CalleePluginId, EndpointPath.TrimStart('/'), cancellationToken);
        await Assert.That(report).IsNotNull();
        await Assert.That(report!.CallerPluginId).IsEqualTo(CallerPluginId);
        await Assert.That(report.MarkerTypeName).IsEqualTo(MarkerTypeName);
        await Assert.That(report.AssemblyName).IsEqualTo(Path.GetFileNameWithoutExtension(EntryAssembly));

        var denied = (await Assert.That(async () => await CreateClient(app, OutsiderPluginId).GetAsync<CrossAlcReport>(CalleePluginId, EndpointPath.TrimStart('/'), cancellationToken)).ThrowsExactly<FurionPluginCallException>())!;
        await Assert.That(denied.HttpStatusCode).IsEqualTo(401);
        await Assert.That(denied.TargetPluginId).IsEqualTo(CalleePluginId);
        await Assert.That(denied.Message).Contains("interop caller list");

        var contexts = new[] { callerContext, calleeContext };
        var installPaths = app.Registry.Installed.Select(static record => record.InstallPath).ToArray();
        foreach (var record in app.Registry.Installed.ToArray())
        {
            await app.Registry.UninstallAsync(record.PluginId, new FurionUninstallOptions { RemoveData = true }, cancellationToken);
        }

        await app.Registry.DrainReclamationsAsync(null, cancellationToken);
        await Assert.That(app.Registry.Installed).IsEmpty();
        await Assert.That(app.RuntimeHost.GetAssemblies()).IsEmpty();
        await Assert.That(app.App.Services.GetRequiredService<FurionPluginEndpointDataSource>().Endpoints).IsEmpty();

        foreach (var context in contexts)
        {
            TestHelpers.WaitForCollection(context);
        }

        await Assert.That(contexts).All(context => !(context.IsAlive));
        foreach (var path in installPaths)
        {
            var deadline = Environment.TickCount64 + (long)TimeSpan.FromSeconds(20).TotalMilliseconds;
            while (Directory.Exists(path) && Environment.TickCount64 < deadline)
            {
                Thread.Sleep(50); // furion-wait-discipline-ignore: bounded poll inside a 20s deadline loop | 为何有界: 等待有显式上限与取消令牌，超时即失败
            }

            await Assert.That(Directory.Exists(path)).IsFalse().Because($"install directory '{path}' still exists after uninstall.");
        }

        GC.KeepAlive(baseUrl);
    }

    /// <summary>
    /// 断言两个插件分属不同装载上下文且同名标记类型不同一，并返回两个上下文的弱引用
    /// </summary>
    /// <remarks>
    /// 程序集与类型对象都只在本方法内使用，方法返回后即可回收，弱引用才不会被人为钉住。
    /// </remarks>
    /// <param name="host">插件运行宿主</param>
    /// <returns>调用方与被调方装载上下文的弱引用</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task<(WeakReference CallerContext, WeakReference CalleeContext)> CaptureCrossContextIdentity(FurionPluginRuntimeHost host)
    {
        var callerAssembly = host.GetAssembly(CallerPluginId);
        var calleeAssembly = host.GetAssembly(CalleePluginId);
        await Assert.That(callerAssembly).IsNotNull();
        await Assert.That(calleeAssembly).IsNotNull();
        await Assert.That(calleeAssembly).IsNotSameReferenceAs(callerAssembly);
        await Assert.That(calleeAssembly!.GetName().Name).IsEqualTo(callerAssembly!.GetName().Name);
        var callerContext = AssemblyLoadContext.GetLoadContext(callerAssembly);
        var calleeContext = AssemblyLoadContext.GetLoadContext(calleeAssembly);
        await Assert.That(callerContext).IsNotNull();
        await Assert.That(calleeContext).IsNotNull();
        await Assert.That(calleeContext).IsNotSameReferenceAs(callerContext);
        await Assert.That(calleeAssembly.GetType(MarkerTypeName, throwOnError: true)).IsNotSameReferenceAs(callerAssembly.GetType(MarkerTypeName, throwOnError: true));
        return (new WeakReference(callerContext!), new WeakReference(calleeContext!));
    }

    /// <summary>
    /// 创建指定调用方的端点调用客户端
    /// </summary>
    /// <param name="app">测试宿主</param>
    /// <param name="callerPluginId">调用方插件标识</param>
    /// <returns>端点调用客户端</returns>
    private static IFurionPluginEndpointClient CreateClient(TestHelpers.FurionTestApp app, string callerPluginId)
        => (IFurionPluginEndpointClient)app.DynamicRegistry.ResolveForConsumer(
            typeof(IFurionPluginEndpointClient), callerPluginId)!;

    /// <summary>
    /// 用真实插件程序集打出插件包，被调方包额外声明一条限定调用方的互调端点
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="interopCallers">允许互调的调用方清单，空表示不声明互调端点</param>
    /// <returns>包流</returns>
    private static MemoryStream CreatePackage(string pluginId, string[]? interopCallers)
    {
        var manifest = new FurionPluginManifest
        {
            Id = pluginId,
            Name = pluginId,
            Version = "1.0.0",
            Entry = EntryAssembly,
            Endpoints = interopCallers is null
                ? []
                :
                [
                    new FurionPluginEndpoint
                    {
                        Method = "GET",
                        Path = EndpointPath,
                        Handler = Handler,
                        Anonymous = false,
                        InteropOnly = true,
                        InteropCallers = interopCallers
                    }
                ]
        };

        var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            WriteEntry(zip, FurionDefaults.ManifestFileName, Encoding.UTF8.GetBytes(JsonSerializer.Serialize(manifest)));
            foreach (var file in s_bundleFiles)
            {
                WriteEntry(zip, file, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, file)));
            }
        }

        stream.Position = 0;
        return stream;
    }

    /// <summary>
    /// 写入包条目
    /// </summary>
    /// <param name="zip">包归档</param>
    /// <param name="path">条目路径</param>
    /// <param name="content">条目字节</param>
    private static void WriteEntry(ZipArchive zip, string path, byte[] content)
    {
        var entry = zip.CreateEntry(path);
        using var target = entry.Open();
        target.Write(content, 0, content.Length);
    }

    /// <summary>
    /// 被调方回执，字段与插件侧回执一致
    /// </summary>
    /// <param name="CallerPluginId">验签得到的调用方插件标识</param>
    /// <param name="MarkerTypeName">标记类型全名</param>
    /// <param name="AssemblyName">标记类型所在程序集名</param>
    private sealed record CrossAlcReport(string CallerPluginId, string MarkerTypeName, string AssemblyName);
}
