// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Development;
using Furion.Plugins.Loading;
using Furion.Plugins.Manifest;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 检查开发模式插件解析器按来源优先级挑出候选插件
/// </summary>
/// <remarks>
/// 开发模式插件解析器在调试期直接按目录装载插件，不走正式安装包。
/// 候选来源优先级为显式配置、环境变量、约定根目录、自动探测。
/// 自动探测指从宿主基目录向上查找约定的插件目录。
/// 测试运行器通过内部注入点把自动探测起点重定位到临时目录，不读写构建输出目录。
/// 同一插件标识或同一目录只保留最先命中的一份。
/// 非开发环境与关闭开关时不自动探测，没有候选时回退正式生产路径。
/// 本类会改写 FURION_DEVELOPER_PLUGINS 环境变量，集合内用例必须串行。
/// </remarks>
public sealed class FurionDeveloperPluginResolverTests : IDisposable
{
    /// <summary>
    /// 开发模式插件环境变量名
    /// </summary>
    private const string DeveloperPathsEnvironmentVariable = "FURION_DEVELOPER_PLUGINS";

    /// <summary>
    /// 宿主环境变量原值
    /// </summary>
    private readonly string? _environmentBackup;

    /// <summary>
    /// 初始化测试并隔离开发模式插件环境变量
    /// </summary>
    public FurionDeveloperPluginResolverTests()
    {
        _environmentBackup = Environment.GetEnvironmentVariable(DeveloperPathsEnvironmentVariable);
        Environment.SetEnvironmentVariable(DeveloperPathsEnvironmentVariable, null);
    }

    /// <inheritdoc />
    public void Dispose() => Environment.SetEnvironmentVariable(DeveloperPathsEnvironmentVariable, _environmentBackup);

