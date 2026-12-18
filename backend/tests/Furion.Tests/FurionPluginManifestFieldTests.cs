// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.ExternalProcess;
using Furion.Plugins.Manifest;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Furion.Tests;

/// <summary>
/// 插件清单字段的解析与校验测试
/// </summary>
/// <remarks>
/// 覆盖平台、随包依赖、目标框架与扩展字段。
/// 根级未知字段拒绝，嵌套结构允许出现未知字段。
/// </remarks>
public sealed class FurionPluginManifestFieldTests
{
    /// <summary>
    /// 验证完整清单解析全部字段
    /// </summary>
    [Test]
    public async Task Parse_GeneratedFields_ReturnsValues()
    {
        var manifest = FurionPluginManifestParser.Parse("""
            {
              "id": "demo",
              "name": "演示",
              "version": "1.0.0",
              "entry": "demo.dll",
              "targetFurionVersion": "6",
              "targetFrameworks": ["net11.0", "netstandard2.0"],
              "nugetPackages": { "Microsoft.Data.Sqlite": "9.0.9", "SQLitePCLRaw.core": "2.1.12" }
            }
            """);

        await Assert.That(manifest.TargetFurionVersion).IsEqualTo("6");
        await Assert.That(manifest.TargetFrameworks).IsEquivalentTo(["net11.0", "netstandard2.0"], CollectionOrdering.Matching);
        await Assert.That(manifest.NuGetPackages["Microsoft.Data.Sqlite"]).IsEqualTo("9.0.9");
        await Assert.That(manifest.NuGetPackages["SQLitePCLRaw.core"]).IsEqualTo("2.1.12");
    }

    /// <summary>
    /// 验证缺失可选字段时退回默认值
    /// </summary>
    [Test]
    public async Task Parse_MissingGeneratedFields_ReturnsDefaults()
    {
        var manifest = FurionPluginManifestParser.Parse("""{ "id": "demo", "name": "演示", "version": "1.0.0", "entry": "demo.dll" }""");

        await Assert.That(manifest.TargetFurionVersion).IsNull();
        await Assert.That(manifest.TargetFrameworks).IsEmpty();
        await Assert.That(manifest.NuGetPackages).IsEmpty();
    }

    /// <summary>
    /// 验证根级未知字段一律拒绝
    /// </summary>
    /// <remarks>
    /// 官方键拼错或多余顶层键在安装期失败。
    /// 自定义数据只能放进 <c>extensions</c>，嵌套结构保持前向宽容。
    /// </remarks>
    /// <param name="unknownKey">未知字段名</param>
    [Test]
    [Arguments("futureField")]
    [Arguments("capabilites")]
    [Arguments("dependences")]
    public async Task Parse_UnknownTopLevelFields_AreRejected(string unknownKey)
    {
        var json = new JsonObject { ["id"] = "demo", ["name"] = "演示", ["version"] = "1.0.0", [unknownKey] = 1 }.ToJsonString();

        var exception = (await Assert.That(() => FurionPluginManifestParser.Parse(json)).ThrowsExactly<FurionPluginPackageException>())!;
        await Assert.That(exception.Message).Contains(unknownKey);
    }

    /// <summary>
    /// 验证合法平台声明被接受
    /// </summary>
    /// <param name="platform">平台标识</param>
    [Test]
    [Arguments("6")]
    [Arguments("6.0")]
    [Arguments("10")]
    public async Task Validate_PlatformValid_Passes(string platform)
    {
        var manifest = Manifest(targetFurionVersion: platform);

        await Assert.That(FurionPluginManifestParser.Validate(manifest)).IsEmpty();
    }

