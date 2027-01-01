// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Dependency;
using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using System.Globalization;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 插件清单多语言文件的解析与本地化测试
/// </summary>
/// <remarks>
/// 覆盖文件与插件清单放在一起，文件名形如 <c>furion-plugin.zh-Hans.json</c>。
/// 白名单只允许 <c>name</c>、<c>description</c> 与 <c>endpoints</c> 里的 <c>description</c>。
/// 文化名非法、字段不在白名单或引用不存在的端点都拒绝。
/// </remarks>
public sealed class FurionManifestLocalizationTests
{
    /// <summary>
    /// 验证覆盖文件白名单字段解析
    /// </summary>
    [Test]
    public async Task ParseLocalization_AllFields()
    {
        var manifest = new FurionPluginManifest { Id = "demo", Name = "demo", Version = "1.0.0", Endpoints = [new FurionPluginEndpoint { Method = "GET", Path = "/list", Handler = "Demo:List" }] };

        var overlay = FurionManifestLocalizationParser.ParseLocalization("""{"name":"Name","description":"Desc","endpoints":[{"method":"GET","path":"/list","description":"List"}]}""", "zh-Hans", manifest);

        await Assert.That(overlay.Name).IsEqualTo("Name");
        await Assert.That(overlay.Description).IsEqualTo("Desc");
        var route = (await Assert.That(overlay.Endpoints).HasSingleItem())!;
        await Assert.That(route.Description).IsEqualTo("List");
    }