    /// <summary>
    /// 验证解析器参数校验
    /// </summary>
    [Test]
    public async Task Constructor_NullArguments_Throws()
    {
        var logger = new RecordingLogger();

        var exception = (await Assert.That(() => new FurionDeveloperPluginResolver(null!, HostEnvironment(), logger)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("options");
        var exception2 = (await Assert.That(() => new FurionDeveloperPluginResolver(new FurionOptions(), null!, logger)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception2.ParamName).IsEqualTo("environment");
        var exception3 = (await Assert.That(() => new FurionDeveloperPluginResolver(new FurionOptions(), HostEnvironment(), null!)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception3.ParamName).IsEqualTo("logger");
    }

    /// <summary>
    /// 验证解析宿主服务参数校验
    /// </summary>
    [Test]
    public async Task ResolutionHost_Constructor_NullArguments_Throws()
    {
        var logger = new RecordingLogger();

        var exception = (await Assert.That(() => new FurionDeveloperPluginResolutionHost(null!, HostEnvironment(), logger, new FurionDeveloperPluginResolutionCache())).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("options");
        var exception2 = (await Assert.That(() => new FurionDeveloperPluginResolutionHost(new FurionOptions(), null!, logger, new FurionDeveloperPluginResolutionCache())).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception2.ParamName).IsEqualTo("environment");
        var exception3 = (await Assert.That(() => new FurionDeveloperPluginResolutionHost(new FurionOptions(), HostEnvironment(), null!, new FurionDeveloperPluginResolutionCache())).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception3.ParamName).IsEqualTo("logger");
    }

    /// <summary>
    /// 验证选项默认值与空根目录校验
    /// </summary>
    [Test]
    public async Task Options_DeveloperPluginDefaultsAndValidation_AreStable()
    {
        var options = new FurionOptions();
        await Assert.That(options.PluginHost.DeveloperDirectory).IsNull();
        await Assert.That(options.PluginHost.DeveloperScanEnabled).IsTrue();

        var exception = (await Assert.That(() => new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                DeveloperDirectory = " ",
            },
        }.Validate()).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("DeveloperDirectory");
        new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                DeveloperDirectory = "plugins",
            },
        }.Validate();
    }

    /// <summary>
    /// 验证显式目录按最高优先级解析清单标识与版本
    /// </summary>
    [Test]
    public async Task Resolve_ExplicitPlugins_ResolvesManifest()
    {
        var directory = CreatePluginDirectory("dev-explicit", "2.3.4");
        try
        {
            var logger = new RecordingLogger();

            var resolution = Resolver(new FurionOptions
            {
                PluginHost = new FurionPluginHostOptions
                {
                    DeveloperPaths = [directory],
                },
            }, logger).Resolve();

            var plugin = (await Assert.That(resolution.Plugins).HasSingleItem())!;
            await Assert.That(plugin.PluginId).IsEqualTo("dev-explicit");
            await Assert.That(plugin.Version).IsEqualTo("2.3.4");
            await Assert.That(plugin.Source).IsEqualTo(FurionDeveloperPluginSource.Explicit);
            await Assert.That(resolution.Source).IsEqualTo(FurionDeveloperPluginSource.Explicit);
            await Assert.That((await Assert.That(resolution.Directories).HasSingleItem())!).IsEqualTo(Normalize(directory));
            await Assert.That(logger.Entries).Contains(entry => entry.Contains("dev-explicit", StringComparison.Ordinal) && entry.Contains("2.3.4", StringComparison.Ordinal));
        }
        finally
        {
            Delete(directory);
        }
    }

    /// <summary>
    /// 验证空目录项与空清单不产生候选
    /// </summary>
    [Test]
    public async Task Resolve_BlankAndNullEntries_FallBackToProduction()
    {
        var logger = new RecordingLogger();
        var resolution = Resolver(new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                DeveloperPaths = [" ", string.Empty],
            },
        }, logger).Resolve();

        await Assert.That(resolution.Source).IsEqualTo(FurionDeveloperPluginSource.Production);
        await Assert.That(logger.Entries).Contains(entry => entry.Contains("No developer plugin source is configured", StringComparison.Ordinal));

        var nullResolution = Resolver(new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                DeveloperPaths = null!,
            },
        }, new RecordingLogger()).Resolve();

        await Assert.That(nullResolution.Plugins).IsEmpty();
        await Assert.That(nullResolution.Directories).IsEmpty();
    }

    /// <summary>
    /// 验证目录缺失、清单缺失与非法清单逐条警告跳过
    /// </summary>
    [Test]
    public async Task Resolve_InvalidDirectories_WarnAndSkip()
    {
        var missing = Path.Combine(TestHelpers.CreateTempDirectory(), "ghost");
        var noManifest = TestHelpers.CreateTempDirectory();
        var badManifest = CreatePluginDirectory("dev-bad");
        File.WriteAllText(Path.Combine(badManifest, FurionDefaults.ManifestFileName), "not json");
        try
        {
            var logger = new RecordingLogger();

            var resolution = Resolver(new FurionOptions
            {
                PluginHost = new FurionPluginHostOptions
                {
                    DeveloperPaths = [missing, noManifest, badManifest],
                },
            }, logger).Resolve();

            await Assert.That(resolution.Plugins).IsEmpty();
            await Assert.That(resolution.Source).IsEqualTo(FurionDeveloperPluginSource.Production);
            await Assert.That(logger.Entries).Contains(entry => entry.Contains("does not exist", StringComparison.Ordinal));
            await Assert.That(logger.Entries).Contains(entry => entry.Contains("has no furion-plugin.json", StringComparison.Ordinal));
            await Assert.That(logger.Entries).Contains(entry => entry.Contains("is unreadable or invalid", StringComparison.Ordinal));
            await Assert.That(logger.Entries).Contains(entry => entry.Contains("were skipped", StringComparison.Ordinal));
        }
        finally
        {
            Delete(noManifest);
            Delete(badManifest);
        }
    }

    /// <summary>
    /// 验证非法路径警告跳过
    /// </summary>
    [Test]
    public async Task Resolve_InvalidPath_WarnsAndSkips()
    {
        var logger = new RecordingLogger();

        var resolution = Resolver(new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                DeveloperPaths = ["\0"],
            },
        }, logger).Resolve();

        await Assert.That(resolution.Plugins).IsEmpty();
        await Assert.That(logger.Entries).Contains(entry => entry.Contains("is not a valid path", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证环境变量声明的目录按第二优先级解析
    /// </summary>
    [Test]
    public async Task Resolve_EnvironmentVariable_Resolves()
    {
        var directory = CreatePluginDirectory("dev-environment");
        try
        {
            Environment.SetEnvironmentVariable(DeveloperPathsEnvironmentVariable, Path.PathSeparator + directory + Path.PathSeparator + Path.PathSeparator);
            var logger = new RecordingLogger();

            var resolution = Resolver(new FurionOptions(), logger).Resolve();

            var plugin = (await Assert.That(resolution.Plugins).HasSingleItem())!;
            await Assert.That(plugin.PluginId).IsEqualTo("dev-environment");
            await Assert.That(resolution.Source).IsEqualTo(FurionDeveloperPluginSource.Environment);
        }
        finally
        {
            Delete(directory);
        }
    }

    /// <summary>
    /// 验证空白环境变量不产生候选
    /// </summary>
    [Test]
    public async Task Resolve_BlankEnvironmentVariable_Skips()
    {
        Environment.SetEnvironmentVariable(DeveloperPathsEnvironmentVariable, " ");

        var resolution = Resolver(new FurionOptions(), new RecordingLogger()).Resolve();

        await Assert.That(resolution.Plugins).IsEmpty();
        await Assert.That(resolution.Source).IsEqualTo(FurionDeveloperPluginSource.Production);
    }

    /// <summary>
    /// 验证约定根目录通配扫描命中已构建项目并跳过未构建项目
    /// </summary>
    [Test]
    public async Task Resolve_DeveloperDirectory_ScansConventionOutputs()
    {
        var root = TestHelpers.CreateTempDirectory();
        try
        {
            var output = Path.Combine(root, "Alpha", "bin", ConfigurationDirectoryName(), TargetFrameworkDirectoryName());
            Directory.CreateDirectory(output);
            WriteProjectFile(Path.Combine(root, "Alpha"));
            TestHelpers.WriteManifest(output, TestHelpers.Manifest("dev-root"));
            Directory.CreateDirectory(Path.Combine(root, "Beta"));
            WriteProjectFile(Path.Combine(root, "Beta"));
            var logger = new RecordingLogger();

            var resolution = Resolver(new FurionOptions
            {
                PluginHost = new FurionPluginHostOptions
                {
                    DeveloperDirectory = root,
                },
            }, logger).Resolve();

            var plugin = (await Assert.That(resolution.Plugins).HasSingleItem())!;
            await Assert.That(plugin.PluginId).IsEqualTo("dev-root");
            await Assert.That(resolution.Source).IsEqualTo(FurionDeveloperPluginSource.Root);
            await Assert.That((await Assert.That(resolution.Directories).HasSingleItem())!).IsEqualTo(Normalize(output));
            await Assert.That(logger.Entries).Contains(entry => entry.Contains("Beta", StringComparison.Ordinal) && entry.Contains("output", StringComparison.Ordinal));
        }
        finally
        {
            Delete(root);
        }
    }

    /// <summary>
    /// 验证约定根目录缺失或空白时跳过
    /// </summary>
    [Test]
    public async Task Resolve_DeveloperDirectoryMissingOrBlank_Skips()
    {
        var missing = Path.Combine(TestHelpers.CreateTempDirectory(), "ghost-root");
        var logger = new RecordingLogger();

        var resolution = Resolver(new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                DeveloperDirectory = missing,
            },
        }, logger).Resolve();

        await Assert.That(resolution.Plugins).IsEmpty();
        await Assert.That(logger.Entries).Contains(entry => entry.Contains("Developer plugin root", StringComparison.Ordinal) && entry.Contains("does not exist", StringComparison.Ordinal));

        var blankResolution = Resolver(new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                DeveloperDirectory = " ",
            },
        }, new RecordingLogger()).Resolve();

        await Assert.That(blankResolution.Source).IsEqualTo(FurionDeveloperPluginSource.Production);
    }

    /// <summary>
    /// 验证同名插件按优先级判定且高优先级来源保留
    /// </summary>
    [Test]
    public async Task Resolve_SamePluginId_HigherPrioritySourceWins()
    {
        var explicitDirectory = CreatePluginDirectory("dev-duplicate", "1.0.0");
        var environmentDirectory = CreatePluginDirectory("dev-duplicate", "9.9.9");
        try
        {
            Environment.SetEnvironmentVariable(DeveloperPathsEnvironmentVariable, environmentDirectory);
            var logger = new RecordingLogger();

            var resolution = Resolver(new FurionOptions
            {
                PluginHost = new FurionPluginHostOptions
                {
                    DeveloperPaths = [explicitDirectory],
                },
            }, logger).Resolve();

            var plugin = (await Assert.That(resolution.Plugins).HasSingleItem())!;
            await Assert.That(plugin.Version).IsEqualTo("1.0.0");
            await Assert.That(resolution.Source).IsEqualTo(FurionDeveloperPluginSource.Explicit);
            await Assert.That(logger.Entries).Contains(entry => entry.Contains("shadowed", StringComparison.Ordinal));
        }
        finally
        {
            Delete(explicitDirectory);
            Delete(environmentDirectory);
        }
    }

    /// <summary>
    /// 验证同一目录被多个来源声明时只保留一次
    /// </summary>
    [Test]
    public async Task Resolve_SameDirectoryDeclaredTwice_FirstDeclarationWins()
    {
        var directory = CreatePluginDirectory("dev-same-directory");
        try
        {
            Environment.SetEnvironmentVariable(DeveloperPathsEnvironmentVariable, directory + Path.DirectorySeparatorChar);
            var logger = new RecordingLogger();

            var resolution = Resolver(new FurionOptions
            {
                PluginHost = new FurionPluginHostOptions
                {
                    DeveloperPaths = [directory],
                },
            }, logger).Resolve();

            await Assert.That(resolution.Plugins).HasSingleItem();
            await Assert.That(resolution.Directories).HasSingleItem();
            await Assert.That(logger.Entries).Contains(entry => entry.Contains("more than one source", StringComparison.Ordinal));
        }
        finally
        {
            Delete(directory);
        }
    }

    /// <summary>
    /// 验证目录大小写差异按同一目录判定
    /// </summary>
    [Test]
    public async Task Resolve_DirectoryCaseVariant_Deduplicates()
    {
        Skip.Unless(OperatingSystem.IsWindows(), "Windows filesystem resolves directory names case-insensitively.");
        var directory = CreatePluginDirectory("dev-case");
        try
        {
            var logger = new RecordingLogger();

            var resolution = Resolver(new FurionOptions
            {
                PluginHost = new FurionPluginHostOptions
                {
                    DeveloperPaths = [directory, directory.ToUpperInvariant()],
                },
            }, logger).Resolve();

            await Assert.That(resolution.Plugins).HasSingleItem();
            await Assert.That(logger.Entries).Contains(entry => entry.Contains("more than one source", StringComparison.Ordinal));
        }
        finally
        {
            Delete(directory);
        }
    }

    /// <summary>
    /// 验证大小写敏感文件系统上仅大小写不同的两个真实目录都保留
    /// </summary>
    [Test]
    public async Task Resolve_CaseVariantDistinctDirectories_KeepsBoth()
    {
        Skip.When(OperatingSystem.IsWindows() || OperatingSystem.IsMacOS(), "Only a case-sensitive filesystem keeps two directories whose names differ by case apart.");
        var parent = TestHelpers.CreateTempDirectory();
        var lower = Path.Combine(parent, "case-variant");
        var upper = Path.Combine(parent, "CASE-VARIANT");
        try
        {
            Directory.CreateDirectory(lower);
            Directory.CreateDirectory(upper);
            WriteManifest(lower, "dev-case-lower");
            WriteManifest(upper, "dev-case-upper");
            var logger = new RecordingLogger();

            var resolution = Resolver(new FurionOptions
            {
                PluginHost = new FurionPluginHostOptions
                {
                    DeveloperPaths = [lower, upper],
                },
            }, logger).Resolve();

            await Assert.That(resolution.Plugins).Count().IsEqualTo(2);
            await Assert.That(logger.Entries).DoesNotContain(entry => entry.Contains("more than one source", StringComparison.Ordinal));
        }
        finally
        {
            Delete(parent);
        }
    }

    /// <summary>
    /// 验证开发环境从约定根起点向上自动探测约定目录
    /// </summary>
    [Test]
    public async Task Resolve_DevelopmentEnvironment_AutoDiscoversConventionDirectory()
    {
        var root = TestHelpers.CreateTempDirectory();
        try
        {
            CreateAutoDiscoveredPlugin(root, "auto-probe-development");
            var logger = new RecordingLogger();

            var resolution = Resolver(new FurionOptions(), logger, "Development", conventionBase: root).Resolve();

            var plugin = (await Assert.That(resolution.Plugins).HasSingleItem())!;
            await Assert.That(plugin.PluginId).IsEqualTo("auto-probe-development");
            await Assert.That(resolution.Source).IsEqualTo(FurionDeveloperPluginSource.AutoDiscovery);
            await Assert.That((await Assert.That(resolution.Directories).HasSingleItem())!).Contains("auto-probe-development");
        }
        finally
        {
            Delete(root);
        }
    }

    /// <summary>
    /// 验证自动探测使用注入的约定根起点而不是进程基目录
    /// </summary>
    [Test]
    public async Task Resolve_AutoDiscovery_UsesInjectedRoot()
    {
        var root = TestHelpers.CreateTempDirectory();
        try
        {
            var output = CreateAutoDiscoveredPlugin(root, "auto-probe-injected");
            var logger = new RecordingLogger();

            var resolution = Resolver(new FurionOptions(), logger, "Development", conventionBase: root).Resolve();

            var plugin = (await Assert.That(resolution.Plugins).HasSingleItem())!;
            await Assert.That(plugin.PluginId).IsEqualTo("auto-probe-injected");
            await Assert.That(plugin.Directory).IsEqualTo(output);
            await Assert.That(resolution.Source).IsEqualTo(FurionDeveloperPluginSource.AutoDiscovery);
            await Assert.That(logger.Entries).Contains(entry => entry.Contains("stopped at", StringComparison.Ordinal) && entry.Contains(root, StringComparison.Ordinal));
        }
        finally
        {
            Delete(root);
        }
    }

    /// <summary>
    /// 验证非开发环境绝不自动探测
    /// </summary>
    [Test]
    public async Task Resolve_NonDevelopmentEnvironment_DoesNotAutoDiscover()
    {
        Skip.When(Debugger.IsAttached, "An attached debugger enables developer plugin discovery by design.");
        var root = TestHelpers.CreateTempDirectory();
        try
        {
            CreateAutoDiscoveredPlugin(root, "auto-probe-production");
            var logger = new RecordingLogger();

            var resolution = Resolver(new FurionOptions(), logger, "Production", conventionBase: root).Resolve();

            await Assert.That(resolution.Plugins).DoesNotContain(plugin => plugin.PluginId == "auto-probe-production");
            await Assert.That(resolution.Source).IsEqualTo(FurionDeveloperPluginSource.Production);
            await Assert.That(logger.Entries).Contains(entry => entry.Contains("auto discovery is skipped", StringComparison.Ordinal));
        }
        finally
        {
            Delete(root);
        }
    }

    /// <summary>
    /// 验证自动发现开关关闭后即使处于开发环境也不探测
    /// </summary>
    [Test]
    public async Task Resolve_AutoDiscoveryDisabled_DoesNotDiscover()
    {
        var root = TestHelpers.CreateTempDirectory();
        try
        {
            CreateAutoDiscoveredPlugin(root, "auto-probe-disabled");
            var logger = new RecordingLogger();

            var resolution = Resolver(new FurionOptions
            {
                PluginHost = new FurionPluginHostOptions
                {
                    DeveloperScanEnabled = false,
                },
            }, logger, "Development", conventionBase: root).Resolve();

            await Assert.That(resolution.Plugins).DoesNotContain(plugin => plugin.PluginId == "auto-probe-disabled");
            await Assert.That(logger.Entries).Contains(entry => entry.Contains("auto discovery is disabled", StringComparison.Ordinal));
        }
        finally
        {
            Delete(root);
        }
    }

    /// <summary>
    /// 验证无任何来源时回退生产路径
    /// </summary>
    [Test]
    public async Task Resolve_NoSourceConfigured_FallsBackToProduction()
    {
        var logger = new RecordingLogger();

        var resolution = Resolver(new FurionOptions(), logger).Resolve();

        await Assert.That(resolution.Source).IsEqualTo(FurionDeveloperPluginSource.Production);
        await Assert.That(resolution.Directories).IsEmpty();
        await Assert.That(resolution.Plugins).IsEmpty();
        await Assert.That(logger.Entries).Contains(entry => entry.Contains("No developer plugin source is configured", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证运行时框架名解析为目标框架目录名
    /// </summary>
    /// <param name="frameworkName">运行时框架名</param>
    /// <param name="expected">期望目标框架目录名</param>
    [Test]
    [Arguments(".NETCoreApp,Version=v11.0", "net11.0")]
    [Arguments(".NETCoreApp,Version=v8.0", "net8.0")]
    [Arguments(".NETStandard,Version=v2.0", "netstandard2.0")]
    [Arguments("", null)]
    [Arguments(null, null)]
    [Arguments("net11.0", null)]
    [Arguments(".NETCoreApp,Version=v", null)]
    public async Task TargetFramework_ParseFrameworkName_ResolvesDirectoryName(string? frameworkName, string? expected) => await Assert.That(FurionPluginTargetFramework.ParseFrameworkName(frameworkName)).IsEqualTo(expected);

    /// <summary>
    /// 验证目标框架目录识别
    /// </summary>
    /// <param name="directoryName">目录名</param>
    /// <param name="expected">期望识别结果</param>
    /// <param name="expectedTargetFramework">期望目标框架目录名</param>
    [Test]
    [Arguments("net11.0", true, "net11.0")]
    [Arguments("net9", true, "net9")]
    [Arguments("net11.0-windows", true, "net11.0-windows")]
    [Arguments("netstandard2.0", true, "netstandard2.0")]
    [Arguments("netstandard2.1", true, "netstandard2.1")]
    [Arguments("net", false, "")]
    [Arguments("net11.", false, "")]
    [Arguments("net11.x", false, "")]
    [Arguments("net11.0x", false, "")]
    [Arguments("netstandard", false, "")]
    [Arguments("Debug", false, "")]
    [Arguments("", false, "")]
    [Arguments(null, false, "")]
    public async Task TargetFramework_TryParse_AcceptsOnlyConventionDirectories(string? directoryName, bool expected, string expectedTargetFramework)
    {
        var parsed = FurionPluginTargetFramework.TryParse(directoryName, out var targetFramework);

        await Assert.That(parsed).IsEqualTo(expected);
        await Assert.That(targetFramework).IsEqualTo(expectedTargetFramework);
    }

    /// <summary>
    /// 验证运行时兼容判定
    /// </summary>
    /// <param name="targetFramework">候选目标框架目录名</param>
    /// <param name="hostTargetFramework">宿主目标框架目录名</param>
    /// <param name="expected">期望能否装载</param>
    [Test]
    [Arguments("net11.0", "net11.0", true)]
    [Arguments("net9.0", "net11.0", true)]
    [Arguments("netstandard2.0", "net11.0", true)]
    [Arguments("net11.0", null, true)]
    [Arguments("net", "net11.0", true)]
    public async Task TargetFramework_IsCompatible_RulesByHostRuntime(string targetFramework, string? hostTargetFramework, bool expected) => await Assert.That(FurionPluginTargetFramework.IsCompatible(targetFramework, hostTargetFramework)).IsEqualTo(expected);

    /// <summary>
    /// 验证宿主目标框架优先于其余候选
    /// </summary>
    /// <param name="targetFramework">候选目标框架目录名</param>
    /// <param name="hostTargetFramework">宿主目标框架目录名</param>
    /// <param name="expected">期望优先级</param>
    [Test]
    [Arguments("net11.0", "net11.0", 0)]
    [Arguments("net11.0", "net9.0", 2)]
    [Arguments("netstandard2.0", "net11.0", 1)]
    [Arguments("netstandard2.0", null, 1)]
    [Arguments("net9.0", null, 2)]
    public async Task TargetFramework_GetPriority_PrefersHostThenPortable(string targetFramework, string? hostTargetFramework, int expected) => await Assert.That(FurionPluginTargetFramework.GetPriority(targetFramework, hostTargetFramework)).IsEqualTo(expected);

    /// <summary>
    /// 验证宿主运行时目标框架由运行时解析
    /// </summary>
    [Test]
    public async Task TargetFramework_ResolveHostTargetFramework_IsResolved() => await Assert.That(FurionPluginTargetFramework.ResolveHostTargetFramework()).IsNotNull();

    /// <summary>
    /// 验证更高主版本输出按不兼容错误码拒绝
    /// </summary>
    [Test]
    public async Task Resolve_NewerTargetFrameworkOutput_RejectedWithCode()
    {
        var root = TestHelpers.CreateTempDirectory();
        try
        {
            var output = Path.Combine(root, "Gamma", "bin", ConfigurationDirectoryName(), NewerTargetFrameworkDirectoryName());
            Directory.CreateDirectory(output);
            WriteProjectFile(Path.Combine(root, "Gamma"));
            TestHelpers.WriteManifest(output, TestHelpers.Manifest("dev-newer"));
            var logger = new RecordingLogger();

            var resolution = Resolver(new FurionOptions
            {
                PluginHost = new FurionPluginHostOptions
                {
                    DeveloperDirectory = root,
                },
            }, logger).Resolve();

            await Assert.That(resolution.Plugins).IsEmpty();
            await Assert.That(resolution.Source).IsEqualTo(FurionDeveloperPluginSource.Production);
            await Assert.That(logger.Entries).Contains(entry => entry.Contains(FurionPluginVersionException.RuntimeIncompatibleCode, StringComparison.Ordinal) && entry.Contains("Gamma", StringComparison.Ordinal));
        }
        finally
        {
            Delete(root);
        }
    }

    /// <summary>
    /// 验证宿主目标框架输出优先于可移植输出
    /// </summary>
    [Test]
    public async Task Resolve_HostTargetFramework_PreferredOverPortable()
    {
        var root = TestHelpers.CreateTempDirectory();
        try
        {
            var project = Path.Combine(root, "Delta");
            WriteProjectFile(project);
            foreach (var (targetFramework, pluginId) in new[] { ("netstandard2.0", "dev-portable"), (TargetFrameworkDirectoryName(), "dev-host") })
            {
                var output = Path.Combine(project, "bin", ConfigurationDirectoryName(), targetFramework);
                Directory.CreateDirectory(output);
                TestHelpers.WriteManifest(output, TestHelpers.Manifest(pluginId));
            }

            var resolution = Resolver(new FurionOptions
            {
                PluginHost = new FurionPluginHostOptions
                {
                    DeveloperDirectory = root,
                },
            }, new RecordingLogger()).Resolve();

            await Assert.That((await Assert.That(resolution.Plugins).HasSingleItem())!.PluginId).IsEqualTo("dev-host");
        }
        finally
        {
            Delete(root);
        }
    }

    /// <summary>
    /// 验证非目标框架输出与无清单输出逐个跳过
    /// </summary>
    [Test]
    public async Task Resolve_OutputsWithoutManifest_Skip()
    {
        var root = TestHelpers.CreateTempDirectory();
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "Epsilon", "bin", ConfigurationDirectoryName(), "ref"));
            Directory.CreateDirectory(Path.Combine(root, "Zeta", "bin", ConfigurationDirectoryName(), TargetFrameworkDirectoryName()));
            WriteProjectFile(Path.Combine(root, "Epsilon"));
            WriteProjectFile(Path.Combine(root, "Zeta"));
            var logger = new RecordingLogger();

            var resolution = Resolver(new FurionOptions
            {
                PluginHost = new FurionPluginHostOptions
                {
                    DeveloperDirectory = root,
                },
            }, logger).Resolve();

            await Assert.That(resolution.Plugins).IsEmpty();
            await Assert.That(logger.Entries).Contains(entry => entry.Contains("Epsilon", StringComparison.Ordinal) && entry.Contains("target framework output", StringComparison.Ordinal));
            await Assert.That(logger.Entries).Contains(entry => entry.Contains("Zeta", StringComparison.Ordinal) && entry.Contains("loadable output", StringComparison.Ordinal));
        }
        finally
        {
            Delete(root);
        }
    }

    /// <summary>
    /// 验证清单声明的入口程序集存在时正常解析
    /// </summary>
    [Test]
    public async Task Resolve_EntryAssemblyPresent_Resolves()
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            TestHelpers.WriteManifest(directory, TestHelpers.Manifest("dev-entry-present", entry: "Present.dll"));
            File.WriteAllText(Path.Combine(directory, "Present.dll"), string.Empty);

            var resolution = Resolver(new FurionOptions
            {
                PluginHost = new FurionPluginHostOptions
                {
                    DeveloperPaths = [directory],
                },
            }, new RecordingLogger()).Resolve();

            var plugin = (await Assert.That(resolution.Plugins).HasSingleItem())!;
            await Assert.That(plugin.PluginId).IsEqualTo("dev-entry-present");
            await Assert.That(plugin.Directory).IsEqualTo(Normalize(directory));
        }
        finally
        {
            Delete(directory);
        }
    }

    /// <summary>
    /// 验证清单声明的入口程序集缺失时跳过
    /// </summary>
    [Test]
    public async Task Resolve_MissingEntryAssembly_Skips()
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            File.WriteAllText(Path.Combine(directory, FurionDefaults.ManifestFileName), JsonSerializer.Serialize(TestHelpers.Manifest("dev-entry-missing", entry: "Ghost.dll")));
            var logger = new RecordingLogger();

            var resolution = Resolver(new FurionOptions
            {
                PluginHost = new FurionPluginHostOptions
                {
                    DeveloperPaths = [directory],
                },
            }, logger).Resolve();

            await Assert.That(resolution.Plugins).IsEmpty();
            await Assert.That(logger.Entries).Contains(entry => entry.Contains("declares entry", StringComparison.Ordinal) && entry.Contains("Ghost.dll", StringComparison.Ordinal));
        }
        finally
        {
            Delete(directory);
        }
    }

    /// <summary>
    /// 验证依赖提供者先于消费者排列
    /// </summary>
    [Test]
    public async Task Resolve_DependencyOrder_ProviderFirst()
    {
        var consumerA = TestHelpers.CreateTempDirectory();
        var consumerB = TestHelpers.CreateTempDirectory();
        var provider = TestHelpers.CreateTempDirectory();
        try
        {
            WriteManifest(consumerA, "dev-consumer-a", ["furion>=6.0.0", "dev-provider>=1.0.0"]);
            WriteManifest(consumerB, "dev-consumer-b", ["dev-provider>=1.0.0"]);
            WriteManifest(provider, "dev-provider");

            var resolution = Resolver(new FurionOptions
            {
                PluginHost = new FurionPluginHostOptions
                {
                    DeveloperPaths = [consumerA, consumerB, provider],
                },
            }, new RecordingLogger()).Resolve();

            await Assert.That(resolution.Directories).IsEquivalentTo([Normalize(provider), Normalize(consumerA), Normalize(consumerB)], CollectionOrdering.Matching);
        }
        finally
        {
            Delete(consumerA);
            Delete(consumerB);
            Delete(provider);
        }
    }

    /// <summary>
    /// 验证循环依赖不丢条目并记警告
    /// </summary>
    [Test]
    public async Task Resolve_DependencyCycle_KeepsEveryPlugin()
    {
        var first = TestHelpers.CreateTempDirectory();
        var second = TestHelpers.CreateTempDirectory();
        try
        {
            WriteManifest(first, "dev-cycle-first", ["dev-cycle-second>=1.0.0"]);
            WriteManifest(second, "dev-cycle-second", ["dev-cycle-first>=1.0.0"]);
            var logger = new RecordingLogger();

            var resolution = Resolver(new FurionOptions
            {
                PluginHost = new FurionPluginHostOptions
                {
                    DeveloperPaths = [first, second],
                },
            }, logger).Resolve();

            await Assert.That(resolution.Plugins).Count().IsEqualTo(2);
            await Assert.That(logger.Entries).Contains(entry => entry.Contains("dependency cycle", StringComparison.Ordinal));
        }
        finally
        {
            Delete(first);
            Delete(second);
        }
    }

    /// <summary>
    /// 验证空约定根不终止探测且近端命中根生效
    /// </summary>
    [Test]
    public async Task Resolve_AutoDiscovery_EmptyRootContinuesToNearestHit()
    {
        var root = TestHelpers.CreateTempDirectory();
        try
        {
            var baseDirectory = Path.Combine(root, "host", "bin", ConfigurationDirectoryName());
            var emptyRoot = Path.Combine(baseDirectory, "plugins", "decoy");
            Directory.CreateDirectory(emptyRoot);
            WriteProjectFile(emptyRoot);

            var probe = Path.Combine(root, "plugins", "auto-probe-parent", "bin", ConfigurationDirectoryName(), TargetFrameworkDirectoryName());
            Directory.CreateDirectory(probe);
            WriteProjectFile(Path.Combine(root, "plugins", "auto-probe-parent"));
            TestHelpers.WriteManifest(probe, TestHelpers.Manifest("auto-probe-parent"));

            var logger = new RecordingLogger();

            var resolution = Resolver(new FurionOptions(), logger, "Development", conventionBase: baseDirectory).Resolve();

            await Assert.That((await Assert.That(resolution.Plugins).HasSingleItem())!.PluginId).IsEqualTo("auto-probe-parent");
            await Assert.That(logger.Entries).Contains(entry => entry.Contains("decoy", StringComparison.Ordinal) && entry.Contains("output", StringComparison.Ordinal));
            await Assert.That(logger.Entries).Contains(entry => entry.Contains("stopped at", StringComparison.Ordinal));
        }
        finally
        {
            Delete(root);
        }
    }

    /// <summary>
    /// 验证约定根同时支持 plugins/{group}/{project} 两级布局与一级布局
    /// </summary>
    [Test]
    public async Task Resolve_DeveloperDirectory_TwoLevelGroupLayout_DiscoversPlugins()
    {
        var root = TestHelpers.CreateTempDirectory();
        try
        {
            var oneLevelOutput = Path.Combine(root, "OneLevelPlugin", "bin", ConfigurationDirectoryName(), TargetFrameworkDirectoryName());
            Directory.CreateDirectory(oneLevelOutput);
            WriteProjectFile(Path.Combine(root, "OneLevelPlugin"));
            TestHelpers.WriteManifest(oneLevelOutput, TestHelpers.Manifest("dev-one-level"));

            var twoLevelOutput = Path.Combine(root, "GroupA", "TwoLevelPlugin", "bin", ConfigurationDirectoryName(), TargetFrameworkDirectoryName());
            Directory.CreateDirectory(twoLevelOutput);
            WriteProjectFile(Path.Combine(root, "GroupA", "TwoLevelPlugin"));
            TestHelpers.WriteManifest(twoLevelOutput, TestHelpers.Manifest("dev-two-level"));

            Directory.CreateDirectory(Path.Combine(root, "GroupB", "EmptyProject"));
            var logger = new RecordingLogger();

            var resolution = Resolver(new FurionOptions
            {
                PluginHost = new FurionPluginHostOptions
                {
                    DeveloperDirectory = root,
                },
            }, logger).Resolve();

            await Assert.That(resolution.Plugins).Count().IsEqualTo(2);
            await Assert.That(resolution.Plugins).Contains(plugin => plugin.PluginId == "dev-one-level");
            await Assert.That(resolution.Plugins).Contains(plugin => plugin.PluginId == "dev-two-level");
            await Assert.That(resolution.Source).IsEqualTo(FurionDeveloperPluginSource.Root);
        }
        finally
        {
            Delete(root);
        }
    }

    /// <summary>
    /// 验证解析缓存首次解析后复用同一份结果，解析委托只执行一次
    /// </summary>
    [Test]
    public async Task ResolutionCache_ResolvesOnlyOnce_ReusesResult()
    {
        var cache = new FurionDeveloperPluginResolutionCache();
        var calls = 0;

        FurionDeveloperPluginResolution Factory()
        {
            calls++;
            return new FurionDeveloperPluginResolution(FurionDeveloperPluginSource.Production, [], []);
        }

        var first = cache.GetOrResolve(Factory);
        var second = cache.GetOrResolve(Factory);

        await Assert.That(second).IsSameReferenceAs(first);
        await Assert.That(calls).IsEqualTo(1);
    }

    /// <summary>
    /// 验证非项目目录 Contracts 与已知构建目录不产生 Information 级候选或警告
    /// </summary>
    [Test]
    public async Task RootScan_NonProjectDirectories_ProduceNoInformation()
    {
        var root = TestHelpers.CreateTempDirectory();
        try
        {
            var output = Path.Combine(root, "RealPlugin", "bin", ConfigurationDirectoryName(), TargetFrameworkDirectoryName());
            Directory.CreateDirectory(output);
            WriteProjectFile(Path.Combine(root, "RealPlugin"));
            TestHelpers.WriteManifest(output, TestHelpers.Manifest("dev-real"));

            Directory.CreateDirectory(Path.Combine(root, "Contracts"));
            Directory.CreateDirectory(Path.Combine(root, "bin"));
            Directory.CreateDirectory(Path.Combine(root, "obj"));
            Directory.CreateDirectory(Path.Combine(root, "node_modules", "pkg"));

            var logger = new RecordingLogger();
            var resolution = Resolver(new FurionOptions
            {
                PluginHost = new FurionPluginHostOptions
                {
                    DeveloperDirectory = root,
                },
            }, logger).Resolve();

            var plugin = (await Assert.That(resolution.Plugins).HasSingleItem())!;
            await Assert.That(plugin.PluginId).IsEqualTo("dev-real");
            await Assert.That(logger.Entries).DoesNotContain(entry =>
                entry.StartsWith("Information:", StringComparison.Ordinal) &&
                (entry.Contains("Contracts", StringComparison.Ordinal) || entry.Contains("node_modules", StringComparison.Ordinal)));
        }
        finally
        {
            Delete(root);
        }
    }

    /// <summary>
    /// 验证显式配置的相对路径相对宿主 ContentRootPath 解析而非进程工作目录
    /// </summary>
    [Test]
    public async Task Resolve_RelativeExplicitPath_AnchoredToContentRoot()
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        var pluginDirectory = Path.Combine(contentRoot, "relative-plugin");
        Directory.CreateDirectory(pluginDirectory);
        TestHelpers.WriteManifest(pluginDirectory, TestHelpers.Manifest("dev-relative"));
        try
        {
            var environment = new TestHelpers.FakeEnvironment(contentRoot) { EnvironmentName = "Test" };
            var logger = new RecordingLogger();
            var resolver = new FurionDeveloperPluginResolver(new FurionOptions
            {
                PluginHost = new FurionPluginHostOptions
                {
                    DeveloperPaths = ["relative-plugin"],
                },
            }, environment, logger);

            var resolution = resolver.Resolve();

            var plugin = (await Assert.That(resolution.Plugins).HasSingleItem())!;
            await Assert.That(plugin.PluginId).IsEqualTo("dev-relative");
            await Assert.That(plugin.Directory).IsEqualTo(Path.TrimEndingDirectorySeparator(Path.GetFullPath(pluginDirectory)));
        }
        finally
        {
            Delete(contentRoot);
        }
    }

    /// <summary>
    /// 验证解析宿主服务把有效目录清单回写进大脑配置
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ResolutionHost_StartAsync_AppliesResolvedDirectories(CancellationToken cancellationToken)
    {
        var directory = CreatePluginDirectory("dev-host");
        try
        {
            var options = new FurionOptions
            {
                PluginHost = new FurionPluginHostOptions
                {
                    DeveloperPaths = [directory],
                },
            };
            var host = new FurionDeveloperPluginResolutionHost(options, HostEnvironment(), new RecordingLogger(), new FurionDeveloperPluginResolutionCache());

            await host.StartAsync(cancellationToken);

            await Assert.That((await Assert.That(options.PluginHost.DeveloperPaths).HasSingleItem())!).IsEqualTo(Normalize(directory));

            await host.StopAsync(cancellationToken);
        }
        finally
        {
            Delete(directory);
        }
    }

    /// <summary>
    /// 验证全部候选被跳过时解析宿主服务回写空清单
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ResolutionHost_NoSourceConfigured_ClearsDeveloperPaths(CancellationToken cancellationToken)
    {
        var missing = Path.Combine(TestHelpers.CreateTempDirectory(), "ghost");
        var options = new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                DeveloperPaths = [missing],
            },
        };
        var host = new FurionDeveloperPluginResolutionHost(options, HostEnvironment(), new RecordingLogger(), new FurionDeveloperPluginResolutionCache());

        await host.StartAsync(cancellationToken);

        await Assert.That(options.PluginHost.DeveloperPaths).IsEmpty();
    }

    /// <summary>
    /// 创建含清单的插件目录
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="version">插件版本，默认 1.0.0</param>
    /// <returns>插件目录绝对路径</returns>
    private static string CreatePluginDirectory(string pluginId, string version = "1.0.0")
    {
        var directory = TestHelpers.CreateTempDirectory();
        TestHelpers.WriteManifest(directory, TestHelpers.Manifest(pluginId, version: version));
        return directory;
    }

    /// <summary>
    /// 在项目目录写入占位项目文件，使其被识别为插件项目候选
    /// </summary>
    /// <param name="directory">插件项目目录</param>
    private static void WriteProjectFile(string directory)
    {
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, Path.GetFileName(directory) + ".csproj"), "<Project />");
    }

    /// <summary>
    /// 在目录内写入插件清单
    /// </summary>
    /// <param name="directory">插件目录</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="dependencies">依赖声明</param>
    private static void WriteManifest(string directory, string pluginId, string[]? dependencies = null) => TestHelpers.WriteManifest(directory, TestHelpers.Manifest(pluginId, dependencies));

    /// <summary>
    /// 在注入的约定根起点下创建自动探测约定目录
    /// </summary>
    /// <param name="conventionBase">注入的约定根起点目录</param>
    /// <param name="pluginId">插件标识</param>
    /// <returns>插件输出目录绝对路径</returns>
    private static string CreateAutoDiscoveredPlugin(string conventionBase, string pluginId)
    {
        var directory = Path.Combine(conventionBase, "plugins", pluginId, "bin", ConfigurationDirectoryName(), TargetFrameworkDirectoryName());
        Directory.CreateDirectory(directory);
        WriteProjectFile(Path.Combine(conventionBase, "plugins", pluginId));
        TestHelpers.WriteManifest(directory, TestHelpers.Manifest(pluginId));
        return directory;
    }

    /// <summary>
    /// 删除目录树
    /// </summary>
    /// <param name="path">目录路径</param>
    private static void Delete(string path)
    {
        if (Directory.Exists(path))
        {
            Directory.Delete(path, recursive: true);
        }
    }

    /// <summary>
    /// 解析候选目录的规范化绝对路径
    /// </summary>
    /// <param name="directory">目录路径</param>
    /// <returns>规范化绝对路径</returns>
    private static string Normalize(string directory) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));

    /// <summary>
    /// 解析当前构建配置目录名
    /// </summary>
    /// <returns>构建配置目录名</returns>
    private static string ConfigurationDirectoryName()
    {
#if DEBUG
        return "Debug";
#else
        return "Release";
#endif
    }

    /// <summary>
    /// 解析宿主运行时目标框架目录名
    /// </summary>
    /// <returns>宿主目标框架目录名</returns>
    private static string TargetFrameworkDirectoryName() => FurionPluginTargetFramework.ResolveHostTargetFramework() ?? ("net" + Environment.Version.Major + ".0");

    /// <summary>
    /// 解析高于宿主主版本的目标框架目录名
    /// </summary>
    /// <returns>更高主版本目标框架目录名</returns>
    private static string NewerTargetFrameworkDirectoryName() => "net" + (HostMajorVersion() + 1) + ".0";

    /// <summary>
    /// 解析宿主运行时主版本
    /// </summary>
    /// <returns>宿主主版本号</returns>
    private static int HostMajorVersion()
    {
        var major = 0;
        foreach (var character in TargetFrameworkDirectoryName().AsSpan(3))
        {
            if (!char.IsAsciiDigit(character))
            {
                break;
            }

            major = (major * 10) + (character - '0');
        }

        return major;
    }

    /// <summary>
    /// 创建非开发环境替身
    /// </summary>
    /// <param name="environmentName">环境名，默认 Test</param>
    /// <returns>宿主环境替身</returns>
    private static TestHelpers.FakeEnvironment HostEnvironment(string environmentName = "Test") => new(AppContext.BaseDirectory) { EnvironmentName = environmentName };

    /// <summary>
    /// 创建开发模式插件解析器
    /// </summary>
    /// <param name="options">大脑配置</param>
    /// <param name="logger">日志记录器</param>
    /// <param name="environmentName">环境名，默认 Test</param>
    /// <param name="conventionBase">自动探测约定根起点，空时用进程基目录</param>
    /// <returns>开发模式插件解析器</returns>
    private static FurionDeveloperPluginResolver Resolver(FurionOptions options, RecordingLogger logger,
        string environmentName = "Test", string? conventionBase = null)
    {
        if (conventionBase is not null)
        {
            options.PluginHost.DeveloperConventionBaseDirectory = conventionBase;
        }

        return new(options, HostEnvironment(environmentName), logger);
    }

    /// <summary>
    /// 把日志条目收进列表的内存日志记录器
    /// </summary>
    /// <remarks>
    /// 每条日志连级别前缀一起追加到公开的 Entries 列表。
    /// 供断言检查开发模式解析器输出了哪些日志。
    /// </remarks>
    private sealed class RecordingLogger : ILogger<FurionDeveloperPluginResolver>
    {
        /// <summary>
        /// 日志条目
        /// </summary>
        public List<string> Entries { get; } = [];

        /// <inheritdoc />
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        /// <inheritdoc />
        public bool IsEnabled(LogLevel logLevel) => true;

        /// <inheritdoc />
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) => Entries.Add(logLevel + ":" + formatter(state, exception));
    }
}