    /// <summary>
    /// 验证非法平台声明被拒绝
    /// </summary>
    /// <param name="platform">平台标识</param>
    [Test]
    [Arguments("")]
    [Arguments(" ")]
    [Arguments("v6")]
    [Arguments("6.0.1")]
    [Arguments("6.")]
    [Arguments("-1")]
    [Arguments("99999999999999999999")]
    public async Task Validate_TargetFurionVersionInvalid_CollectsError(string platform)
    {
        var errors = FurionPluginManifestParser.Validate(Manifest(targetFurionVersion: platform));

        await Assert.That(errors).Contains(error => error.StartsWith("Field 'targetFurionVersion' is invalid", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证不安全的前端基路径产生错误
    /// </summary>
    [Test]
    public async Task Validate_FrontendBasePath_CollectsErrorWhenUnsafe()
    {
        var manifest = new FurionPluginManifest
        {
            Id = "demo",
            Name = "演示",
            Version = "1.0.0",
            Frontend = new FurionPluginFrontend { Path = "wwwroot", Entry = "index.html", BasePath = "../evil" }
        };

        var errors = FurionPluginManifestParser.Validate(manifest);

        await Assert.That(errors).Contains(error => error.Contains("basePath", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证合法随包依赖被接受
    /// </summary>
    /// <param name="packageId">包标识</param>
    /// <param name="version">版本号</param>
    [Test]
    [Arguments("Microsoft.Data.Sqlite", "9.0.9")]
    [Arguments("SQLitePCLRaw.core", "2.1.12")]
    [Arguments("a", "1")]
    [Arguments("A.B_C-D", "1.0.0-beta.1+build")]
    public async Task Validate_PackagesValid_Passes(string packageId, string version)
    {
        var manifest = Manifest(nugetPackages: new Dictionary<string, string> { [packageId] = version });

        await Assert.That(FurionPluginManifestParser.Validate(manifest)).IsEmpty();
    }

    /// <summary>
    /// 验证非法随包依赖被拒绝
    /// </summary>
    /// <param name="packageId">包标识</param>
    /// <param name="version">版本</param>
    /// <param name="expected">期望错误片段</param>
    [Test]
    [Arguments("", "9.0.9", "package identifier")]
    [Arguments(" ", "9.0.9", "package identifier")]
    [Arguments("/9.0.9", "9.0.9", "package identifier")]
    [Arguments("Microsoft.Data.Sqlite", "", "exact version")]
    [Arguments("Microsoft.Data.Sqlite", " ", "exact version")]
    [Arguments("Microsoft.Data.Sqlite", "latest!", "exact version")]
    public async Task Validate_PackagesInvalid_CollectsError(string packageId, string version, string expected)
    {
        var errors = FurionPluginManifestParser.Validate(Manifest(nugetPackages: new Dictionary<string, string> { [packageId] = version }));

        await Assert.That(errors).Contains(error => error.Contains(expected, StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证合法目标框架声明被接受
    /// </summary>
    /// <param name="targetFramework">目标框架</param>
    [Test]
    [Arguments("net11.0")]
    [Arguments("netstandard2.0")]
    [Arguments("net11.0-windows")]
    [Arguments("net11")]
    public async Task Validate_TargetFrameworksValid_Passes(string targetFramework)
    {
        var manifest = Manifest(targetFrameworks: [targetFramework]);

        await Assert.That(FurionPluginManifestParser.Validate(manifest)).IsEmpty();
    }

    /// <summary>
    /// 验证非法目标框架声明被拒绝
    /// </summary>
    /// <param name="targetFramework">目标框架</param>
    /// <param name="expected">期望值</param>
    [Test]
    [Arguments("", "TargetFrameworks entry is required")]
    [Arguments(" ", "TargetFrameworks entry is required")]
    [Arguments("linux-x64", "not a valid target framework")]
    [Arguments("net11.0/../evil", "not a valid target framework")]
    [Arguments("net", "not a valid target framework")]
    public async Task Validate_TargetFrameworksInvalid_CollectsError(string targetFramework, string expected)
    {
        var errors = FurionPluginManifestParser.Validate(Manifest(targetFrameworks: [targetFramework]));

        await Assert.That(errors).Contains(error => error.Contains(expected, StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证重复目标框架被拒绝
    /// </summary>
    [Test]
    public async Task Validate_TargetFrameworksDuplicate_CollectsError()
    {
        var errors = FurionPluginManifestParser.Validate(Manifest(targetFrameworks: ["net11.0", "net11.0"]));

        await Assert.That(errors).Contains(error => error.StartsWith("Duplicate target framework", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证内容型插件声明入口被拒绝
    /// </summary>
    [Test]
    public async Task Validate_ContentPluginWithEntry_CollectsError()
    {
        var manifest = new FurionPluginManifest { Id = "demo", Name = "演示", Version = "1.0.0", Shape = FurionPluginShape.Frontend, Entry = "Demo.dll" };

        var errors = FurionPluginManifestParser.Validate(manifest);

        await Assert.That(errors).Contains(error => error.Contains("cannot declare 'entry'", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证运行时插件声明入口被接受
    /// </summary>
    [Test]
    public async Task Validate_RuntimePluginWithEntry_Passes()
    {
        var manifest = new FurionPluginManifest { Id = "demo", Name = "演示", Version = "1.0.0", Entry = "Demo.dll" };

        await Assert.That(FurionPluginManifestParser.Validate(manifest)).IsEmpty();
    }

    /// <summary>
    /// 验证内容型插件不声明入口被接受
    /// </summary>
    [Test]
    public async Task Validate_ContentPluginWithoutEntry_Passes()
    {
        var manifest = new FurionPluginManifest
        {
            Id = "demo",
            Name = "演示",
            Version = "1.0.0",
            Shape = FurionPluginShape.Frontend,
            Frontend = new FurionPluginFrontend { Path = "wwwroot", Entry = "index.html" }
        };

        await Assert.That(FurionPluginManifestParser.Validate(manifest)).IsEmpty();
    }

    /// <summary>
    /// 验证解析非法平台声明抛出清单校验异常
    /// </summary>
    [Test]
    public async Task Parse_InvalidTargetFurionVersion_ThrowsInvalidManifest()
    {
        var exception = (await Assert.That(() => FurionPluginManifestParser.Parse("""{ "id": "demo", "name": "n", "version": "1.0.0", "targetFurionVersion": "v6" }""")).ThrowsExactly<FurionPluginPackageException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.package.invalid_manifest");
        await Assert.That((IReadOnlyList<string>)exception.Details!).Contains(detail => detail.Contains("'targetFurionVersion'", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证宿主提供程序集声明随端点规范化保留
    /// </summary>
    [Test]
    public async Task Parse_HostAssemblies_ArePreservedWithEndpoints()
    {
        var manifest = FurionPluginManifestParser.Parse("""
            {
              "id": "demo",
              "name": "演示",
              "version": "1.0.0",
              "entry": "demo.dll",
              "hostAssemblies": ["Acme.Common", "Acme.Data"],
              "endpoints": [ { "method": "GET", "path": "/ping", "text": "pong", "anonymous": true } ]
            }
            """);

        await Assert.That(manifest.HostAssemblies).IsEquivalentTo(["Acme.Common", "Acme.Data"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证带 .dll 后缀的宿主提供程序集名规范化为简单名
    /// </summary>
    [Test]
    public async Task Parse_HostAssembliesWithDllSuffix_AreNormalizedToSimpleNames()
    {
        var manifest = FurionPluginManifestParser.Parse("""
            {
              "id": "demo",
              "name": "演示",
              "version": "1.0.0",
              "entry": "demo.dll",
              "hostAssemblies": ["Acme.Common", "Acme.Data.dll", "Acme.Logging.DLL"]
            }
            """);

        await Assert.That(manifest.HostAssemblies).IsEquivalentTo(["Acme.Common", "Acme.Data", "Acme.Logging"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证缺失宿主提供程序集声明时默认为空
    /// </summary>
    [Test]
    public async Task Parse_MissingHostAssemblies_ReturnsEmpty()
    {
        var manifest = FurionPluginManifestParser.Parse("""{ "id": "demo", "name": "演示", "version": "1.0.0", "entry": "demo.dll" }""");

        await Assert.That(manifest.HostAssemblies).IsEmpty();
    }

    /// <summary>
    /// 验证非法宿主提供程序集声明被拒绝
    /// </summary>
    /// <param name="assembly">非法声明</param>
    /// <param name="expected">期望错误片段</param>
    [Test]
    [Arguments("", "entry is required")]
    [Arguments(" ", "entry is required")]
    [Arguments("Acme/Common", "not a valid assembly simple name")]
    [Arguments(".dll", "not a valid assembly simple name")]
    [Arguments("Acme/Common.dll", "not a valid assembly simple name")]
    public async Task Validate_HostAssembliesInvalid_CollectsError(string assembly, string expected)
    {
        var errors = FurionPluginManifestParser.Validate(Manifest(hostAssemblies: [assembly]));

        await Assert.That(errors).Contains(error => error.Contains(expected, StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证重复的宿主提供程序集声明被拒绝
    /// </summary>
    [Test]
    public async Task Validate_HostAssembliesDuplicate_CollectsError()
    {
        var errors = FurionPluginManifestParser.Validate(Manifest(hostAssemblies: ["Acme.Common", "acme.common.dll"]));

        await Assert.That(errors).Contains(error => error.StartsWith("Duplicate host assembly", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证与共享契约重名的宿主提供程序集声明被拒绝
    /// </summary>
    [Test]
    public async Task Validate_HostAssembliesSharedContractConflict_CollectsError()
    {
        var manifest = new FurionPluginManifest
        {
            Id = "demo",
            Name = "演示",
            Version = "1.0.0",
            Entry = "demo.dll",
            SharedContracts = ["Acme.Common"],
            HostAssemblies = ["acme.common.dll"]
        };

        var errors = FurionPluginManifestParser.Validate(manifest);

        await Assert.That(errors).Contains(error => error.Contains("sharedContracts", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证入口程序集不能声明为宿主提供
    /// </summary>
    [Test]
    public async Task Validate_HostAssembliesEntryConflict_CollectsError()
    {
        var errors = FurionPluginManifestParser.Validate(Manifest(entry: "Demo.dll", hostAssemblies: ["demo.dll"]));

        await Assert.That(errors).Contains(error => error.Contains("entry assembly", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证非进程内插件不能声明宿主提供程序集
    /// </summary>
    /// <param name="shape">插件形态</param>
    [Test]
    [Arguments(FurionPluginShape.Process)]
    [Arguments(FurionPluginShape.Frontend)]
    public async Task Validate_HostAssembliesOutsideInProcess_CollectsError(FurionPluginShape shape)
    {
        var manifest = new FurionPluginManifest
        {
            Id = "demo",
            Name = "演示",
            Version = "1.0.0",
            Shape = shape,
            Process = shape is FurionPluginShape.Process ? new FurionPluginProcess { Command = ["dotnet"] } : null,
            Frontend = shape is FurionPluginShape.Frontend ? new FurionPluginFrontend { Path = "wwwroot", Entry = "index.html" } : null,
            HostAssemblies = ["Acme.Common"]
        };

        var errors = FurionPluginManifestParser.Validate(manifest);

        await Assert.That(errors).Contains(error => error.Contains("Only in-process plugins", StringComparison.Ordinal));
    }

    /// <summary>
    /// 构建带可选字段的清单
    /// </summary>
    /// <param name="targetFurionVersion">平台声明，默认空</param>
    /// <param name="nugetPackages">随包依赖清单，键为包标识、值为精确版本，默认空</param>
    /// <param name="targetFrameworks">目标框架清单，默认空</param>
    /// <param name="entry">入口程序集文件名，默认 demo.dll</param>
    /// <param name="hostAssemblies">宿主提供程序集清单，默认空</param>
    /// <returns>插件清单</returns>
    private static FurionPluginManifest Manifest(string? targetFurionVersion = null, IReadOnlyDictionary<string, string>? nugetPackages = null, IReadOnlyList<string>? targetFrameworks = null, string entry = "demo.dll", IReadOnlyList<string>? hostAssemblies = null) => new()
    {
        Id = "demo",
        Name = "演示",
        Version = "1.0.0",
        Entry = entry,
        TargetFurionVersion = targetFurionVersion,
        NuGetPackages = nugetPackages ?? new Dictionary<string, string>(),
        TargetFrameworks = targetFrameworks ?? [],
        HostAssemblies = hostAssemblies ?? []
    };

    /// <summary>
    /// 验证扩展字段原样保留
    /// </summary>
    [Test]
    public async Task Parse_Extensions_ArePreserved()
    {
        var manifest = FurionPluginManifestParser.Parse("""{ "id": "demo", "name": "demo", "version": "1.0.0", "entry": "demo.dll", "extensions": { "com.acme.category": "tools", "marketplace.tags": ["a", "b"] } }""");

        var extensions = manifest.Extensions;
        await Assert.That(extensions).IsNotNull();
        await Assert.That(extensions).Count().IsEqualTo(2);
        await Assert.That(extensions["com.acme.category"].GetString()).IsEqualTo("tools");
    }

    /// <summary>
    /// 验证扩展键必须是带点命名空间名
    /// </summary>
    [Test]
    public async Task Validate_Extensions_BadKey_IsRejected()
    {
        var manifest = new FurionPluginManifest { Id = "demo", Name = "demo", Version = "1.0.0", Extensions = new Dictionary<string, JsonElement> { ["single"] = JsonSerializer.SerializeToElement("x") } };

        await Assert.That(FurionPluginManifestParser.Validate(manifest)).Contains(error => error.Contains("'single'", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证扩展条目数超限拒绝
    /// </summary>
    [Test]
    public async Task Validate_Extensions_TooManyEntries_IsRejected()
    {
        var extensions = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        for (var index = 0; index <= FurionDefaults.MaxManifestExtensionEntries; index++)
        {
            extensions[$"com.acme.k{index}"] = JsonSerializer.SerializeToElement("x");
        }

        var manifest = new FurionPluginManifest { Id = "demo", Name = "demo", Version = "1.0.0", Extensions = extensions };
        await Assert.That(FurionPluginManifestParser.Validate(manifest)).Contains(error => error.Contains("entries", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证单个扩展值超限拒绝
    /// </summary>
    [Test]
    public async Task Validate_Extensions_OversizedValue_IsRejected()
    {
        var manifest = new FurionPluginManifest { Id = "demo", Name = "demo", Version = "1.0.0", Extensions = new Dictionary<string, JsonElement> { ["com.acme.data"] = JsonSerializer.SerializeToElement(new string('x', FurionDefaults.MaxManifestExtensionValueBytes + 1)) } };

        await Assert.That(FurionPluginManifestParser.Validate(manifest)).Contains(error => error.Contains("exceeds", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证进程型形态需与进程节一致
    /// </summary>
    /// <remarks>
    /// 形态由 <c>shape</c> 键显式声明。
    /// <c>process</c> 节承载载荷，两者必须一致。
    /// 声明冲突时装包拒绝。
    /// </remarks>
    [Test]
    public async Task Parse_ProcessDeclaration_RequiresMatchingShape()
    {
        var manifest = FurionPluginManifestParser.Parse("""
            {
              "id": "demo",
              "name": "演示",
              "version": "1.0.0",
              "shape": "process",
              "process": { "command": ["dotnet"], "args": ["Demo.App.dll"] }
            }
            """);

        await Assert.That(manifest.Shape).IsEqualTo(FurionPluginShape.Process);
        await Assert.That(manifest.Process).IsNotNull();
        await Assert.That(manifest.Process!.Command).IsEquivalentTo(["dotnet"], CollectionOrdering.Matching);

        await Assert.That(() => FurionPluginManifestParser.Parse("""
            {
              "id": "demo",
              "name": "演示",
              "version": "1.0.0",
              "process": { "command": ["dotnet"] }
            }
            """)).ThrowsExactly<FurionPluginPackageException>();
    }

    /// <summary>
    /// 验证声明商业许可时必须同时声明许可证标识
    /// </summary>
    /// <remarks>
    /// 付费插件不写许可证标识属声明冲突，装包期拒绝。
    /// </remarks>
    [Test]
    public async Task Parse_LicensingWithoutLicense_IsRejected()
    {
        await Assert.That(() => FurionPluginManifestParser.Parse("""
            {
              "id": "paid",
              "name": "付费",
              "version": "1.0.0",
              "entry": "Paid.dll",
              "licensing": { "required": true }
            }
            """)).ThrowsExactly<FurionPluginPackageException>();

        var manifest = FurionPluginManifestParser.Parse("""
            {
              "id": "paid",
              "name": "付费",
              "version": "1.0.0",
              "entry": "Paid.dll",
              "license": "UNLICENSED",
              "licensing": { "required": true }
            }
            """);

        await Assert.That(manifest.License).IsEqualTo("UNLICENSED");
        await Assert.That(manifest.Licensing?.Required).IsTrue();
    }

    /// <summary>
    /// 验证前端图标与主页经端点规范化后保留
    /// </summary>
    /// <remarks>
    /// 端点规范化会重建清单对象。
    /// 图标与主页必须一并复制，否则带端点的插件会丢字段。
    /// </remarks>
    [Test]
    public async Task Parse_FrontendIconAndHomepage_ArePreservedWithEndpoints()
    {
        var manifest = FurionPluginManifestParser.Parse("""
            {
              "id": "demo",
              "name": "演示",
              "version": "1.0.0",
              "entry": "Demo.dll",
              "homepage": "https://example.com/demo",
              "frontend": { "path": "wwwroot", "entry": "index.html", "icon": "assets/icon.svg" },
              "endpoints": [ { "method": "GET", "path": "/ping", "text": "pong", "anonymous": true } ]
            }
            """);

        await Assert.That(manifest.Frontend?.Icon).IsEqualTo("assets/icon.svg");
        await Assert.That(manifest.Homepage).IsEqualTo("https://example.com/demo");
    }

    /// <summary>
    /// 验证前端图标必须是资源目录内的相对路径
    /// </summary>
    /// <remarks>
    /// 互联网地址、根路径、上级目录跳转与盘符路径都在装包期拒绝。
    /// </remarks>
    /// <param name="icon">非法图标路径</param>
    [Test]
    [Arguments("https://example.com/icon.svg")]
    [Arguments("//cdn.example.com/icon.svg")]
    [Arguments("/assets/icon.svg")]
    [Arguments("../icon.svg")]
    [Arguments("assets/../icon.svg")]
    [Arguments("C:\\icon.svg")]
    public async Task Parse_FrontendIconMustBeRelativePath(string icon)
    {
        var json = JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["id"] = "demo",
            ["name"] = "演示",
            ["version"] = "1.0.0",
            ["entry"] = "Demo.dll",
            ["frontend"] = new Dictionary<string, object?>
            {
                ["path"] = "wwwroot",
                ["entry"] = "index.html",
                ["icon"] = icon
            }
        });

        await Assert.That(() => FurionPluginManifestParser.Parse(json)).ThrowsExactly<FurionPluginPackageException>();
    }

    /// <summary>
    /// 验证根级图标按未知字段拒绝
    /// </summary>
    /// <remarks>
    /// 图标只能声明在前端节内。
    /// </remarks>
    [Test]
    public async Task Parse_RootLevelIcon_IsRejected()
    {
        var json = JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["id"] = "demo",
            ["name"] = "演示",
            ["version"] = "1.0.0",
            ["entry"] = "Demo.dll",
            ["icon"] = "assets/icon.svg"
        });

        await Assert.That(() => FurionPluginManifestParser.Parse(json)).ThrowsExactly<FurionPluginPackageException>();
    }

    /// <summary>
    /// 验证主页必须是绝对 HTTP 或 HTTPS 地址
    /// </summary>
    /// <param name="homepage">非法主页地址</param>
    [Test]
    [Arguments("ftp://example.com/demo")]
    [Arguments("/demo")]
    [Arguments("example.com/demo")]
    public async Task Parse_HomepageMustBeHttpUrl(string homepage)
    {
        var json = JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["id"] = "demo",
            ["name"] = "演示",
            ["version"] = "1.0.0",
            ["entry"] = "Demo.dll",
            ["homepage"] = homepage
        });

        await Assert.That(() => FurionPluginManifestParser.Parse(json)).ThrowsExactly<FurionPluginPackageException>();
    }
}