    /// <summary>
    /// 验证空白名称覆盖被拒绝
    /// </summary>
    [Test]
    public async Task ParseLocalization_BlankName_Rejected()
    {
        var manifest = new FurionPluginManifest { Id = "demo", Name = "demo", Version = "1.0.0" };

        var exception = (await Assert.That(() => FurionManifestLocalizationParser.ParseLocalization("""{"name":"   "}""", "zh-Hans", manifest)).ThrowsExactly<FurionPluginPackageException>())!;

        await Assert.That((IReadOnlyList<string>)exception.Details!).Contains(detail => detail.Contains("must not be blank", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证空白描述覆盖被拒绝
    /// </summary>
    [Test]
    public async Task ParseLocalization_BlankDescription_Rejected()
    {
        var manifest = new FurionPluginManifest { Id = "demo", Name = "demo", Version = "1.0.0" };

        var exception = (await Assert.That(() => FurionManifestLocalizationParser.ParseLocalization("""{"description":"   "}""", "zh-Hans", manifest)).ThrowsExactly<FurionPluginPackageException>())!;

        await Assert.That((IReadOnlyList<string>)exception.Details!).Contains(detail => detail.Contains("must not be blank", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证空白端点描述覆盖被拒绝
    /// </summary>
    [Test]
    public async Task ParseLocalization_BlankEndpointDescription_Rejected()
    {
        var manifest = new FurionPluginManifest { Id = "demo", Name = "demo", Version = "1.0.0", Endpoints = [new FurionPluginEndpoint { Method = "GET", Path = "/list", Handler = "Demo:List" }] };

        var exception = (await Assert.That(() => FurionManifestLocalizationParser.ParseLocalization("""{"endpoints":[{"method":"GET","path":"/list","description":"   "}]}""", "zh-Hans", manifest)).ThrowsExactly<FurionPluginPackageException>())!;

        await Assert.That((IReadOnlyList<string>)exception.Details!).Contains(detail => detail.Contains("must not be blank", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证覆盖文件变化后本地化结果重新读取
    /// </summary>
    [Test]
    public async Task Resolve_OverlayChanged_ReReads()
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var baseManifest = new FurionPluginManifest { Id = "demo", Name = "Base", Version = "1.0.0" };
            var overlay = Path.Combine(directory, "furion-plugin.zh-CN.json");
            File.WriteAllText(overlay, """{"name":"旧名"}""");
            var localizer = new FurionManifestLocalizer(NullLogger<FurionManifestLocalizer>.Instance);

            await Assert.That(localizer.Resolve(directory, baseManifest, "zh-CN").Name).IsEqualTo("旧名");

            File.WriteAllText(overlay, """{"name":"新名"}""");
            File.SetLastWriteTimeUtc(overlay, DateTime.UtcNow.AddSeconds(1));

            await Assert.That(localizer.Resolve(directory, baseManifest, "zh-CN").Name).IsEqualTo("新名");
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory, wait: true);
        }
    }

    /// <summary>
    /// 验证覆盖文件被独占锁定时回退基清单
    /// </summary>
    /// <remarks>
    /// 插件卸载与本地化读取并发时，覆盖文件可能瞬间不可读。
    /// 读取失败只能回退基清单，不能把 IO 异常穿透到请求线程。
    /// 只在 Windows 上运行，其他平台允许并发读取。
    /// </remarks>
    [Test]
    public async Task Resolve_OverlayFileLocked_FallsBackToBaseManifest()
    {
        Skip.Unless(OperatingSystem.IsWindows(), "Exclusive file sharing is enforced on Windows; other platforms allow concurrent reads.");

        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var baseManifest = new FurionPluginManifest { Id = "demo", Name = "Base", Version = "1.0.0" };
            var overlay = Path.Combine(directory, "furion-plugin.zh-CN.json");
            File.WriteAllText(overlay, """{"name":"锁定"}""");
            var localizer = new FurionManifestLocalizer(NullLogger<FurionManifestLocalizer>.Instance);
            using var exclusive = new FileStream(overlay, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

            var resolved = localizer.Resolve(directory, baseManifest, "zh-CN");

            await Assert.That(resolved.Name).IsEqualTo("Base")
                .Because("an unreadable overlay must fall back to the base manifest instead of propagating IOException.");
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory, wait: true);
        }
    }

    /// <summary>
    /// 验证相同输入的重复解析返回一致结果
    /// </summary>
    [Test]
    public async Task Resolve_SameInput_ReturnsSameContent()
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var baseManifest = new FurionPluginManifest { Id = "demo", Name = "Base", Version = "1.0.0" };
            File.WriteAllText(Path.Combine(directory, "furion-plugin.en.json"), """{"name":"English"}""");
            var localizer = new FurionManifestLocalizer(NullLogger<FurionManifestLocalizer>.Instance);

            var first = localizer.Resolve(directory, baseManifest, "en");
            var second = localizer.Resolve(directory, baseManifest, "en");

            await Assert.That(second.Name).IsEqualTo(first.Name);
            await Assert.That(second.Name).IsEqualTo("English");
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory, wait: true);
        }
    }

    /// <summary>
    /// 验证菜单覆盖字段被拒绝
    /// </summary>
    /// <remarks>
    /// 菜单只在插件前端用 <c>context.nav.registerMenu</c> 注册。
    /// 覆盖文件白名单只含 <c>name</c>、<c>description</c> 与 <c>endpoints</c> 里的 <c>description</c>。
    /// </remarks>
    [Test]
    public async Task ParseLocalization_MenusField_Rejected()
    {
        var manifest = new FurionPluginManifest { Id = "demo", Name = "demo", Version = "1.0.0", Endpoints = [new FurionPluginEndpoint { Method = "GET", Path = "/list", Handler = "Demo:List" }] };

        var exception = (await Assert.That(() => FurionManifestLocalizationParser.ParseLocalization("""{"menus":[{"id":"m1","label":"Menu"}]}""", "en", manifest)).ThrowsExactly<FurionPluginPackageException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.package.invalid_manifest");
        await Assert.That((IReadOnlyList<string>)exception.Details!).Contains(detail => detail.Contains("not allowed", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证合法文化名被接受
    /// </summary>
    /// <param name="culture">区域文化名</param>
    [Test]
    [Arguments("zh")]
    [Arguments("zh-Hans")]
    [Arguments("en-US")]
    [Arguments("pt-BR-xx")]
    [Arguments("es-419")]
    public async Task IsValidCultureName_Valid(string culture) => await Assert.That(FurionManifestLocalizationParser.IsValidCultureName(culture)).IsTrue();

    /// <summary>
    /// 验证非法文化名被拒绝
    /// </summary>
    /// <param name="culture">区域文化名</param>
    [Test]
    [Arguments("z")]
    [Arguments("zh-")]
    [Arguments("zh_hans")]
    [Arguments("zh-Hans-LongSegment")]
    [Arguments("123")]
    public async Task IsValidCultureName_Invalid(string culture) => await Assert.That(FurionManifestLocalizationParser.IsValidCultureName(culture)).IsFalse();

    /// <summary>
    /// 验证非法文化名拒绝解析
    /// </summary>
    [Test]
    public async Task ParseLocalization_InvalidCulture_Throws()
    {
        var exception = (await Assert.That(() => FurionManifestLocalizationParser.ParseLocalization("{}", "123", TestHelpers.Manifest("demo"))).ThrowsExactly<FurionPluginPackageException>())!;
        await Assert.That(exception.Code).IsEqualTo("plugin.package.invalid_manifest");

        await Assert.That((IReadOnlyList<string>)exception.Details!).Contains(detail => detail.Contains("invalid", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// 验证白名单外字段与交叉引用拒绝
    /// </summary>
    [Test]
    public async Task ParseLocalization_UnknownFieldAndMissingRefs_Rejected()
    {
        var manifest = TestHelpers.Manifest("demo");

        var unknown = (await Assert.That(() => FurionManifestLocalizationParser.ParseLocalization("""{"entry":"x"}""", "en", manifest)).ThrowsExactly<FurionPluginPackageException>())!;
        await Assert.That(unknown.Code).IsEqualTo("plugin.package.invalid_manifest");
        await Assert.That((IReadOnlyList<string>)unknown.Details!).Contains(detail => detail.Contains("not allowed", StringComparison.Ordinal));

        var menus = (await Assert.That(() => FurionManifestLocalizationParser.ParseLocalization("""{"menus":[{"id":"m1","label":"m"}]}""", "en", manifest)).ThrowsExactly<FurionPluginPackageException>())!;
        await Assert.That(menus.Code).IsEqualTo("plugin.package.invalid_manifest");
        await Assert.That((IReadOnlyList<string>)menus.Details!).Contains(detail => detail.Contains("not allowed", StringComparison.Ordinal));

        var missingRoute = (await Assert.That(() => FurionManifestLocalizationParser.ParseLocalization("""{"endpoints":[{"method":"GET","path":"/ghost","description":"x"}]}""", "en", manifest)).ThrowsExactly<FurionPluginPackageException>())!;
        await Assert.That(missingRoute.Code).IsEqualTo("plugin.package.invalid_manifest");
        await Assert.That((IReadOnlyList<string>)missingRoute.Details!).Contains(detail => detail.Contains("does not exist", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证空覆盖与非对象根拒绝
    /// </summary>
    [Test]
    public async Task ParseLocalization_EmptyOrNonObject_Rejected()
    {
        var manifest = TestHelpers.Manifest("demo");

        var empty = (await Assert.That(() => FurionManifestLocalizationParser.ParseLocalization("{}", "en", manifest)).ThrowsExactly<FurionPluginPackageException>())!;
        await Assert.That(empty.Code).IsEqualTo("plugin.package.invalid_manifest");
        await Assert.That((IReadOnlyList<string>)empty.Details!).Contains(detail => detail.Contains("no localizable", StringComparison.Ordinal));

        var nonObject = (await Assert.That(() => FurionManifestLocalizationParser.ParseLocalization("[]", "en", manifest)).ThrowsExactly<FurionPluginPackageException>())!;
        await Assert.That(nonObject.Code).IsEqualTo("plugin.package.invalid_manifest");
        await Assert.That((IReadOnlyList<string>)nonObject.Details!).Contains(detail => detail.Contains("JSON object", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证解析链回退与合并
    /// </summary>
    [Test]
    public async Task Localizer_ResolveChainAndMerge()
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var baseManifest = new FurionPluginManifest { Id = "demo", Name = "演示", Version = "1.0.0", Endpoints = [new FurionPluginEndpoint { Method = "GET", Path = "/list", Handler = "Demo:List", Description = "列表" }, new FurionPluginEndpoint { Method = "GET", Path = "/other", Handler = "Demo:List", Description = "其他" }, new FurionPluginEndpoint { Method = "POST", Path = "/list", Handler = "Demo:List", Description = "提交" }] };
            File.WriteAllText(Path.Combine(directory, "furion-plugin.zh-Hans.json"), """{"name":"中文名","description":"中文描述","endpoints":[{"method":"GET","path":"/list","description":"列表页"},{"method":"GET","path":"/other"},{"method":"POST","path":"/list","description":"提交页"}]}""");
            var localizer = CreateLocalizer();

            var resolved = localizer.Resolve(directory, baseManifest, "zh-Hans");

            await Assert.That(resolved.Name).IsEqualTo("中文名");
            await Assert.That(resolved.Description).IsEqualTo("中文描述");
            await Assert.That(resolved.Endpoints).Count().IsEqualTo(3);
            await Assert.That(resolved.Endpoints.First(endpoint => endpoint.Method == "POST").Description).IsEqualTo("提交页");
            await Assert.That(resolved.Endpoints.First(endpoint => endpoint.Path == "/list").Description).IsEqualTo("列表页");
            await Assert.That(resolved.Endpoints.First(endpoint => endpoint.Path == "/other").Description).IsEqualTo("其他");

            var englishFallback = localizer.Resolve(directory, baseManifest, "fr-FR");
            await Assert.That(englishFallback.Name).IsEqualTo("演示");
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory, wait: true);
        }
    }

    /// <summary>
    /// 验证覆盖文件匹配不区分文化名大小写
    /// </summary>
    [Test]
    public async Task Localizer_CultureCaseDiffersFromFileName_ResolvesOverlay()
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var baseManifest = TestHelpers.Manifest("demo");
            File.WriteAllText(Path.Combine(directory, "furion-plugin.zh-Hans.json"), """{"name":"中文名"}""");
            var localizer = CreateLocalizer();

            var resolved = localizer.Resolve(directory, baseManifest, "zh-hans");

            await Assert.That(resolved.Name).IsEqualTo("中文名");
            await Assert.That(localizer.GetAvailableCultures(directory)).IsEquivalentTo(["zh-hans"], CollectionOrdering.Matching);
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory, wait: true);
        }
    }

    /// <summary>
    /// 验证安装后新增覆盖文件会被重新读取
    /// </summary>
    [Test]
    public async Task Localizer_OverlayAdded_ReReads()
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var baseManifest = new FurionPluginManifest { Id = "demo", Name = "Base", Version = "1.0.0" };
            var localizer = CreateLocalizer();
            await Assert.That(localizer.Resolve(directory, baseManifest, "zh-CN").Name).IsEqualTo("Base");

            File.WriteAllText(Path.Combine(directory, "furion-plugin.zh-CN.json"), """{"name":"中文名"}""");
            Directory.SetLastWriteTimeUtc(directory, DateTime.UtcNow.AddSeconds(2));

            await Assert.That(localizer.Resolve(directory, baseManifest, "zh-CN").Name).IsEqualTo("中文名");
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory, wait: true);
        }
    }

    /// <summary>
    /// 验证没有覆盖文件时展平副本逐项保留基清单字段
    /// </summary>
    /// <remarks>
    /// 展平副本漏拷清单字段即失败。
    /// </remarks>
    [Test]
    public async Task Localizer_ResolveWithoutOverlay_PreservesEveryManifestField()
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var manifest = new FurionPluginManifest
            {
                Schema = "https://furion.net/schema/plugin.json",
                Id = "demo",
                Name = "演示",
                Version = "1.2.3",
                TargetFurionVersion = "6",
                PackageSha256 = new string('A', 64),
                Description = "描述",
                Author = "作者",
                Company = "公司",
                Contact = new FurionPluginContact { Email = "a@example.com", Url = "https://example.com" },
                License = "MIT",
                Repository = "https://example.com/repo",
                Dependencies = [FurionPluginDependency.Parse("other>=1.0.0")],
                NuGetPackages = new Dictionary<string, string> { ["Sample"] = "1.0.0" },
                Entry = "Demo.dll",
                Shape = FurionPluginShape.InProcess,
                IsSystem = true,
                Endpoints =
                [
                    new FurionPluginEndpoint
                    {
                        Method = "GET",
                        Path = "/list",
                        Handler = "Demo:List",
                        Description = "列表",
                        Permission = "demo.view",
                        Integrity = new string('B', 64),
                        InteropOnly = true,
                        Tags = ["tag-1"],
                        InteropCallers = ["other"],
                        Realms = ["host", "self"]
                    }
                ],
                Frontend = new FurionPluginFrontend { Path = "wwwroot", Entry = "index.html" },
                MountAt = FurionPluginMountSlot.Admin,
                Licensing = new FurionPluginLicensing { Required = true },
                SharedContracts = ["Furion.Abstractions"],
                TargetFrameworks = ["net11.0"],
                Extensions = new Dictionary<string, JsonElement> { ["custom"] = JsonSerializer.SerializeToElement(true) }
            };

            var resolved = CreateLocalizer().Resolve(directory, manifest, "fr-FR");

            foreach (var property in typeof(FurionPluginManifest).GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (property.Name == nameof(FurionPluginManifest.Endpoints))
                {
                    continue;
                }

                await Assert.That(property.GetValue(resolved)).IsEqualTo(property.GetValue(manifest));
            }

            var endpoint = (await Assert.That(resolved.Endpoints).HasSingleItem())!;
            foreach (var property in typeof(FurionPluginEndpoint).GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                await Assert.That(property.GetValue(endpoint)).IsEqualTo(property.GetValue(manifest.Endpoints[0]));
            }
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory, wait: true);
        }
    }

    /// <summary>
    /// 验证本地化合并保留管理契约清单
    /// </summary>
    [Test]
    public async Task Localizer_ResolveWithOverlay_PreservesAdministrationContracts()
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var manifest = new FurionPluginManifest
            {
                Id = "demo",
                Name = "demo-name",
                Version = "1.0.0",
                Entry = "Demo.dll",
                AdministrationContracts = ["Acme.Contracts.IAuditStore"]
            };
            File.WriteAllText(Path.Combine(directory, "furion-plugin.en.json"), """{"name":"Demo"}""");
            var localizer = CreateLocalizer();

            var resolved = localizer.Resolve(directory, manifest, "en");

            await Assert.That(resolved.Name).IsEqualTo("Demo");
            await Assert.That(resolved.AdministrationContracts).IsEquivalentTo(["Acme.Contracts.IAuditStore"], CollectionOrdering.Matching);
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory, wait: true);
        }
    }

