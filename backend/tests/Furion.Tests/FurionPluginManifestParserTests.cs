// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Dependency;
using Furion.Plugins.ExternalProcess;
using Furion.Plugins.Manifest;
using System.Text;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 插件清单解析与校验测试
/// </summary>
/// <remarks>
/// 覆盖 JSON 解析、必填字段、集合字段与大小写兼容。
/// 带 UTF-8 BOM 的清单字节也能解析。
/// 校验失败时抛出带明细的清单校验异常。
/// </remarks>
public sealed class FurionPluginManifestParserTests
{
    /// <summary>
    /// 构建完整合法清单 JSON
    /// </summary>
    /// <returns>清单 JSON 文本</returns>
    private static string FullManifestJson() => """
        {
          "$schema": "https://furion.net/schemas/furion-plugin.schema.json",
          "id": "config",
          "name": "配置",
          "version": "1.0.0",
          "description": "desc",
          "author": "百小僧",
          "company": "百签科技（广东）有限公司",
          "license": "MIT",
          "repository": "https://gitee.com/monksoul/furion-plugin",
          "dependencies": ["furion-sqlite>=1.0.0"],
          "entry": "ConfigPlugin",
          "endpoints": [{ "method": "GET", "path": "/list", "description": "d", "permission": "p", "handler": "ConfigPlugin:List", "anonymous": false }],
          "frontend": { "path": "wwwroot", "entry": "index.html" }
        }
        """;

    /// <summary>
    /// 验证本地结构地址被接受
    /// </summary>
    [Test]
    public async Task Parse_LocalSchemaPath_IsAccepted()
    {
        var manifest = FurionPluginManifestParser.Parse("""
            { "$schema": "./furion-plugin.schema.json", "id": "demo", "name": "demo", "version": "1.0.0", "entry": "Demo.dll" }
            """);

        await Assert.That(manifest.Schema).IsEqualTo("./furion-plugin.schema.json");
    }

    /// <summary>
    /// 验证清单可声明结构地址且未知成员被拒绝
    /// </summary>
    [Test]
    public async Task Parse_SchemaDeclaration_IsAcceptedWhileUnknownMemberIsRejected()
    {
        var manifest = FurionPluginManifestParser.Parse(FullManifestJson());
        await Assert.That(manifest.Schema).IsEqualTo("https://furion.net/schemas/furion-plugin.schema.json");
        await Assert.That(() => FurionPluginManifestParser.Parse("""
            { "id": "config", "name": "config", "version": "1.0.0", "unknownMember": true }
            """)).ThrowsExactly<FurionPluginPackageException>();
    }

    /// <summary>
    /// 验证完整清单解析出全部字段
    /// </summary>
    [Test]
    public async Task Parse_FullManifest_ReturnsAllFields()
    {
        var manifest = FurionPluginManifestParser.Parse(FullManifestJson());

        await Assert.That(manifest.Id).IsEqualTo("config");
        await Assert.That(manifest.Name).IsEqualTo("配置");
        await Assert.That(manifest.Version).IsEqualTo("1.0.0");
        await Assert.That(manifest.Description).IsEqualTo("desc");
        await Assert.That(manifest.Author).IsEqualTo("百小僧");
        await Assert.That(manifest.Company).IsEqualTo("百签科技（广东）有限公司");
        await Assert.That(manifest.License).IsEqualTo("MIT");
        await Assert.That(manifest.Repository).IsEqualTo("https://gitee.com/monksoul/furion-plugin");
        await Assert.That((await Assert.That(manifest.Dependencies).HasSingleItem())!.ToString()).IsEqualTo("furion-sqlite>=1.0.0");
        await Assert.That(manifest.Entry).IsEqualTo("ConfigPlugin");
        await Assert.That(manifest.Endpoints).HasSingleItem();
        await Assert.That(manifest.Endpoints[0].Method).IsEqualTo("GET");
        await Assert.That(manifest.Endpoints[0].Path).IsEqualTo("/list");
        await Assert.That(manifest.Endpoints[0].Handler).IsEqualTo("ConfigPlugin:List");
        await Assert.That(manifest.Endpoints[0].Anonymous).IsFalse();
        await Assert.That(manifest.Frontend).IsNotNull();
        await Assert.That(manifest.Frontend!.Path).IsEqualTo("wwwroot");
        await Assert.That(manifest.Frontend.Entry).IsEqualTo("index.html");
    }

    /// <summary>
    /// 验证最小清单解析成功
    /// </summary>
    [Test]
    public async Task Parse_MinimalManifest_ReturnsDefaults()
    {
        var manifest = FurionPluginManifestParser.Parse("""{ "id": "demo", "name": "演示", "version": "1.0.0", "entry": "demo.dll" }""");

        await Assert.That(manifest.Id).IsEqualTo("demo");
        await Assert.That(manifest.Dependencies).IsEmpty();
        await Assert.That(manifest.Endpoints).IsEmpty();
        await Assert.That(manifest.Frontend).IsNull();
        await Assert.That(manifest.Entry).IsEqualTo("demo.dll");
    }

