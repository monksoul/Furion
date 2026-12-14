// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Web.Endpoints;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 插件清单根地址落点字段的解析与校验测试
/// </summary>
/// <remarks>
/// 覆盖合法形态、非法形态与挂载槽位限制。
/// 带端点声明的清单解析后仍保留根地址落点。
/// </remarks>
public sealed class FurionPluginHomeManifestTests
{
    /// <summary>
    /// 验证插件内绝对路径原样保留
    /// </summary>
    [Test]
    public async Task Parse_HomeAbsolute_KeepsValue()
    {
        var manifest = FurionPluginManifestParser.Parse("""
            {
              "id": "demo",
              "name": "演示",
              "version": "1.0.0",
              "entry": "Demo.dll",
              "home": "/Monitor"
            }
            """);

        await Assert.That(manifest.Home).IsEqualTo("/Monitor");
    }

    /// <summary>
    /// 验证不带前导斜杠的路径原样保留
    /// </summary>
    [Test]
    public async Task Parse_HomeRelative_KeepsValue()
    {
        var manifest = FurionPluginManifestParser.Parse("""
            {
              "id": "demo",
              "name": "演示",
              "version": "1.0.0",
              "entry": "Demo.dll",
              "home": "Monitor"
            }
            """);

        await Assert.That(manifest.Home).IsEqualTo("Monitor");
    }

    /// <summary>
    /// 验证带端点声明的清单补全权限后根地址落点仍在
    /// </summary>
    [Test]
    public async Task Parse_HomeWithEndpoints_KeepsValue()
    {
        var manifest = FurionPluginManifestParser.Parse("""
            {
              "id": "demo",
              "name": "演示",
              "version": "1.0.0",
              "entry": "Demo.dll",
              "home": "/monitor",
              "endpoints": [
                { "method": "GET", "path": "/ping", "text": "pong", "anonymous": true }
              ]
            }
            """);

        await Assert.That(manifest.Home).IsEqualTo("/monitor");
        await Assert.That(manifest.Endpoints.Count).IsEqualTo(1);
    }

    /// <summary>
    /// 验证非法的根地址落点被拒绝
    /// </summary>
    /// <remarks>
    /// 插件根自身、互联网地址、上级目录跳转、协议相对地址、查询串与片段都不能当落点。
    /// </remarks>
    /// <param name="home">非法落点</param>
    [Test]
    [Arguments("/")]
    [Arguments("//cdn.example.com/monitor")]
    [Arguments("../monitor")]
    [Arguments("/a/../b")]
    [Arguments("https://example.com/monitor")]
    [Arguments("/monitor?tab=1")]
    [Arguments("/monitor#top")]
    [Arguments("/monitor/{id}")]
    [Arguments("/monitor page")]
    public async Task Parse_HomeInvalid_Throws(string home)
    {
        var json = JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["id"] = "demo",
            ["name"] = "演示",
            ["version"] = "1.0.0",
            ["entry"] = "Demo.dll",
            ["home"] = home
        });

        await Assert.That(() => FurionPluginManifestParser.Parse(json)).ThrowsExactly<FurionPluginPackageException>();
    }

    /// <summary>
    /// 验证管理槽与非普通槽拒绝声明根地址落点
    /// </summary>
    /// <remarks>
    /// 管理槽与前端槽自身就是根地址，声明落点会被拒绝。
    /// </remarks>
    [Test]
    public async Task Parse_HomeOnAdminMount_Throws()
    {
        var manifest = """
            {
              "id": "demo",
              "name": "演示",
              "version": "1.0.0",
              "mountAt": "admin",
              "frontend": { "path": "wwwroot", "entry": "index.html" },
              "home": "/dashboard"
            }
            """;

        await Assert.That(() => FurionPluginManifestParser.Parse(manifest)).ThrowsExactly<FurionPluginPackageException>();
    }

    /// <summary>
    /// 验证落点指向插件内不存在的路径时被判为不可用
    /// </summary>
    [Test]
    public async Task Validate_UnresolvedHome_ReturnsReason()
    {
        var record = new FurionPluginRecord
        {
            PluginId = "demo",
            Manifest = new FurionPluginManifest
            {
                Id = "demo",
                Name = "演示",
                Version = "1.0.0",
                Entry = "Demo.dll",
                Home = "/missing"
            },
            State = FurionPluginState.Enabled,
            InstallPath = Path.GetTempPath(),
            InstalledAtUtc = DateTimeOffset.UnixEpoch
        };

        var reason = FurionPluginHomeValidator.Validate(record, "/furion", new ServiceCollection().BuildServiceProvider(), new FurionPluginEndpointDataSource());

        await Assert.That(reason).IsNotNull();
        await Assert.That(reason!).Contains("/furion/demo/missing");
    }

    /// <summary>
    /// 验证未声明落点且两个来源占根时被判为冲突
    /// </summary>
    [Test]
    public async Task Validate_TwoRootOwners_ReturnsConflict()
    {
        var record = new FurionPluginRecord
        {
            PluginId = "demo",
            Manifest = new FurionPluginManifest
            {
                Id = "demo",
                Name = "演示",
                Version = "1.0.0",
                Entry = "Demo.dll",
                Endpoints =
                [
                    new FurionPluginEndpoint { Method = "GET", Path = "/", Text = "root" },
                    new FurionPluginEndpoint { Method = "GET", Path = "/", Text = "dup" }
                ]
            },
            State = FurionPluginState.Enabled,
            InstallPath = Path.GetTempPath(),
            InstalledAtUtc = DateTimeOffset.UnixEpoch
        };

        var reason = FurionPluginHomeValidator.Validate(record, "/furion", new ServiceCollection().BuildServiceProvider(), new FurionPluginEndpointDataSource());

        await Assert.That(reason).IsNotNull();
        await Assert.That(reason!).Contains("both answer the plugin root");
    }

    /// <summary>
    /// 验证落点带路由占位符或空白时被判为不可用
    /// </summary>
    [Test]
    public async Task Validate_HomeWithTemplateOrWhitespace_ReturnsReason()
    {
        foreach (var home in new[] { "/monitor/{id}", "/monitor page" })
        {
            var record = new FurionPluginRecord
            {
                PluginId = "demo",
                Manifest = new FurionPluginManifest
                {
                    Id = "demo",
                    Name = "演示",
                    Version = "1.0.0",
                    Entry = "Demo.dll",
                    Home = home
                },
                State = FurionPluginState.Enabled,
                InstallPath = Path.GetTempPath(),
                InstalledAtUtc = DateTimeOffset.UnixEpoch
            };

            var reason = FurionPluginHomeValidator.Validate(record, "/furion",
                new ServiceCollection().BuildServiceProvider(), new FurionPluginEndpointDataSource());

            await Assert.That(reason).IsNotNull();
        }
    }
}
