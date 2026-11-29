// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.ExternalProcess;
using Furion.Plugins.Manifest;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 进程型插件协议默认值的测试
/// </summary>
/// <remarks>
/// 契约默认值、包裹类型默认值与清单 Schema 默认值必须同源，任一处漂移即失败。
/// </remarks>
public sealed class FurionPluginProcessDefaultsTests
{
    /// <summary>
    /// 验证包裹类型默认值取自协议常量
    /// </summary>
    [Test]
    public async Task WrapperDefaults_ComeFromProtocolConstants()
    {
        var health = new FurionPluginProcessHealth();
        var shutdown = new FurionPluginProcessShutdown();

        await Assert.That(health.Path).IsEqualTo(FurionPluginProcessDefaults.HealthPath);
        await Assert.That(health.Port).IsEqualTo(FurionPluginProcessDefaults.MainPortName);
        await Assert.That(shutdown.Path).IsEqualTo(FurionPluginProcessDefaults.ShutdownPath);
    }

    /// <summary>
    /// 验证清单 Schema 的默认值与协议常量一致
    /// </summary>
    /// <remarks>
    /// Schema 以 JSON 文本随契约程序集分发，Schema 随契约程序集分发，改协议常量必须同步改 Schema。
    /// </remarks>
    [Test]
    public async Task ManifestSchemaDefaults_MatchProtocolConstants()
    {
        using var stream = (await Assert.That(typeof(FurionPluginManifest).Assembly.GetManifestResourceStream("Furion.Plugins.furion-plugin.schema.json")).IsAssignableTo<Stream>())!;
        using var document = JsonDocument.Parse(stream);
        var definitions = document.RootElement.GetProperty("$defs");

        await Assert.That(SchemaDefault(definitions, "processHealth", "path")).IsEqualTo(FurionPluginProcessDefaults.HealthPath);
        await Assert.That(SchemaDefault(definitions, "processHealth", "port")).IsEqualTo(FurionPluginProcessDefaults.MainPortName);
        await Assert.That(SchemaDefault(definitions, "processShutdown", "path")).IsEqualTo(FurionPluginProcessDefaults.ShutdownPath);
    }

    /// <summary>
    /// 验证未声明端口的清单可以用主端口名声明健康探针
    /// </summary>
    /// <remarks>
    /// 端口由宿主在激活时自动提供，清单侧只声明名字。
    /// </remarks>
    [Test]
    public async Task Parse_PortlessProcessWithHealth_AcceptsMainPortName()
    {
        var json = $$"""
            {
              "id": "portless",
              "name": "Portless",
              "version": "1.0.0",
              "shape": "process",
              "process": {
                "command": ["dotnet", "portless.dll"],
                "health": { "path": "{{FurionPluginProcessDefaults.HealthPath}}", "port": "{{FurionPluginProcessDefaults.MainPortName}}" }
              }
            }
            """;

        var manifest = FurionPluginManifestParser.Parse(json);

        await Assert.That(manifest.Process!.Ports).IsEmpty();
        await Assert.That(manifest.Process.Health!.Port).IsEqualTo(FurionPluginProcessDefaults.MainPortName);
        await Assert.That(manifest.Process.Health.Path).IsEqualTo(FurionPluginProcessDefaults.HealthPath);
    }

    /// <summary>
    /// 读取 Schema 里某个属性声明的默认值
    /// </summary>
    /// <param name="definitions">Schema 的 $defs 节点</param>
    /// <param name="definitionName">定义名</param>
    /// <param name="propertyName">属性名</param>
    /// <returns>默认值字符串</returns>
    private static string? SchemaDefault(JsonElement definitions, string definitionName, string propertyName)
        => definitions.GetProperty(definitionName).GetProperty("properties").GetProperty(propertyName).GetProperty("default").GetString();
}