    /// <summary>
    /// 验证非法 JSON 抛出包非法异常
    /// </summary>
    [Test]
    public async Task Parse_InvalidJson_ThrowsInvalidPackage()
    {
        var exception = (await Assert.That(() => FurionPluginManifestParser.Parse("{ bad")).ThrowsExactly<FurionPluginPackageException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.package.invalid");
    }

    /// <summary>
    /// 验证空 JSON 抛出包非法异常
    /// </summary>
    [Test]
    public async Task Parse_NullJson_ThrowsInvalidPackage()
    {
        var exception = (await Assert.That(() => FurionPluginManifestParser.Parse("null")).ThrowsExactly<FurionPluginPackageException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.package.invalid");
    }

    /// <summary>
    /// 验证空文本抛出参数空异常
    /// </summary>
    [Test]
    public async Task Parse_NullText_ThrowsArgumentNullException()
    {
        var exception = (await Assert.That(() => FurionPluginManifestParser.Parse((string)null!)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("json");
    }

    /// <summary>
    /// 验证空字节跨度抛出包非法异常
    /// </summary>
    [Test]
    public async Task Parse_EmptySpan_ThrowsInvalidPackage()
    {
        var exception = (await Assert.That(() => FurionPluginManifestParser.Parse(ReadOnlySpan<byte>.Empty)).ThrowsExactly<FurionPluginPackageException>())!;
        await Assert.That(exception.Code).IsEqualTo("plugin.package.invalid");
    }

    /// <summary>
    /// 验证缺少标识时抛出异常并点名缺失字段
    /// </summary>
    [Test]
    public async Task Parse_MissingRequiredId_ThrowsInvalidManifest()
    {
        var exception = (await Assert.That(() => FurionPluginManifestParser.Parse("""{ "name": "n", "version": "1.0.0" }""")).ThrowsExactly<FurionPluginPackageException>())!;
        await Assert.That(exception.Code).IsEqualTo("plugin.package.invalid_manifest");
        var details = (await Assert.That(exception.Details).IsAssignableTo<IReadOnlyList<string>>())!;
        await Assert.That(details).Contains(detail => detail.Contains("missing required properties", StringComparison.OrdinalIgnoreCase));
        await Assert.That(details).Contains(detail => detail.Contains("id", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// 验证共享契约声明宿主或共享框架程序集名时抛出清单校验异常
    /// </summary>
    [Test]
    public async Task Parse_SharedContractOfHostAssembly_ThrowsInvalidManifest()
    {
        const string json = """{ "id": "demo", "name": "demo", "version": "1.0.0", "entry": "demo.dll", "sharedContracts": ["System.Text.Json"] }""";

        var exception = (await Assert.That(() => FurionPluginManifestParser.Parse(json)).ThrowsExactly<FurionPluginPackageException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.package.invalid_manifest");
        var details = (await Assert.That(exception.Details).IsAssignableTo<IReadOnlyList<string>>())!;
        await Assert.That(details).Contains(detail => detail.Contains("System.Text.Json", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证合法插件契约程序集名被接受
    /// </summary>
    [Test]
    public async Task Parse_LegitSharedContract_AcceptsManifest()
    {
        const string json = """{ "id": "demo", "name": "demo", "version": "1.0.0", "entry": "demo.dll", "sharedContracts": ["Furion.Identity.Contracts"] }""";

        var manifest = FurionPluginManifestParser.Parse(json);

        await Assert.That(manifest.SharedContracts).IsEquivalentTo(["Furion.Identity.Contracts"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证空清单对象抛出参数空异常
    /// </summary>
    [Test]
    public async Task Validate_NullManifest_ThrowsArgumentNullException()
    {
        var exception = (await Assert.That(() => FurionPluginManifestParser.Validate(null!)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("manifest");
    }

    /// <summary>
    /// 验证全部字段校验错误被收集
    /// </summary>
    [Test]
    public async Task Validate_AllInvalidFields_CollectsEveryError()
    {
        var manifest = new FurionPluginManifest
        {
            Id = "Bad_Id",
            Name = " ",
            Version = "abc",
            Dependencies = [FurionPluginDependency.Parse("furion-sqlite>=1.0.0")],
            Endpoints = [new FurionPluginEndpoint { Method = "FOO", Path = "list", Handler = " " }, new FurionPluginEndpoint { Method = "GET", Path = "/x", Handler = " " }, new FurionPluginEndpoint { Method = "GET", Path = "/x", Handler = "Demo:List" }],
            Frontend = new FurionPluginFrontend { Path = " ", Entry = " " }
        };

        var errors = FurionPluginManifestParser.Validate(manifest);

        await Assert.That(errors).Contains(error => error.Contains("id"));
        await Assert.That(errors).Contains(error => error.Contains("name"));
        await Assert.That(errors).Contains(error => error.Contains("version"));
        await Assert.That(errors).Contains(error => error.Contains("FOO"));
        await Assert.That(errors).Contains(error => error.StartsWith("Endpoint path"));
        await Assert.That(errors).Contains(error => error.Contains("Duplicate endpoint"));
        await Assert.That(errors).Contains(error => error.Contains("requires one of handler"));
        await Assert.That(errors).Contains(error => error.Contains("Frontend 'path'"));
        await Assert.That(errors).Contains(error => error.Contains("Frontend 'entry'"));
    }

    /// <summary>
    /// 验证手写挂载前缀交由激活期裁决
    /// </summary>
    [Test]
    public async Task Validate_EndpointPathAlreadyCarriesMountPrefix_IsDeferredToActivation()
    {
        var manifest = new FurionPluginManifest
        {
            Id = "demo",
            Name = "demo",
            Version = "1.0.0",
            Entry = "demo.dll",
            Endpoints = [new FurionPluginEndpoint { Method = "GET", Path = "/furion/demo/list", Handler = "Demo:List" }]
        };

        var errors = FurionPluginManifestParser.Validate(manifest);

        await Assert.That(errors).DoesNotContain(error => error.Contains("mount prefix", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// 验证根挂载插件的 /furion 路径不算挂载前缀
    /// </summary>
    [Test]
    public async Task Validate_RootMountedEndpointUnderFurionPath_IsAccepted()
    {
        var manifest = new FurionPluginManifest
        {
            Id = "demo",
            Name = "demo",
            Version = "1.0.0",
            Entry = "demo.dll",
            MountAt = FurionPluginMountSlot.Root,
            Frontend = new FurionPluginFrontend { Path = "wwwroot", Entry = "index.html" },
            Endpoints = [new FurionPluginEndpoint { Method = "GET", Path = "/furion/status", Handler = "Demo:Status", Anonymous = false }]
        };

        await Assert.That(FurionPluginManifestParser.Validate(manifest)).IsEmpty();
    }

    /// <summary>
    /// 验证端点路径必须是合法路由模板
    /// </summary>
    /// <param name="path">路径</param>
    [Test]
    [Arguments("/{id")]
    [Arguments("/a?b")]
    public async Task Validate_InvalidRouteTemplate_CollectsError(string path)
    {
        var manifest = new FurionPluginManifest
        {
            Id = "demo",
            Name = "demo",
            Version = "1.0.0",
            Entry = "demo.dll",
            Endpoints = [new FurionPluginEndpoint { Method = "GET", Path = path, Handler = "Demo:List" }]
        };

        var errors = FurionPluginManifestParser.Validate(manifest);

        await Assert.That(errors).Contains(error => error.Contains("route template", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// 验证校验失败时明细被带回
    /// </summary>
    [Test]
    public async Task Parse_InvalidFields_ThrowsInvalidManifestWithDetails()
    {
        var exception = (await Assert.That(() => FurionPluginManifestParser.Parse("""{ "id": "bad_id", "name": "n", "version": "1.0.0", "entry": "bad_id.dll" }""")).ThrowsExactly<FurionPluginPackageException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.package.invalid_manifest");
        await Assert.That((IReadOnlyList<string>)exception.Details!).IsNotEmpty();
    }

    /// <summary>
    /// 验证包摘要原样保留供完整性核对
    /// </summary>
    [Test]
    public async Task Parse_PackageSha256_IsPreserved()
    {
        const string digest = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
        var manifest = FurionPluginManifestParser.Parse($$"""
            {
              "id": "demo",
              "name": "demo",
              "version": "1.0.0",
              "entry": "demo.dll",
              "packageSha256": "{{digest}}"
            }
            """);

        await Assert.That(manifest.PackageSha256).IsEqualTo(digest);
    }

    /// <summary>
    /// 验证大脑账本占用的数据目录名不能用作插件标识
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    [Test]
    [Arguments("management-audit")]
    [Arguments("dp-keys")]
    public async Task Parse_BrainOwnedDataDirectoryName_IsRejected(string pluginId)
    {
        var json = FullManifestJson().Replace("\"id\": \"config\"", $"\"id\": \"{pluginId}\"", StringComparison.Ordinal);

        await Assert.That(() => FurionPluginManifestParser.Parse(json)).ThrowsExactly<FurionPluginPackageException>()
            .Because("a plugin id must not collide with a brain-owned data directory");
    }

    /// <summary>
    /// 验证端点路径缺失时收集校验错误
    /// </summary>
    [Test]
    public async Task Validate_NullEndpointPath_CollectsError()
    {
        var manifest = new FurionPluginManifest
        {
            Id = "demo",
            Name = "demo",
            Version = "1.0.0",
            Entry = "demo.dll",
            Endpoints = [new FurionPluginEndpoint { Method = "GET", Path = null!, Handler = "Demo:List" }]
        };

        var errors = FurionPluginManifestParser.Validate(manifest);

        await Assert.That(errors).Contains(error => error.Contains("path", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// 验证集合字段显式为空时判清单无效
    /// </summary>
    [Test]
    public async Task Parse_NullCollection_ThrowsInvalidManifestWithCollectionDetail()
    {
        var exception = (await Assert.That(() => FurionPluginManifestParser.Parse("""{ "id": "config", "name": "n", "version": "1.0.0", "endpoints": null }""")).ThrowsExactly<FurionPluginPackageException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.package.invalid_manifest");
        await Assert.That((IReadOnlyList<string>)exception.Details!).Contains(detail => detail.Contains("endpoints", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证清单 JSON 支持注释与尾随逗号
    /// </summary>
    [Test]
    public async Task Parse_WithCommentsAndTrailingCommas_Succeeds()
    {
        var manifest = FurionPluginManifestParser.Parse("""
            {
              // 允许行注释
              "id": "demo",
              "name": "演示",
              "version": "1.0.0",
              "entry": "demo.dll",
            }
            """);

        await Assert.That(manifest.Id).IsEqualTo("demo");
    }

    /// <summary>
    /// 验证带 UTF-8 BOM 前缀的清单字节可解析
    /// </summary>
    [Test]
    public async Task Parse_Utf8BomPrefix_Succeeds()
    {
        var bytes = Encoding.UTF8.GetBytes(FullManifestJson());
        var withBom = new byte[bytes.Length + 3];
        withBom[0] = 0xEF;
        withBom[1] = 0xBB;
        withBom[2] = 0xBF;
        bytes.CopyTo(withBom, 3);

        var manifest = FurionPluginManifestParser.Parse(withBom);

        await Assert.That(manifest.Id).IsEqualTo("config");
    }

    /// <summary>
    /// 验证清单 JSON 大小写不敏感
    /// </summary>
    [Test]
    public async Task Parse_PascalCaseJson_Succeeds()
    {
        var manifest = FurionPluginManifestParser.Parse(JsonSerializer.Serialize(TestHelpers.Manifest("demo")));

        await Assert.That(manifest.Id).IsEqualTo("demo");
    }

    /// <summary>
    /// 验证端口名不能覆盖宿主保留环境变量
    /// </summary>
    [Test]
    public async Task Validate_ProcessPortReservedName_Rejected()
    {
        var manifest = ProcessManifest("PATH");

        await Assert.That(FurionPluginManifestParser.Validate(manifest)).Contains(error => error.Contains("reserved", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证声明端口时必须包含主端口
    /// </summary>
    [Test]
    public async Task Validate_ProcessPortsWithoutMainPort_Rejected()
    {
        var manifest = ProcessManifest("HTTP_PORT");

        await Assert.That(FurionPluginManifestParser.Validate(manifest)).Contains(error => error.Contains(FurionPluginProcessDefaults.MainPortName, StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证端口名重复判定不区分大小写
    /// </summary>
    [Test]
    public async Task Validate_ProcessPortNamesCaseInsensitiveDuplicate_Rejected()
    {
        var manifest = ProcessManifest("MAIN_PORT", "main_port");

        await Assert.That(FurionPluginManifestParser.Validate(manifest)).Contains(error => error.Contains("Duplicate", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证端口名不能占用宿主保留变量名或 <c>FURION_</c> 前缀
    /// </summary>
    [Test]
    public async Task Validate_ProcessPortChannelVariable_Rejected()
    {
        var channelVariable = ProcessManifest(FurionPluginProcessDefaults.MainPortName, "FURION_PLUGIN_CHALLENGE_HEADER");
        var customFrameworkVariable = ProcessManifest(FurionPluginProcessDefaults.MainPortName, "FURION_CUSTOM_VALUE");

        await Assert.That(FurionPluginManifestParser.Validate(channelVariable)).Contains(error => error.Contains("reserved", StringComparison.Ordinal));
        await Assert.That(FurionPluginManifestParser.Validate(customFrameworkVariable)).Contains(error => error.Contains("FURION_", StringComparison.Ordinal));
    }

    /// <summary>
    /// 构造进程型清单
    /// </summary>
    /// <param name="portNames">端口名</param>
    /// <returns>插件清单</returns>
    private static FurionPluginManifest ProcessManifest(params string[] portNames) => new()
    {
        Id = "demo",
        Name = "demo",
        Version = "1.0.0",
        Shape = FurionPluginShape.Process,
        Process = new FurionPluginProcess
        {
            Command = ["demo"],
            Ports = [.. portNames.Select(static name => new FurionPluginProcessPort { Name = name })]
        }
    };

    /// <summary>
    /// 验证入口程序集的必填与否随插件形态判定
    /// </summary>
    [Test]
    public async Task Validate_EntryRequirement_FollowsPluginShape()
    {
        var inProcess = new FurionPluginManifest { Id = "demo", Name = "demo", Version = "1.0.0" };
        await Assert.That(FurionPluginManifestParser.Validate(inProcess)).Contains(error => error.Contains("must declare 'entry'"));

        var process = new FurionPluginManifest
        {
            Id = "demo",
            Name = "demo",
            Version = "1.0.0",
            Shape = FurionPluginShape.Process,
            Process = new FurionPluginProcess { Command = ["demo"] }
        };
        await Assert.That(FurionPluginManifestParser.Validate(process)).DoesNotContain(error => error.Contains("must declare 'entry'"));

        var frontendOnly = new FurionPluginManifest
        {
            Id = "demo",
            Name = "demo",
            Version = "1.0.0",
            Shape = FurionPluginShape.Frontend,
            Frontend = new FurionPluginFrontend { Path = "wwwroot", Entry = "index.html" }
        };
        await Assert.That(FurionPluginManifestParser.Validate(frontendOnly)).DoesNotContain(error => error.Contains("must declare 'entry'"));
    }

    /// <summary>
    /// 验证清单不接受显式的未知形态与未知挂载槽位
    /// </summary>
    [Test]
    public async Task Validate_ExplicitUnknownEnumValues_AreRejected()
    {
        var unknownShape = new FurionPluginManifest
        {
            Id = "demo",
            Name = "demo",
            Version = "1.0.0",
            Entry = "demo.dll",
            Shape = FurionPluginShape.Unknown
        };
        await Assert.That(FurionPluginManifestParser.Validate(unknownShape))
            .Contains(error => error.Contains("'shape'", StringComparison.Ordinal));

        var unknownSlot = new FurionPluginManifest
        {
            Id = "demo",
            Name = "demo",
            Version = "1.0.0",
            Entry = "demo.dll",
            MountAt = FurionPluginMountSlot.Unknown
        };
        await Assert.That(FurionPluginManifestParser.Validate(unknownSlot))
            .Contains(error => error.Contains("'mountAt'", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证前端型插件声明路由时收集校验错误
    /// </summary>
    [Test]
    public async Task Validate_FrontendOnlyWithEndpoints_CollectsError()
    {
        var manifest = new FurionPluginManifest
        {
            Id = "demo",
            Name = "demo",
            Version = "1.0.0",
            Entry = "demo.dll",
            Shape = FurionPluginShape.Frontend,
            Endpoints = [new FurionPluginEndpoint { Method = "GET", Path = "/list", Handler = "Demo:List" }]
        };

        var errors = FurionPluginManifestParser.Validate(manifest);

        await Assert.That(errors).Contains(error => error.Contains("cannot declare endpoints"));
    }

    /// <summary>
    /// 验证入口路径穿越被拒绝且合法入口被接受
    /// </summary>
    [Test]
    public async Task Validate_EntryPath_CollectsError()
    {
        var traversal = new FurionPluginManifest { Id = "demo", Name = "演示", Version = "1.0.0", Entry = "../evil" };
        await Assert.That(FurionPluginManifestParser.Validate(traversal)).Contains(error => error.Contains("Entry must be a relative path", StringComparison.Ordinal));

        var absolute = new FurionPluginManifest { Id = "demo", Name = "演示", Version = "1.0.0", Entry = "C:\\evil" };
        await Assert.That(FurionPluginManifestParser.Validate(absolute)).Contains(error => error.Contains("Entry must be a relative path", StringComparison.Ordinal));

        var valid = new FurionPluginManifest { Id = "demo", Name = "演示", Version = "1.0.0", Entry = "ConfigPlugin" };
        await Assert.That(FurionPluginManifestParser.Validate(valid)).IsEmpty();
    }

    /// <summary>
    /// 验证系统级保护只授予官方前缀插件，第三方自封拒绝
    /// </summary>
    [Test]
    public async Task Validate_SystemFlag_RequiresOfficialIdPrefix()
    {
        var thirdParty = new FurionPluginManifest { Id = "acme-kit", Name = "acme", Version = "1.0.0", Entry = "demo.dll", IsSystem = true };
        await Assert.That(FurionPluginManifestParser.Validate(thirdParty)).Contains(error => error.Contains("'system'", StringComparison.Ordinal));

        var official = new FurionPluginManifest { Id = "furion-sandbox", Name = "sandbox", Version = "1.0.0", Entry = "demo.dll", IsSystem = true };
        await Assert.That(FurionPluginManifestParser.Validate(official)).IsEmpty();

        var ordinary = new FurionPluginManifest { Id = "acme-kit", Name = "acme", Version = "1.0.0", Entry = "demo.dll" };
        await Assert.That(FurionPluginManifestParser.Validate(ordinary)).IsEmpty();
    }

    /// <summary>
    /// 验证仓库地址的合法性判定
    /// </summary>
    /// <param name="repository">仓库地址</param>
    /// <param name="shouldFail">是否预期失败</param>
    [Test]
    [Arguments(null, false)]
    [Arguments("", false)]
    [Arguments("https://gitee.com/monksoul/furion-plugin", false)]
    [Arguments("http://example.com/repo", false)]
    [Arguments("ftp://example.com/repo", true)]
    [Arguments("not a uri", true)]
    public async Task Validate_RepositoryUrl_CollectsErrors(string? repository, bool shouldFail)
    {
        var manifest = new FurionPluginManifest { Id = "demo", Name = "demo", Version = "1.0.0", Entry = "demo.dll", Repository = repository };

        var errors = FurionPluginManifestParser.Validate(manifest);

        await Assert.That(errors.Any(error => error.Contains("repository", StringComparison.Ordinal))).IsEqualTo(shouldFail);
    }

    /// <summary>
    /// 验证前端资源路径穿越被拒绝
    /// </summary>
    /// <param name="path">路径</param>
    [Test]
    [Arguments("../../etc")]
    [Arguments("C:\\windows")]
    [Arguments("/etc")]
    [Arguments(".")]
    [Arguments("..")]
    public async Task Validate_FrontendPathTraversal_CollectsError(string path)
    {
        var manifest = new FurionPluginManifest { Id = "demo", Name = "demo", Version = "1.0.0", Entry = "demo.dll", Frontend = new FurionPluginFrontend { Path = path, Entry = "index.html" } };

        var errors = FurionPluginManifestParser.Validate(manifest);

        await Assert.That(errors).Contains(error => error.Contains("relative path", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证端点缺少处理声明时收集错误
    /// </summary>
    [Test]
    public async Task Validate_RouteWithoutHandler_CollectsError()
    {
        var manifest = new FurionPluginManifest
        {
            Id = "demo",
            Name = "demo",
            Version = "1.0.0",
            Entry = "demo.dll",
            Endpoints = [new FurionPluginEndpoint { Method = "GET", Path = "/list", Handler = " " }]
        };

        var errors = FurionPluginManifestParser.Validate(manifest);

        await Assert.That(errors).Contains(error => error.Contains("requires one of handler", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证静态内容端点三选一校验
    /// </summary>
    [Test]
    public async Task Validate_StaticContentDeclaration_ThreeWayChoice()
    {
        var noDeclaration = new FurionPluginManifest { Id = "demo", Name = "demo", Version = "1.0.0", Entry = "demo.dll", Endpoints = [new FurionPluginEndpoint { Method = "GET", Path = "/x" }] };
        var multiple = new FurionPluginManifest { Id = "demo", Name = "demo", Version = "1.0.0", Entry = "demo.dll", Endpoints = [new FurionPluginEndpoint { Method = "GET", Path = "/x", Handler = "Type:Member", File = "a.txt" }] };

        await Assert.That(FurionPluginManifestParser.Validate(noDeclaration)).Contains(error => error.Contains("requires one of handler", StringComparison.Ordinal));
        await Assert.That(FurionPluginManifestParser.Validate(multiple)).Contains(error => error.Contains("exactly one of handler", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证静态内容端点合法声明被接受
    /// </summary>
    [Test]
    public async Task Validate_StaticContentDeclarations_AcceptFileAndText()
    {
        var manifest = new FurionPluginManifest
        {
            Id = "demo",
            Name = "demo",
            Version = "1.0.0",
            Entry = "demo.dll",
            Endpoints =
            [
                new FurionPluginEndpoint { Method = "GET", Path = "/logo", File = "assets/logo.png", Anonymous = true },
                new FurionPluginEndpoint { Method = "GET", Path = "/hello", Text = "你好", Anonymous = true },
                new FurionPluginEndpoint { Method = "GET", Path = "/empty", Text = "", Anonymous = true },
                new FurionPluginEndpoint { Method = "GET", Path = "/typed", Text = "<h1>hi</h1>", ContentType = "text/html", Anonymous = true }
            ]
        };

        await Assert.That(FurionPluginManifestParser.Validate(manifest)).IsEmpty();
    }

    /// <summary>
    /// 验证内容类型仅文本端点可用
    /// </summary>
    [Test]
    public async Task Validate_StaticContentTypeOnFile_CollectsError()
    {
        var manifest = new FurionPluginManifest { Id = "demo", Name = "demo", Version = "1.0.0", Entry = "demo.dll", Endpoints = [new FurionPluginEndpoint { Method = "GET", Path = "/logo", File = "a.png", ContentType = "image/png", Anonymous = true }] };

        var errors = FurionPluginManifestParser.Validate(manifest);

        await Assert.That(errors).Contains(error => error.Contains("only available for text", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证静态内容文件路径非法时逐项收集错误
    /// </summary>
    /// <param name="file">静态文件路径</param>
    [Test]
    [Arguments("")]
    [Arguments("../evil.txt")]
    [Arguments("C:\evil.txt")]
    [Arguments("/etc/passwd")]
    public async Task Validate_StaticContentFileInvalid_CollectsError(string file)
    {
        var manifest = new FurionPluginManifest { Id = "demo", Name = "demo", Version = "1.0.0", Entry = "demo.dll", Endpoints = [new FurionPluginEndpoint { Method = "GET", Path = "/x", File = file }] };

        var errors = FurionPluginManifestParser.Validate(manifest);

        await Assert.That(errors).Contains(error => error.Contains("'file'", StringComparison.Ordinal) || error.Contains("relative path", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证端点完整性方案白名单校验
    /// </summary>
    /// <param name="integrity">完整性方案声明</param>
    [Test]
    [Arguments("hmac-sha256")]
    [Arguments("HMAC-SHA256")]
    public async Task Validate_EndpointIntegrityScheme_AcceptsWhitelist(string integrity)
    {
        var manifest = new FurionPluginManifest { Id = "demo", Name = "demo", Version = "1.0.0", Entry = "demo.dll", Endpoints = [new FurionPluginEndpoint { Method = "POST", Path = "/sealed", Handler = "Type:Member", Integrity = integrity, Anonymous = false }] };

        await Assert.That(FurionPluginManifestParser.Validate(manifest)).IsEmpty();
    }

    /// <summary>
    /// 验证端点非法完整性方案被拒绝
    /// </summary>
    [Test]
    public async Task Validate_EndpointIntegrityScheme_RejectsUnknownScheme()
    {
        var manifest = new FurionPluginManifest { Id = "demo", Name = "demo", Version = "1.0.0", Entry = "demo.dll", Endpoints = [new FurionPluginEndpoint { Method = "POST", Path = "/sealed", Handler = "Type:Member", Integrity = "sha512", Anonymous = false }] };

        var errors = FurionPluginManifestParser.Validate(manifest);

        await Assert.That(errors).Contains(error => error.Contains("unsupported integrity scheme", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证端点互调调用方清单合法声明被接受
    /// </summary>
    [Test]
    public async Task Validate_EndpointInteropCallers_AcceptsValidList()
    {
        var manifest = new FurionPluginManifest { Id = "demo", Name = "demo", Version = "1.0.0", Entry = "demo.dll", Endpoints = [new FurionPluginEndpoint { Method = "GET", Path = "/sealed", Handler = "Type:Member", InteropOnly = true, InteropCallers = ["alpha", "beta-plugin"] }] };

        await Assert.That(FurionPluginManifestParser.Validate(manifest)).IsEmpty();
    }

    /// <summary>
    /// 验证端点互调调用方清单非法标识与重复被拒绝
    /// </summary>
    [Test]
    public async Task Validate_EndpointInteropCallers_RejectsInvalidAndDuplicate()
    {
        var invalid = new FurionPluginManifest { Id = "demo", Name = "demo", Version = "1.0.0", Entry = "demo.dll", Endpoints = [new FurionPluginEndpoint { Method = "GET", Path = "/sealed", Handler = "Type:Member", InteropCallers = ["Alpha"] }] };
        var duplicate = new FurionPluginManifest { Id = "demo", Name = "demo", Version = "1.0.0", Entry = "demo.dll", Endpoints = [new FurionPluginEndpoint { Method = "GET", Path = "/sealed", Handler = "Type:Member", InteropCallers = ["alpha", "alpha"] }] };

        await Assert.That(FurionPluginManifestParser.Validate(invalid)).Contains(error => error.Contains("invalid interop caller", StringComparison.Ordinal));
        await Assert.That(FurionPluginManifestParser.Validate(duplicate)).Contains(error => error.Contains("duplicate interop callers", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证端点互调面与匿名或权限声明冲突被拒绝
    /// </summary>
    [Test]
    public async Task Validate_EndpointInteropSurface_RejectsAnonymousAndPermission()
    {
        var anonymous = new FurionPluginManifest { Id = "demo", Name = "demo", Version = "1.0.0", Entry = "demo.dll", Endpoints = [new FurionPluginEndpoint { Method = "GET", Path = "/sealed", Handler = "Type:Member", InteropOnly = true, Anonymous = true }] };
        var permission = new FurionPluginManifest { Id = "demo", Name = "demo", Version = "1.0.0", Entry = "demo.dll", Endpoints = [new FurionPluginEndpoint { Method = "GET", Path = "/sealed", Handler = "Type:Member", InteropCallers = ["alpha"], Permission = "demo.read" }] };

        await Assert.That(FurionPluginManifestParser.Validate(anonymous)).Contains(error => error.Contains("interop-only surface with 'anonymous'", StringComparison.Ordinal));
        await Assert.That(FurionPluginManifestParser.Validate(permission)).Contains(error => error.Contains("interop-only surface with 'permission'", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证合法签名对象被接受
    /// </summary>
    [Test]
    public async Task Validate_SignatureValid_Passes()
    {
        var manifest = new FurionPluginManifest { Id = "demo", Name = "demo", Version = "1.0.0", Entry = "demo.dll", PackageSha256 = new string('a', 64), Signature = Signature("RSA-SHA256", new string('a', 64)) };

        var errors = FurionPluginManifestParser.Validate(manifest);

        await Assert.That(errors).IsEmpty();
    }

    /// <summary>
    /// 验证签名非法字段逐项收集错误
    /// </summary>
    [Test]
    public async Task Validate_SignatureInvalidFields_CollectsErrors()
    {
        var manifest = new FurionPluginManifest { Id = "demo", Name = "demo", Version = "1.0.0", Entry = "demo.dll", Signature = new FurionPluginSignature { Algorithm = "RSA-SHA1", Fingerprint = "zz", Signer = " ", SignedAtUtc = DateTimeOffset.UtcNow, PublicKey = "!!!", Value = "!!!" } };

        var errors = FurionPluginManifestParser.Validate(manifest);

        await Assert.That(errors).Contains(error => error.Contains("algorithm", StringComparison.Ordinal));
        await Assert.That(errors).Contains(error => error.Contains("fingerprint", StringComparison.Ordinal));
        await Assert.That(errors).Contains(error => error.Contains("signer", StringComparison.Ordinal));
        await Assert.That(errors).Contains(error => error.Contains("publicKey", StringComparison.Ordinal));
        await Assert.That(errors).Contains(error => error.Contains("value", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证清单签名字段 JSON 往返保留
    /// </summary>
    [Test]
    public async Task Parse_SignatureField_RoundTrips()
    {
        var signature = Signature("RSA-SHA256", new string('b', 64));
        var manifest = new FurionPluginManifest { Id = "demo", Name = "demo", Version = "1.0.0", Entry = "demo.dll", PackageSha256 = new string('b', 64), Signature = signature };

        var parsed = FurionPluginManifestParser.Parse(JsonSerializer.Serialize(manifest));

        await Assert.That(parsed.Signature!.Fingerprint).IsEqualTo(signature.Fingerprint);
        await Assert.That(parsed.Signature.Signer).IsEqualTo(signature.Signer);
        await Assert.That(parsed.Signature.PublicKey).IsEqualTo(signature.PublicKey);
        await Assert.That(parsed.Signature.Value).IsEqualTo(signature.Value);
    }

    /// <summary>
    /// 验证联系方式字段 JSON 往返保留
    /// </summary>
    [Test]
    public async Task Parse_ContactField_RoundTrips()
    {
        var manifest = new FurionPluginManifest { Id = "demo", Name = "demo", Version = "1.0.0", Entry = "demo.dll", Contact = new FurionPluginContact { Email = "monksoul@furion.net", Url = "https://furion.net" } };

        var parsed = FurionPluginManifestParser.Parse(JsonSerializer.Serialize(manifest));

        await Assert.That(parsed.Contact!.Email).IsEqualTo("monksoul@furion.net");
        await Assert.That(parsed.Contact.Url).IsEqualTo("https://furion.net");
    }

    /// <summary>
    /// 验证联系方式合法时被接受
    /// </summary>
    /// <param name="email">联系邮箱</param>
    /// <param name="url">联系网址</param>
    [Test]
    [Arguments("monksoul@furion.net", "https://furion.net")]
    [Arguments("a@b.co", null)]
    [Arguments(null, "https://furion.net")]
    [Arguments("a@b.co", "http://furion.net/x?y=1")]
    public async Task Validate_ContactValid_Passes(string? email, string? url)
    {
        var manifest = new FurionPluginManifest { Id = "demo", Name = "demo", Version = "1.0.0", Entry = "demo.dll", Contact = new FurionPluginContact { Email = email, Url = url } };

        await Assert.That(FurionPluginManifestParser.Validate(manifest)).IsEmpty();
    }

    /// <summary>
    /// 验证联系方式双空被拒绝
    /// </summary>
    [Test]
    public async Task Validate_ContactBothEmpty_CollectsError()
    {
        var manifest = new FurionPluginManifest { Id = "demo", Name = "demo", Version = "1.0.0", Entry = "demo.dll", Contact = new FurionPluginContact { Email = " ", Url = "" } };

        var errors = FurionPluginManifestParser.Validate(manifest);

        await Assert.That(errors).Contains(error => error.Contains("at least one", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证共享契约声明往返解析
    /// </summary>
    [Test]
    public async Task Parse_ContractsField_RoundTrips()
    {
        var manifest = new FurionPluginManifest { Id = "demo", Name = "demo", Version = "1.0.0", Entry = "demo.dll", SharedContracts = ["Furion.X.Contracts", "Acme.Contracts"] };
        var json = JsonSerializer.Serialize(manifest);

        var parsed = JsonSerializer.Deserialize<FurionPluginManifest>(json);

        await Assert.That(parsed).IsNotNull();
        await Assert.That(parsed.SharedContracts).Count().IsEqualTo(2);
        await Assert.That(parsed.SharedContracts[0]).IsEqualTo("Furion.X.Contracts");
        await Assert.That(parsed.SharedContracts[1]).IsEqualTo("Acme.Contracts");
    }

    /// <summary>
    /// 验证管理面契约声明往返解析后被接受
    /// </summary>
    [Test]
    public async Task Parse_AdministrationContractsField_RoundTripsAndValidates()
    {
        var manifest = new FurionPluginManifest
        {
            Id = "demo",
            Name = "demo",
            Version = "1.0.0",
            Entry = "demo.dll",
            AdministrationContracts = ["Acme.Contracts.IAdministrationStore", "Acme.Contracts.IAuditStore"]
        };
        var json = JsonSerializer.Serialize(manifest);

        var parsed = JsonSerializer.Deserialize<FurionPluginManifest>(json);

        await Assert.That(parsed).IsNotNull();
        await Assert.That(parsed.AdministrationContracts).Count().IsEqualTo(2);
        await Assert.That(parsed.AdministrationContracts[0]).IsEqualTo("Acme.Contracts.IAdministrationStore");
        await Assert.That(FurionPluginManifestParser.Validate(parsed)).IsEmpty();

        var invalid = new FurionPluginManifest
        {
            Id = "demo",
            Name = "demo",
            Version = "1.0.0",
            Entry = "demo.dll",
            AdministrationContracts = ["not a type name"]
        };
        await Assert.That(FurionPluginManifestParser.Validate(invalid)).Contains(error => error.Contains("administrationContracts", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证共享契约合法简单名被接受
    /// </summary>
    /// <param name="contract">契约程序集简单名</param>
    [Test]
    [Arguments("Furion.X.Contracts")]
    [Arguments("Acme.Contracts")]
    [Arguments("Contracts")]
    [Arguments("A1.B2_C3")]
    public async Task Validate_ContractsValid_Passes(string contract)
    {
        var manifest = new FurionPluginManifest { Id = "demo", Name = "demo", Version = "1.0.0", Entry = "demo.dll", SharedContracts = [contract] };

        var errors = FurionPluginManifestParser.Validate(manifest);

        await Assert.That(errors).DoesNotContain(error => error.Contains("Contracts entry", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证共享契约非法简单名逐项收集错误
    /// </summary>
    /// <param name="contract">非法契约简单名</param>
    [Test]
    [Arguments("a/b")]
    [Arguments("a b")]
    [Arguments("../escape")]
    [Arguments("1starts-with-digit")]
    [Arguments("no-hyphen")]
    [Arguments("trailing.")]
    public async Task Validate_ContractsInvalid_CollectsErrors(string contract)
    {
        var manifest = new FurionPluginManifest { Id = "demo", Name = "demo", Version = "1.0.0", Entry = "demo.dll", SharedContracts = [contract] };

        var errors = FurionPluginManifestParser.Validate(manifest);

        await Assert.That(errors).Contains(error => error.Contains("Contracts entry", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证共享契约空条目收集错误
    /// </summary>
    [Test]
    public async Task Validate_ContractsEmptyEntry_CollectsError()
    {
        var manifest = new FurionPluginManifest { Id = "demo", Name = "demo", Version = "1.0.0", Entry = "demo.dll", SharedContracts = [" "] };

        var errors = FurionPluginManifestParser.Validate(manifest);

        await Assert.That(errors).Contains(error => error.Contains("Contracts entry is required", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证联系方式非法邮箱与非法网址逐项收集错误
    /// </summary>
    [Test]
    public async Task Validate_ContactInvalidFields_CollectsErrors()
    {
        var manifest = new FurionPluginManifest { Id = "demo", Name = "demo", Version = "1.0.0", Entry = "demo.dll", Contact = new FurionPluginContact { Email = "not-an-email", Url = "ftp://furion.net" } };

        var errors = FurionPluginManifestParser.Validate(manifest);

        await Assert.That(errors).Contains(error => error.Contains("contact.email", StringComparison.Ordinal));
        await Assert.That(errors).Contains(error => error.Contains("contact.url", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证联系方式非法网址逐项收集错误
    /// </summary>
    /// <param name="url">联系网址</param>
    [Test]
    [Arguments("ftp://furion.net")]
    [Arguments("not a uri")]
    [Arguments("::")]
    [Arguments("http://")]
    public async Task Validate_ContactInvalidUrl_CollectsError(string url)
    {
        var manifest = new FurionPluginManifest { Id = "demo", Name = "demo", Version = "1.0.0", Entry = "demo.dll", Contact = new FurionPluginContact { Email = "a@b.co", Url = url } };

        var errors = FurionPluginManifestParser.Validate(manifest);

        await Assert.That(errors).Contains(error => error.Contains("contact.url", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证联系方式未知字段被忽略
    /// </summary>
    [Test]
    public async Task Parse_ContactUnknownFields_Ignored()
    {
        var manifest = FurionPluginManifestParser.Parse("""{ "id": "demo", "name": "demo", "version": "1.0.0", "entry": "demo.dll", "contact": { "email": "a@b.co", "unknown": 42 } }""");

        await Assert.That(manifest.Contact!.Email).IsEqualTo("a@b.co");
        await Assert.That(manifest.Contact.Url).IsNull();
    }

    /// <summary>
    /// 验证前端缓存策略声明可被解析
    /// </summary>
    [Test]
    public async Task Parse_FrontendCachePolicy_AcceptsNoStore()
    {
        var manifest = FurionPluginManifestParser.Parse("""
            { "id": "demo", "name": "demo", "version": "1.0.0", "entry": "demo.dll", "frontend": { "path": "wwwroot", "entry": "index.html", "cachePolicy": "no-store" } }
            """);

        await Assert.That(manifest.Frontend!.CachePolicy).IsEqualTo(FurionPluginFrontend.NoStoreCachePolicy);
    }

    /// <summary>
    /// 验证前端缓存策略非法取值被拒绝
    /// </summary>
    [Test]
    public async Task Validate_FrontendCachePolicyInvalid_CollectsError()
    {
        var manifest = new FurionPluginManifest
        {
            Id = "demo",
            Name = "demo",
            Version = "1.0.0",
            Shape = FurionPluginShape.Frontend,
            Frontend = new FurionPluginFrontend { Path = "wwwroot", Entry = "index.html", CachePolicy = "aggressive" }
        };

        var errors = FurionPluginManifestParser.Validate(manifest);

        await Assert.That(errors).Contains(error => error.Contains("cachePolicy", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证前端长期缓存路径声明可被解析
    /// </summary>
    [Test]
    public async Task Parse_FrontendImmutablePaths_AcceptsList()
    {
        var manifest = FurionPluginManifestParser.Parse("""
            { "id": "demo", "name": "demo", "version": "1.0.0", "entry": "demo.dll", "frontend": { "path": "wwwroot", "entry": "index.html", "immutablePaths": ["_next/static/", "app.css"] } }
            """);

        await Assert.That(manifest.Frontend!.ImmutablePaths).IsEquivalentTo(["_next/static/", "app.css"]);
    }

    /// <summary>
    /// 验证前端长期缓存路径非法项被拒绝
    /// </summary>
    /// <param name="immutablePath">非法路径声明</param>
    [Test]
    [Arguments("../secret")]
    [Arguments("/_next/static/")]
    [Arguments("_next\\static\\")]
    [Arguments("_next/static#hash")]
    [Arguments("")]
    public async Task Validate_FrontendImmutablePathsInvalidEntry_CollectsError(string immutablePath)
    {
        var manifest = new FurionPluginManifest
        {
            Id = "demo",
            Name = "demo",
            Version = "1.0.0",
            Shape = FurionPluginShape.Frontend,
            Frontend = new FurionPluginFrontend { Path = "wwwroot", Entry = "index.html", ImmutablePaths = [immutablePath] }
        };

        var errors = FurionPluginManifestParser.Validate(manifest);

        await Assert.That(errors).Contains(error => error.Contains("immutablePaths", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证前端长期缓存路径忽略大小写不得重复
    /// </summary>
    [Test]
    public async Task Validate_FrontendImmutablePathsDuplicate_CollectsError()
    {
        var manifest = new FurionPluginManifest
        {
            Id = "demo",
            Name = "demo",
            Version = "1.0.0",
            Shape = FurionPluginShape.Frontend,
            Frontend = new FurionPluginFrontend
            {
                Path = "wwwroot",
                Entry = "index.html",
                ImmutablePaths = ["_next/static/", "_NEXT/static/"]
            }
        };

        var errors = FurionPluginManifestParser.Validate(manifest);

        await Assert.That(errors).Contains(error => error.Contains("Duplicate frontend immutable path", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证前端长期缓存路径声明数量超过上限被拒绝
    /// </summary>
    [Test]
    public async Task Validate_FrontendImmutablePathsTooMany_CollectsError()
    {
        var manifest = new FurionPluginManifest
        {
            Id = "demo",
            Name = "demo",
            Version = "1.0.0",
            Shape = FurionPluginShape.Frontend,
            Frontend = new FurionPluginFrontend
            {
                Path = "wwwroot",
                Entry = "index.html",
                ImmutablePaths = [.. Enumerable.Range(0, 65).Select(static index => $"assets/chunk-{index}.js")]
            }
        };

        var errors = FurionPluginManifestParser.Validate(manifest);

        await Assert.That(errors).Contains(error => error.Contains("at most 64", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证前端根路径改写声明可被解析
    /// </summary>
    [Test]
    public async Task Parse_FrontendRewritePaths_AcceptsList()
    {
        var manifest = FurionPluginManifestParser.Parse("""
            { "id": "demo", "name": "demo", "version": "1.0.0", "entry": "demo.dll", "frontend": { "path": "wwwroot", "entry": "index.html", "rewritePaths": ["/_next/", "/docs"] } }
            """);

        await Assert.That(manifest.Frontend!.RewritePaths).IsEquivalentTo(["/_next/", "/docs"]);
    }

    /// <summary>
    /// 验证前端根路径改写非法项被拒绝
    /// </summary>
    /// <param name="rewritePath">非法根路径声明</param>
    [Test]
    [Arguments("")]
    [Arguments("docs/")]
    [Arguments("//cdn/")]
    [Arguments("/docs/../x")]
    [Arguments("/docs\\x")]
    [Arguments("/docs?x=1")]
    [Arguments("/docs#x")]
    [Arguments("/docs//x")]
    [Arguments("/docs x")]
    [Arguments("/./x")]
    public async Task Validate_FrontendRewritePathsInvalidEntry_CollectsError(string rewritePath)
    {
        var manifest = new FurionPluginManifest
        {
            Id = "demo",
            Name = "demo",
            Version = "1.0.0",
            Shape = FurionPluginShape.Frontend,
            Frontend = new FurionPluginFrontend { Path = "wwwroot", Entry = "index.html", RewritePaths = [rewritePath] }
        };

        var errors = FurionPluginManifestParser.Validate(manifest);

        await Assert.That(errors).Contains(error => error.Contains("rewritePaths", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证前端根路径改写忽略大小写与尾斜杠不得重复
    /// </summary>
    [Test]
    public async Task Validate_FrontendRewritePathsDuplicate_CollectsError()
    {
        var manifest = new FurionPluginManifest
        {
            Id = "demo",
            Name = "demo",
            Version = "1.0.0",
            Shape = FurionPluginShape.Frontend,
            Frontend = new FurionPluginFrontend
            {
                Path = "wwwroot",
                Entry = "index.html",
                RewritePaths = ["/Docs/", "/docs"]
            }
        };

        var errors = FurionPluginManifestParser.Validate(manifest);

        await Assert.That(errors).Contains(error => error.Contains("Duplicate frontend rewrite path", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证前端根路径改写声明数量超过上限被拒绝
    /// </summary>
    [Test]
    public async Task Validate_FrontendRewritePathsTooMany_CollectsError()
    {
        var manifest = new FurionPluginManifest
        {
            Id = "demo",
            Name = "demo",
            Version = "1.0.0",
            Shape = FurionPluginShape.Frontend,
            Frontend = new FurionPluginFrontend
            {
                Path = "wwwroot",
                Entry = "index.html",
                RewritePaths = [.. Enumerable.Range(0, 65).Select(static index => $"/path-{index}/")]
            }
        };

        var errors = FurionPluginManifestParser.Validate(manifest);

        await Assert.That(errors).Contains(error => error.Contains("at most 64", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证端点接受域清单合法声明被接受并保留
    /// </summary>
    [Test]
    public async Task Parse_EndpointRealms_AcceptsValidList()
    {
        var manifest = FurionPluginManifestParser.Parse("""
            { "id": "demo", "name": "demo", "version": "1.0.0", "entry": "demo.dll",
              "endpoints": [{ "method": "GET", "path": "/items", "handler": "Demo:Items", "permission": "items.read", "realms": ["host", "self", "partner-plugin", "*"] }] }
            """);

        await Assert.That(manifest.Endpoints[0].Realms).IsEquivalentTo(["host", "self", "partner-plugin", "*"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证端点接受域非法、重复与冲突声明被拒绝
    /// </summary>
    [Test]
    public async Task Validate_EndpointRealms_RejectsInvalidDuplicateAndConflicts()
    {
        var invalid = new FurionPluginManifest { Id = "demo", Name = "demo", Version = "1.0.0", Entry = "demo.dll", Endpoints = [new FurionPluginEndpoint { Method = "GET", Path = "/items", Handler = "Demo:Items", Permission = "items.read", Realms = ["Host"] }] };
        var duplicate = new FurionPluginManifest { Id = "demo", Name = "demo", Version = "1.0.0", Entry = "demo.dll", Endpoints = [new FurionPluginEndpoint { Method = "GET", Path = "/items", Handler = "Demo:Items", Permission = "items.read", Realms = ["self", "self"] }] };
        var anonymous = new FurionPluginManifest { Id = "demo", Name = "demo", Version = "1.0.0", Entry = "demo.dll", Endpoints = [new FurionPluginEndpoint { Method = "GET", Path = "/items", Handler = "Demo:Items", Anonymous = true, Realms = ["self"] }] };
        var interop = new FurionPluginManifest { Id = "demo", Name = "demo", Version = "1.0.0", Entry = "demo.dll", Endpoints = [new FurionPluginEndpoint { Method = "GET", Path = "/items", Handler = "Demo:Items", InteropOnly = true, Realms = ["self"] }] };

        await Assert.That(FurionPluginManifestParser.Validate(invalid)).Contains(error => error.Contains("invalid realm", StringComparison.Ordinal));
        await Assert.That(FurionPluginManifestParser.Validate(duplicate)).Contains(error => error.Contains("duplicate realms", StringComparison.Ordinal));
        await Assert.That(FurionPluginManifestParser.Validate(anonymous)).Contains(error => error.Contains("'realms' with 'anonymous'", StringComparison.Ordinal));
        await Assert.That(FurionPluginManifestParser.Validate(interop)).Contains(error => error.Contains("'realms' with the interop-only surface", StringComparison.Ordinal));
    }

    /// <summary>
    /// 构建签名对象
    /// </summary>
    /// <param name="algorithm">算法</param>
    /// <param name="fingerprint">指纹</param>
    /// <returns>签名对象</returns>
    private static FurionPluginSignature Signature(string algorithm, string fingerprint) => new()
    {
        Algorithm = algorithm,
        Fingerprint = fingerprint,
        Signer = "signer",
        SignedAtUtc = DateTimeOffset.UtcNow,
        PublicKey = "AQID",
        Value = "AQID"
    };
}