    /// <summary>
    /// 验证篡改的覆盖文件被跳过且可用文化可枚举
    /// </summary>
    [Test]
    public async Task Localizer_TamperedFile_SkippedAndCulturesEnumerated()
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var baseManifest = TestHelpers.Manifest("demo");
            File.WriteAllText(Path.Combine(directory, "furion-plugin.en.json"), "not-json{{");
            var localizer = CreateLocalizer();

            var resolved = localizer.Resolve(directory, baseManifest, "en");

            await Assert.That(resolved.Name).IsEqualTo("demo-name");
            await Assert.That(localizer.GetAvailableCultures(directory)).IsEquivalentTo(["en"], CollectionOrdering.Matching);
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory, wait: true);
        }
    }

    /// <summary>
    /// 验证安装期非法覆盖文件被拒绝
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Install_InvalidOverlay_Rejected(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        var manifest = TestHelpers.Manifest("demo");

        var exception = (await Assert.That(async () => await testContext.Registry.InstallAsync(TestHelpers.Package(("furion-plugin.json", JsonSerializer.Serialize(manifest)), ("furion-plugin.en.json", """{"entry":"x"}""")), null, cancellationToken)).ThrowsExactly<FurionPluginPackageException>())!;
        await Assert.That(exception.Code).IsEqualTo("plugin.package.invalid_manifest");

        await Assert.That((IReadOnlyList<string>)exception.Details!).Contains(detail => detail.Contains("not allowed", StringComparison.Ordinal));
        await Assert.That(testContext.Registry.Installed).IsEmpty();
    }

    /// <summary>
    /// 验证安装期覆盖文件含菜单字段即被拒绝
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Install_MenusOverlay_Rejected(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        var manifest = TestHelpers.Manifest("demo");

        var exception = (await Assert.That(async () => await testContext.Registry.InstallAsync(TestHelpers.Package(("furion-plugin.json", JsonSerializer.Serialize(manifest)), (manifest.Entry!, "stub"), ("furion-plugin.en.json", """{"menus":[{"id":"m1","label":"Menu"}]}""")), new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken)).ThrowsExactly<FurionPluginPackageException>())!;
        await Assert.That(exception.Code).IsEqualTo("plugin.package.invalid_manifest");

        await Assert.That((IReadOnlyList<string>)exception.Details!).Contains(detail => detail.Contains("not allowed", StringComparison.Ordinal));
        await Assert.That(testContext.Registry.Installed).IsEmpty();
    }

    /// <summary>
    /// 验证安装期合法覆盖文件通过
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Install_ValidOverlay_Accepted(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        var manifest = TestHelpers.Manifest("demo");

        var chain = await testContext.Registry.InstallAsync(TestHelpers.Package(("furion-plugin.json", JsonSerializer.Serialize(manifest)), (manifest.Entry!, "stub"), ("furion-plugin.en.json", """{"name":"Demo"}""")), new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);

        await Assert.That((await Assert.That(chain).HasSingleItem())!.State).IsEqualTo(FurionPluginState.Enabled);
    }

    /// <summary>
    /// 验证覆盖文件非法形态逐项拒绝
    /// </summary>
    /// <param name="json">覆盖文件 JSON</param>
    /// <param name="fragment">期望出现在错误详情里的片段</param>
    [Test]
    [Arguments("""{"name":1}""", "must be a string")]
    [Arguments("""{"description":1}""", "must be a string")]
    [Arguments("""{"menus":{}}""", "not allowed")]
    [Arguments("""{"menus":[{"id":"m1","label":"x"}]}""", "not allowed")]
    [Arguments("""{"endpoints":{}}""", "must be an array")]
    [Arguments("""{"endpoints":[{"path":"/list"}]}""", "required")]
    [Arguments("""{"endpoints":[{"method":"GET","path":"/list"},{"method":"GET","path":"/list"}]}""", "Duplicate endpoint")]
    [Arguments("""{"endpoints":[{"method":"POST","path":"/list","description":"x"}]}""", "does not exist")]
    [Arguments("""{"endpoints":[{"method":"GET","path":"/list","icon":"i"}]}""", "not allowed")]
    [Arguments("""{"endpoints":[{"method":"GET","path":"/list","description":1}]}""", "must be a string")]
    [Arguments("""{"databases":[]}""", "not allowed")]
    public async Task ParseLocalization_InvalidForms_Rejected(string json, string fragment)
    {
        var manifest = new FurionPluginManifest { Id = "demo", Name = "demo", Version = "1.0.0", Endpoints = [new FurionPluginEndpoint { Method = "GET", Path = "/list", Handler = "Demo:List" }] };

        var exception = (await Assert.That(() => FurionManifestLocalizationParser.ParseLocalization(json, "en", manifest)).ThrowsExactly<FurionPluginPackageException>())!;
        await Assert.That(exception.Code).IsEqualTo("plugin.package.invalid_manifest");

        await Assert.That((IReadOnlyList<string>)exception.Details!).Contains(detail => detail.Contains(fragment, StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证覆盖文件字段为空或省略时合法
    /// </summary>
    [Test]
    public async Task ParseLocalization_NullAndOmittedFields_Allowed()
    {
        var manifest = new FurionPluginManifest { Id = "demo", Name = "demo", Version = "1.0.0", Endpoints = [new FurionPluginEndpoint { Method = "GET", Path = "/list", Handler = "Demo:List" }] };

        var overlay = FurionManifestLocalizationParser.ParseLocalization("""{"name":null,"description":null,"endpoints":[{"method":"GET","path":"/list"}]}""", "en", manifest);

        await Assert.That(overlay.Name).IsNull();
        await Assert.That(overlay.Description).IsNull();
        await Assert.That((await Assert.That(overlay.Endpoints).HasSingleItem())!.Description).IsNull();
    }

    /// <summary>
    /// 验证重复解析、空目录与空文化的回退
    /// </summary>
    [Test]
    public async Task Localizer_RepeatedResolveAndEmptyDirectory()
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var baseManifest = TestHelpers.Manifest("demo");
            File.WriteAllText(Path.Combine(directory, "furion-plugin.en.json"), """{"name":"Demo"}""");
            File.WriteAllText(Path.Combine(directory, "furion-plugin.json"), "{}");
            var localizer = CreateLocalizer();

            await Assert.That(localizer.Resolve(directory, baseManifest, "en").Name).IsEqualTo("Demo");
            await Assert.That(localizer.Resolve(directory, baseManifest, "en").Name).IsEqualTo("Demo");
            await Assert.That(localizer.GetAvailableCultures(directory)).IsEquivalentTo(["en"], CollectionOrdering.Matching);

            var missing = Path.Combine(directory, "missing");
            await Assert.That(localizer.GetAvailableCultures(missing)).IsEmpty();
            await Assert.That(localizer.Resolve(missing, baseManifest, null).Name).IsEqualTo("demo-name");
            await Assert.That(localizer.Resolve(directory, baseManifest, CultureInfo.CurrentCulture.Name).Name).IsEqualTo("Demo");
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory, wait: true);
        }
    }

    /// <summary>
    /// 创建清单多语言解析器
    /// </summary>
    /// <returns>解析器实例</returns>
    private static FurionManifestLocalizer CreateLocalizer() => new(NullLogger<FurionManifestLocalizer>.Instance);
}
