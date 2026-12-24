// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using System.Text;

namespace Furion.Tests;

/// <summary>
/// 进程型插件清单校验规则测试
/// </summary>
/// <remarks>
/// 进程段、事件、端口与健康检查的拒绝条件逐条断言。
/// 合法进程清单必须整体接受，拒绝规则不得误伤合法输入。
/// 用例都走 JSON 解析入口，与真实包内清单同路径。
/// </remarks>
public sealed class FurionPluginProcessManifestTests
{
    /// <summary>
    /// 验证合法进程清单可整份解析
    /// </summary>
    [Test]
    public async Task Parse_CompleteProcessManifest_Passes()
    {
        var manifest = FurionPluginManifestParser.Parse(ProcessManifest("""
            "command": ["runtime/acme-agent", "--serve"],
            "workingDirectory": "runtime",
            "ports": [{ "as": "http" }, { "as": "MAIN_PORT" }],
            "health": { "intervalSeconds": 10, "initialDelaySeconds": 1, "path": "/health", "port": "http" },
            "events": ["Furion.Plugins.Registry.Events.FurionPluginInstalledEvent", "*"]
            """));

        await Assert.That(manifest.Id).IsEqualTo("acme-agent");
        await Assert.That(manifest.Shape).IsEqualTo(FurionPluginShape.Process);
        await Assert.That(manifest.Process!.Health!.Port).IsEqualTo("http");
    }

    /// <summary>
    /// 验证进程型插件接受四种挂载位置
    /// </summary>
    /// <param name="mountAt">挂载位置</param>
    [Test]
    [Arguments("plugin")]
    [Arguments("root")]
    [Arguments("admin")]
    [Arguments("fixed")]
    public async Task Parse_ProcessMountAt_AcceptsSupportedSlots(string mountAt)
    {
        var manifest = FurionPluginManifestParser.Parse($$"""
            { "id": "acme-site", "name": "site", "version": "1.0.0", "shape": "process", "mountAt": "{{mountAt}}",
              "process": { "command": ["node", "server.js"] } }
            """);

        await Assert.That(manifest.MountAt.ToString().ToLowerInvariant()).IsEqualTo(mountAt);
        await Assert.That(FurionPluginManifestParser.Validate(manifest)).IsEmpty();
    }

    /// <summary>
    /// 验证 <c>preservePath</c> 仅适用于插件挂载
    /// </summary>
    [Test]
    public async Task Parse_PreservePath_IsLimitedToPluginMount()
    {
        var plugin = FurionPluginManifestParser.Parse("""
            { "id": "acme-site", "name": "site", "version": "1.0.0", "shape": "process", "mountAt": "plugin",
              "process": { "command": ["node", "server.js"], "preservePath": true } }
            """);
        await Assert.That(plugin.Process!.PreservePath).IsTrue();
        await Assert.That(FurionPluginManifestParser.Validate(plugin)).IsEmpty();

        await AssertManifestRejected("""
            { "id": "acme-site", "name": "site", "version": "1.0.0", "shape": "process", "mountAt": "root",
              "process": { "command": ["node", "server.js"], "preservePath": true } }
            """, "only supported when mountAt is 'plugin'");
    }

    /// <summary>
    /// 验证 <c>fixed</c> 挂载仅限进程型插件
    /// </summary>
    [Test]
    public async Task Parse_FixedMount_RequiresProcessShape()
        => await AssertManifestRejected("""
            { "id": "acme-static", "name": "static", "version": "1.0.0", "shape": "frontend", "mountAt": "fixed",
              "frontend": { "path": "wwwroot", "entry": "index.html" } }
            """, "Only external-process plugins can declare mountAt 'fixed'");

