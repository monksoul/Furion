// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Development;
using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Plugins.Runtime;
using Furion.Plugins.Runtime.ExternalProcess;

namespace Furion.Tests;

/// <summary>
/// 开发模式插件激活器测试
/// </summary>
/// <remarks>
/// 用例使用临时目录与内存宿主，插件程序集不进入测试进程。
/// </remarks>
public sealed class FurionDeveloperPluginActivatorTests
{
    /// <summary>
    /// 验证开发环境激活插件并登记记录与刷新缓存
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Activate_DevelopmentPlugin_AddsRecordAndRefreshesCaches(CancellationToken cancellationToken)
    {
        var directory = CreatePluginDirectory("acme-dev", "1.0.0");
        try
        {
            var host = new TestHelpers.FakePluginHost();
            var view = new RecordingView();
            var options = new FurionOptions
            {
                PluginHost = new FurionPluginHostOptions
                {
                    DeveloperPaths = [directory]
                }
            };
            var activator = CreateActivator(options, "Development", host, view);

            await activator.ActivateAsync(cancellationToken);

            await Assert.That(host.Activated).Contains("acme-dev");
            var record = (await Assert.That(view.Added).HasSingleItem())!;
            await Assert.That(record.PluginId).IsEqualTo("acme-dev");
            await Assert.That(record.State).IsEqualTo(FurionPluginState.Enabled);
            await Assert.That(view.Refreshes).IsEqualTo(1);
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证非开发环境忽略显式开发插件目录
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Activate_ProductionEnvironment_DoesNothing(CancellationToken cancellationToken)
    {
        var directory = CreatePluginDirectory("acme-prod", "1.0.0");
        try
        {
            var host = new TestHelpers.FakePluginHost();
            var view = new RecordingView();
            var options = new FurionOptions
            {
                PluginHost = new FurionPluginHostOptions
                {
                    DeveloperPaths = [directory]
                }
            };
            var activator = CreateActivator(options, "Production", host, view);

            await activator.ActivateAsync(cancellationToken);

            await Assert.That(host.Activated).IsEmpty();
            await Assert.That(view.Added).IsEmpty();
            await Assert.That(view.Refreshes).IsEqualTo(0);
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证非法清单被跳过且不阻断后续目录
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Activate_InvalidManifest_SkipsDirectory(CancellationToken cancellationToken)
    {
        var invalid = CreatePluginDirectory("acme-invalid", "1.0.0");
        var valid = CreatePluginDirectory("acme-valid", "1.0.0");
        try
        {
            File.WriteAllText(Path.Combine(invalid, "furion-plugin.json"), "{");
            var host = new TestHelpers.FakePluginHost();
            var view = new RecordingView();
            var options = new FurionOptions
            {
                PluginHost = new FurionPluginHostOptions
                {
                    DeveloperPaths = [invalid, valid]
                }
            };
            var activator = CreateActivator(options, "Development", host, view);

            await activator.ActivateAsync(cancellationToken);

            await Assert.That(host.Activated).Contains("acme-valid");
            await Assert.That(host.Activated).DoesNotContain("acme-invalid");
            await Assert.That(view.Added).HasSingleItem();
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(invalid);
            TestHelpers.TryDeleteDirectory(valid);
        }
    }

    /// <summary>
    /// 验证已安装插件占用标识时跳过开发插件
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Activate_KnownPlugin_SkipsDirectory(CancellationToken cancellationToken)
    {
        var directory = CreatePluginDirectory("acme-known", "1.0.0");
        try
        {
            var host = new TestHelpers.FakePluginHost();
            var view = new RecordingView { KnownPluginId = "acme-known" };
            var options = new FurionOptions
            {
                PluginHost = new FurionPluginHostOptions
                {
                    DeveloperPaths = [directory]
                }
            };
            var activator = CreateActivator(options, "Development", host, view);

            await activator.ActivateAsync(cancellationToken);

            await Assert.That(host.Activated).IsEmpty();
            await Assert.That(view.Added).IsEmpty();
            await Assert.That(view.Refreshes).IsEqualTo(1);
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证纯前端插件只登记记录不装载程序集
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Activate_FrontendShapedPlugin_AddsRecordWithoutAssemblyActivation(CancellationToken cancellationToken)
    {
        var directory = CreateFrontendPluginDirectory("acme-ui", "1.0.0");
        try
        {
            var host = new TestHelpers.FakePluginHost();
            var view = new RecordingView();
            var options = new FurionOptions
            {
                PluginHost = new FurionPluginHostOptions
                {
                    DeveloperPaths = [directory]
                }
            };
            var activator = CreateActivator(options, "Development", host, view);

            await activator.ActivateAsync(cancellationToken);

            await Assert.That(host.Activated).IsEmpty();
            var record = (await Assert.That(view.Added).HasSingleItem())!;
            await Assert.That(record.Manifest.Shape).IsEqualTo(FurionPluginShape.Frontend);
            await Assert.That(view.Refreshes).IsEqualTo(1);
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证进程形态插件交给进程宿主拉起
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Activate_ProcessShapedPlugin_StartsExternalProcess(CancellationToken cancellationToken)
    {
        var source = Path.Combine(AppContext.BaseDirectory, "external-demo");
        Skip.Unless(Directory.Exists(source), "The external process demo output is not present.");

        var directory = TestHelpers.CreateTempDirectory();
        var externalHost = CreateExternalProcessHost(directory);
        try
        {
            CopyDirectory(source, directory);
            File.WriteAllText(Path.Combine(directory, "furion-plugin.json"), """
                {
                  "id": "external-demo",
                  "name": "External Process Demo",
                  "version": "1.0.0",
                  "shape": "process",
                  "process": {
                    "command": ["dotnet", "Furion.ExternalProcessDemo.dll"],
                    "ports": [{ "as": "MAIN_PORT" }],
                    "health": { "path": "/furion-healthz", "port": "MAIN_PORT", "intervalSeconds": 1, "initialDelaySeconds": 0 },
                    "shutdown": { "path": "/furion-shutdown", "method": "POST" },
                    "startupTimeoutSeconds": 10,
                    "shutdownTimeoutSeconds": 5
                  }
                }
                """);

            var host = new TestHelpers.FakePluginHost();
            var view = new RecordingView();
            var options = new FurionOptions
            {
                PluginHost = new FurionPluginHostOptions
                {
                    DeveloperPaths = [directory]
                }
            };
            var activator = CreateActivator(options, "Development", host, view, externalHost);

            await activator.ActivateAsync(cancellationToken);

            await Assert.That(host.Activated).IsEmpty();
            await Assert.That(view.Added).Contains(record => string.Equals(record.PluginId, "external-demo", StringComparison.Ordinal));
            await Assert.That(externalHost.IsRunning("external-demo")).IsTrue();
            await Assert.That(view.Refreshes).IsEqualTo(1);
        }
        finally
        {
            await externalHost.StopAllAsync(CancellationToken.None);
            externalHost.Dispose();
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 创建测试用开发插件目录
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="version">插件版本</param>
    /// <returns>目录路径</returns>
    private static string CreatePluginDirectory(string pluginId, string version)
    {
        var directory = TestHelpers.CreateTempDirectory();
        File.WriteAllText(
            Path.Combine(directory, "furion-plugin.json"),
            $$"""
            {
              "id": "{{pluginId}}",
              "name": "{{pluginId}}",
              "version": "{{version}}",
              "entry": "{{pluginId}}.dll"
            }
            """);
        return directory;
    }

    /// <summary>
    /// 创建测试用纯前端开发插件目录
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="version">插件版本</param>
    /// <returns>目录路径</returns>
    private static string CreateFrontendPluginDirectory(string pluginId, string version)
    {
        var directory = TestHelpers.CreateTempDirectory();
        Directory.CreateDirectory(Path.Combine(directory, "wwwroot"));
        File.WriteAllText(Path.Combine(directory, "wwwroot", "index.html"), "<!doctype html>");
        File.WriteAllText(
            Path.Combine(directory, "furion-plugin.json"),
            $$"""
            {
              "id": "{{pluginId}}",
              "name": "{{pluginId}}",
              "version": "{{version}}",
              "shape": "frontend",
              "frontend": { "path": "wwwroot", "entry": "index.html" }
            }
            """);
        return directory;
    }

    /// <summary>
    /// 创建测试用激活器
    /// </summary>
    /// <param name="options">大脑配置</param>
    /// <param name="environmentName">环境名</param>
    /// <param name="host">插件宿主</param>
    /// <param name="view">注册中心视图</param>
    /// <param name="externalProcessHost">进程型插件宿主，默认空</param>
    /// <returns>开发插件激活器</returns>
    private static FurionDeveloperPluginActivator CreateActivator(
        FurionOptions options,
        string environmentName,
        IFurionPluginHost host,
        IFurionDeveloperPluginRegistryView view,
        FurionExternalProcessHost? externalProcessHost = null)
    {
        var environment = new TestHelpers.FakeEnvironment(Path.GetTempPath())
        {
            EnvironmentName = environmentName
        };
        return new FurionDeveloperPluginActivator(
            options,
            environment,
            host,
            TimeProvider.System,
            NullLogger.Instance,
            view,
            externalProcessHost);
    }

    /// <summary>
    /// 创建测试用进程型插件宿主
    /// </summary>
    /// <param name="contentRoot">内容根</param>
    /// <returns>进程型插件宿主</returns>
    private static FurionExternalProcessHost CreateExternalProcessHost(string contentRoot) =>
        new(
            new TestHelpers.FakeEnvironment(contentRoot),
            new FurionOptions(),
            NullLoggerFactory.Instance,
            NullLogger<FurionExternalProcessHost>.Instance,
            new FurionProcessRuntimeObservation(new FurionProcessIoProbe()),
            eventBus: null,
            timeProvider: TimeProvider.System);

    /// <summary>
    /// 递归复制目录
    /// </summary>
    /// <param name="source">源目录</param>
    /// <param name="target">目标目录</param>
    private static void CopyDirectory(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (var file in Directory.GetFiles(source))
        {
            File.Copy(file, Path.Combine(target, Path.GetFileName(file)), overwrite: true);
        }

        foreach (var directory in Directory.GetDirectories(source))
        {
            CopyDirectory(directory, Path.Combine(target, Path.GetFileName(directory)));
        }
    }

    /// <summary>
    /// 记录激活器调用的注册中心视图
    /// </summary>
    private sealed class RecordingView : IFurionDeveloperPluginRegistryView
    {
        /// <summary>
        /// 已登记插件标识
        /// </summary>
        public string? KnownPluginId { get; init; }

        /// <summary>
        /// 已登记开发插件
        /// </summary>
        public List<FurionPluginRecord> Added { get; } = [];

        /// <summary>
        /// 前端挂载缓存刷新次数
        /// </summary>
        public int Refreshes { get; private set; }

        /// <inheritdoc />
        public bool ContainsKnownPlugin(string pluginId) => string.Equals(KnownPluginId, pluginId, StringComparison.Ordinal);

        /// <inheritdoc />
        public void AddDeveloperPlugin(FurionPluginRecord record) => Added.Add(record);

        /// <inheritdoc />
        public void RefreshMountCaches() => Refreshes++;
    }
}