    /// <summary>
    /// 验证进程段各字段的非法取值被拒
    /// </summary>
    /// <param name="fragment">期望命中的错误片段</param>
    /// <param name="mutation">改写标记</param>
    [Test]
    [Arguments("must declare the 'process' section", "shape-without-process")]
    [Arguments("must be a path inside the package", "foreign-executable")]
    [Arguments("'workingDirectory' must be a safe relative path", "escaping-working-directory")]
    [Arguments("'command' is required", "empty-command")]
    [Arguments("'command' is required", "blank-command-item")]
    [Arguments("'startupTimeoutSeconds' must be positive", "zero-startup-timeout")]
    [Arguments("'shutdownTimeoutSeconds' must be positive", "zero-shutdown-timeout")]
    [Arguments("'outputBytesLimit' must be positive", "zero-output-limit")]
    [Arguments("must be an event type name", "invalid-event-name")]
    [Arguments("Duplicate process event name", "duplicate-event-name")]
    [Arguments("'intervalSeconds' must be positive", "zero-health-interval")]
    [Arguments("'initialDelaySeconds' must not be negative", "negative-health-delay")]
    [Arguments("must be an absolute path", "empty-health-path")]
    [Arguments("port 'as' must be non-empty", "empty-port-name")]
    [Arguments("must start with a letter or underscore", "invalid-port-name")]
    [Arguments("Duplicate process port name", "duplicate-port-name")]
    [Arguments("must be one of the declared ports", "unknown-health-port")]
    [Arguments("shutdown 'path' must be an absolute path", "relative-shutdown-path")]
    [Arguments("uppercase HTTP method", "lowercase-shutdown-method")]
    public async Task Parse_InvalidProcessDeclaration_IsRejected(string fragment, string mutation)
        => await AssertManifestRejected(BuildInvalidProcess(mutation), fragment);

    /// <summary>
    /// 验证形状与槽位组合的非法清单被拒
    /// </summary>
    /// <param name="fragment">期望命中的错误片段</param>
    /// <param name="mutation">改写标记</param>
    [Test]
    [Arguments("must declare shape: process", "process-without-shape")]
    [Arguments("cannot declare 'entry'", "process-with-entry")]
    [Arguments("cannot declare endpoints", "process-with-endpoints")]
    [Arguments("cannot declare frontend", "process-with-frontend")]
    [Arguments("is reserved", "reserved-id")]
    [Arguments("cannot declare both 'anonymous' and 'integrity'", "anonymous-with-integrity")]
    [Arguments("require a 'frontend' declaration", "admin-without-frontend")]
    public async Task Parse_InvalidShapeCombination_IsRejected(string fragment, string mutation)
        => await AssertManifestRejected(BuildInvalidShape(mutation), fragment);

    /// <summary>
    /// 按标记构造形状冲突的清单
    /// </summary>
    /// <param name="mutation">改写标记</param>
    /// <returns>清单 JSON 文本</returns>
    /// <exception cref="ArgumentOutOfRangeException">标记未知时抛出</exception>
    private static string BuildInvalidShape(string mutation) => mutation switch
    {
        "process-without-shape" => """
            { "id": "acme-agent", "name": "agent", "version": "1.0.0", "entry": "Acme.dll",
              "process": { "command": ["runtime/acme-agent"] } }
            """,
        "process-with-entry" => """
            { "id": "acme-agent", "name": "agent", "version": "1.0.0", "shape": "process", "entry": "Acme.dll",
              "process": { "command": ["runtime/acme-agent"] } }
            """,
        "process-with-endpoints" => """
            { "id": "acme-agent", "name": "agent", "version": "1.0.0", "shape": "process",
              "process": { "command": ["runtime/acme-agent"] },
              "endpoints": [{ "method": "GET", "path": "/hello", "handler": "Acme:Hello" }] }
            """,
        "process-with-frontend" => """
            { "id": "acme-agent", "name": "agent", "version": "1.0.0", "shape": "process",
              "process": { "command": ["runtime/acme-agent"] },
              "frontend": { "path": "wwwroot", "entry": "index.html" } }
            """,
        "reserved-id" => """
            { "id": "auth", "name": "auth", "version": "1.0.0", "entry": "Acme.dll" }
            """,
        "anonymous-with-integrity" => """
            { "id": "acme-greeter", "name": "greeter", "version": "1.0.0", "entry": "Acme.dll",
              "endpoints": [{ "method": "GET", "path": "/hello", "handler": "Acme:Hello", "anonymous": true, "integrity": "hmac-sha256" }] }
            """,
        "admin-without-frontend" => """
            { "id": "acme-greeter", "name": "greeter", "version": "1.0.0", "entry": "Acme.dll", "mountAt": "admin" }
            """,
        _ => throw new ArgumentOutOfRangeException(nameof(mutation), mutation, "Unknown shape mutation.")
    };

    /// <summary>
    /// 验证扩展字段总量超限被拒
    /// </summary>
    [Test]
    public async Task Parse_OversizedExtensions_IsRejected()
    {
        var blob = new string('x', (int)FurionDefaults.MaxManifestExtensionsTotalBytes + 64);
        await AssertManifestRejected($$"""
            { "id": "acme-greeter", "name": "greeter", "version": "1.0.0", "entry": "Acme.dll",
              "extensions": { "blob": "{{blob}}" } }
            """, "bytes in total");
    }

    /// <summary>
    /// 验证顶层集合字段为空时按字段路径被拒
    /// </summary>
    /// <param name="field">字段名</param>
    [Test]
    [Arguments("nugetPackages")]
    [Arguments("endpoints")]
    [Arguments("sharedContracts")]
    [Arguments("targetFrameworks")]
    public async Task Parse_NullCollectionField_IsRejectedWithFieldPath(string field)
        => await AssertManifestRejected($$"""
            { "id": "acme-greeter", "name": "greeter", "version": "1.0.0", "entry": "Acme.dll", "{{field}}": null }
            """, field);

    /// <summary>
    /// 验证代码构造的依赖清单为空时按字段路径被拒
    /// </summary>
    /// <remarks>
    /// 依赖的 JSON 转换器把显式空值归一为空列表。
    /// 本条用例只覆盖代码构造的清单。
    /// </remarks>
    [Test]
    public async Task Validate_NullDependencies_IsRejectedWithFieldPath()
    {
        var manifest = new FurionPluginManifest { Id = "acme-greeter", Name = "greeter", Version = "1.0.0", Entry = "Acme.dll", Dependencies = null! };

        var errors = FurionPluginManifestParser.Validate(manifest);

        await Assert.That(errors).Contains(error => error.Contains("dependencies must not be null", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证依赖清单为空时归一为空列表
    /// </summary>
    [Test]
    public async Task Parse_NullDependencies_IsNormalizedToEmptyList()
    {
        var manifest = FurionPluginManifestParser.Parse("""
            { "id": "acme-greeter", "name": "greeter", "version": "1.0.0", "entry": "Acme.dll", "dependencies": null }
            """);

        await Assert.That(manifest.Dependencies).IsEmpty();
    }

    /// <summary>
    /// 验证进程段集合字段为空时按字段路径被拒
    /// </summary>
    /// <param name="field">进程段内的字段名</param>
    [Test]
    [Arguments("command")]
    [Arguments("args")]
    [Arguments("ports")]
    [Arguments("events")]
    public async Task Parse_NullProcessCollectionField_IsRejectedWithFieldPath(string field)
        => await AssertManifestRejected($$"""
            { "id": "acme-agent", "name": "agent", "version": "1.0.0", "shape": "process",
              "process": { "{{field}}": null } }
            """, "process." + field);

    /// <summary>
    /// 验证端点允许调用方清单为空时按字段路径被拒
    /// </summary>
    [Test]
    public async Task Parse_NullInteropCallers_IsRejectedWithFieldPath()
        => await AssertManifestRejected("""
            { "id": "acme-greeter", "name": "greeter", "version": "1.0.0", "entry": "Acme.dll",
              "endpoints": [{ "method": "GET", "path": "/hello", "handler": "Acme:Hello", "interopCallers": null }] }
            """, "endpoints[0].interopCallers");

    /// <summary>
    /// 验证端点接受域清单为空时按字段路径被拒
    /// </summary>
    [Test]
    public async Task Parse_NullEndpointRealms_IsRejectedWithFieldPath()
        => await AssertManifestRejected("""
            { "id": "acme-greeter", "name": "greeter", "version": "1.0.0", "entry": "Acme.dll",
              "endpoints": [{ "method": "GET", "path": "/hello", "handler": "Acme:Hello", "anonymous": false, "realms": null }] }
            """, "endpoints[0].realms");

    /// <summary>
    /// 验证 UTF-8 字节重载与文本重载同一套校验
    /// </summary>
    [Test]
    public async Task Parse_Utf8Overload_UsesTheSameRules()
    {
        var manifest = FurionPluginManifestParser.Parse(Encoding.UTF8.GetBytes("""
            { "id": "acme-greeter", "name": "greeter", "version": "1.0.0", "entry": "Acme.dll" }
            """));
        await Assert.That(manifest.Id).IsEqualTo("acme-greeter");

        await Assert.That(() => FurionPluginManifestParser.Parse(Encoding.UTF8.GetBytes("""
            { "id": "acme-greeter", "name": "greeter", "version": "1.0.0" }
            """))).ThrowsExactly<FurionPluginPackageException>();
        await Assert.That(() => FurionPluginManifestParser.Parse("{ not json"u8)).ThrowsExactly<FurionPluginPackageException>();
    }

    /// <summary>
    /// 断言清单文本被拒绝且明细命中给定片段
    /// </summary>
    /// <param name="json">清单 JSON 文本</param>
    /// <param name="fragment">期望命中的错误片段</param>
    private static async Task AssertManifestRejected(string json, string fragment)
    {
        var exception = (await Assert.That(() => FurionPluginManifestParser.Parse(json)).ThrowsExactly<FurionPluginPackageException>())!;
        await Assert.That(exception.Code).IsEqualTo("plugin.package.invalid_manifest");
        var details = (await Assert.That(exception.Details).IsAssignableTo<IReadOnlyList<string>>())!;
        await Assert.That(details).Contains(detail => detail.Contains(fragment, StringComparison.Ordinal));
    }

    /// <summary>
    /// 把进程段正文装进合法进程清单骨架
    /// </summary>
    /// <param name="processBody">进程段正文</param>
    /// <returns>清单 JSON 文本</returns>
    private static string ProcessManifest(string processBody) => $$"""
        { "id": "acme-agent", "name": "agent", "version": "1.0.0", "shape": "process",
          "process": { {{processBody}} } }
        """;

    /// <summary>
    /// 按标记构造含单点非法输入的进程清单
    /// </summary>
    /// <param name="mutation">改写标记</param>
    /// <returns>清单 JSON 文本</returns>
    /// <exception cref="ArgumentOutOfRangeException">标记未知时抛出</exception>
    private static string BuildInvalidProcess(string mutation) => mutation switch
    {
        "shape-without-process" => """
            { "id": "acme-agent", "name": "agent", "version": "1.0.0", "shape": "process" }
            """,
        "foreign-executable" => ProcessManifest("""
            "command": ["/usr/bin/env"]
            """),
        "escaping-working-directory" => ProcessManifest("""
            "command": ["runtime/acme-agent"], "workingDirectory": "../outside"
            """),
        "empty-command" => ProcessManifest("""
            "command": []
            """),
        "blank-command-item" => ProcessManifest("""
            "command": [" "]
            """),
        "zero-startup-timeout" => ProcessManifest("""
            "command": ["runtime/acme-agent"], "startupTimeoutSeconds": 0
            """),
        "zero-shutdown-timeout" => ProcessManifest("""
            "command": ["runtime/acme-agent"], "shutdownTimeoutSeconds": 0
            """),
        "zero-output-limit" => ProcessManifest("""
            "command": ["runtime/acme-agent"], "outputBytesLimit": 0
            """),
        "invalid-event-name" => ProcessManifest("""
            "command": ["runtime/acme-agent"], "events": ["not a type name"]
            """),
        "duplicate-event-name" => ProcessManifest("""
            "command": ["runtime/acme-agent"], "events": ["*", "*"]
            """),
        "zero-health-interval" => ProcessManifest("""
            "command": ["runtime/acme-agent"], "ports": [{ "as": "http" }],
            "health": { "intervalSeconds": 0, "path": "/health", "port": "http" }
            """),
        "negative-health-delay" => ProcessManifest("""
            "command": ["runtime/acme-agent"], "ports": [{ "as": "http" }],
            "health": { "initialDelaySeconds": -1, "path": "/health", "port": "http" }
            """),
        "empty-health-path" => ProcessManifest("""
            "command": ["runtime/acme-agent"], "ports": [{ "as": "http" }],
            "health": { "path": " ", "port": "http" }
            """),
        "empty-port-name" => ProcessManifest("""
            "command": ["runtime/acme-agent"], "ports": [{ "as": " " }]
            """),
        "invalid-port-name" => ProcessManifest("""
            "command": ["runtime/acme-agent"], "ports": [{ "as": "1bad" }]
            """),
        "duplicate-port-name" => ProcessManifest("""
            "command": ["runtime/acme-agent"],
            "ports": [{ "as": "http" }, { "as": "http" }]
            """),
        "unknown-health-port" => ProcessManifest("""
            "command": ["runtime/acme-agent"], "ports": [{ "as": "http" }],
            "health": { "path": "/health", "port": "metrics" }
            """),
        "relative-shutdown-path" => ProcessManifest("""
            "command": ["runtime/acme-agent"], "shutdown": { "path": "shutdown" }
            """),
        "lowercase-shutdown-method" => ProcessManifest("""
            "command": ["runtime/acme-agent"], "shutdown": { "method": "post" }
            """),
        _ => throw new ArgumentOutOfRangeException(nameof(mutation), mutation, "Unknown process mutation.")
    };
}
