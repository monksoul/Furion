// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Dependency;
using Furion.Plugins.ExternalProcess;
using Furion.Plugins.Manifest;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 清单重建的字段完整性测试
/// </summary>
/// <remarks>
/// 解析器规范化与本地化合并都会重建清单对象。
/// 新增清单字段时两处都要同步复制，漏一处即静默丢字段。
/// 样例清单只做字段复制比对，不要求是合法清单。
/// </remarks>
public sealed class FurionPluginManifestCopyTests
{
    /// <summary>
    /// 验证样例清单给每个字段都赋了非默认值
    /// </summary>
    [Test]
    public async Task FullManifest_AssignsEveryProperty()
    {
        var full = FullManifest();
        var empty = new FurionPluginManifest { Id = "empty", Name = "空", Version = "0.0.1" };

        foreach (var property in typeof(FurionPluginManifest).GetProperties(BindingFlags.Public | BindingFlags.Instance)
                     .Where(static property => property.CanWrite))
        {
            var assigned = property.GetValue(full);
            var fallback = property.GetValue(empty);
            await Assert.That(Equals(assigned, fallback)).IsFalse()
                .Because($"{property.Name} must be assigned a non-default value so the copy tests cover it.");
        }
    }

    /// <summary>
    /// 验证解析器规范化保留清单全部字段
    /// </summary>
    [Test]
    public async Task Normalize_PreservesEveryManifestField()
    {
        var manifest = FullManifest();
        var normalize = typeof(FurionPluginManifestParser)
            .GetMethod("NormalizeManifest", BindingFlags.NonPublic | BindingFlags.Static);

        await Assert.That(normalize).IsNotNull();
        var normalized = (FurionPluginManifest)normalize!.Invoke(null, [manifest])!;

        await Assert.That(JsonSerializer.Serialize(normalized)).IsEqualTo(JsonSerializer.Serialize(manifest));
    }

    /// <summary>
    /// 验证本地化合并保留清单全部字段
    /// </summary>
    [Test]
    public async Task Localize_PreservesEveryManifestField()
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var manifest = FullManifest();
            var localizer = new FurionManifestLocalizer(NullLogger<FurionManifestLocalizer>.Instance);

            var resolved = localizer.Resolve(directory, manifest, "en");

            await Assert.That(JsonSerializer.Serialize(resolved)).IsEqualTo(JsonSerializer.Serialize(manifest));
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory, wait: true);
        }
    }

    /// <summary>
    /// 构建每个字段都非默认值的清单
    /// </summary>
    /// <returns>插件清单</returns>
    private static FurionPluginManifest FullManifest() => new()
    {
        Schema = "https://furion.net/schemas/furion-plugin.schema.json",
        Id = "demo",
        Name = "演示",
        Version = "1.0.0",
        TargetFurionVersion = "6",
        PackageSha256 = new string('A', 64),
        Description = "描述",
        Author = "作者",
        Company = "公司",
        Contact = new FurionPluginContact { Email = "demo@example.com", Url = "https://example.com" },
        License = "MIT",
        Repository = "https://example.com/repo",
        Homepage = "https://example.com",
        Icon = "assets/icon.svg",
        Dependencies = [FurionPluginDependency.Parse("furion-sqlite>=1.0.0")],
        NuGetPackages = new Dictionary<string, string> { ["Acme.Data"] = "1.2.3" },
        Entry = "Demo.dll",
        Shape = FurionPluginShape.Process,
        IsSystem = true,
        Endpoints =
        [
            new FurionPluginEndpoint
            {
                Method = "GET",
                Path = "/ping",
                Description = "端点说明",
                Permission = "demo.read",
                Text = "pong",
                ContentType = "text/plain",
                Anonymous = false,
                Tags = ["group"]
            }
        ],
        Frontend = new FurionPluginFrontend
        {
            Path = "wwwroot",
            Entry = "index.html",
            BasePath = "ui",
            CachePolicy = FurionPluginFrontend.NoStoreCachePolicy,
            ImmutablePaths = ["_next/static/"],
            RewritePaths = ["/_next/", "/guide/"]
        },
        Home = "/monitor",
        MountAt = FurionPluginMountSlot.Root,
        Signature = new FurionPluginSignature
        {
            Version = IFurionPackageSignature.CurrentVersion,
            Algorithm = IFurionPackageSignature.AlgorithmName,
            Fingerprint = new string('B', 64),
            Signer = "作者",
            SignedAtUtc = DateTimeOffset.UnixEpoch,
            PublicKey = Convert.ToBase64String([1, 2, 3]),
            Value = Convert.ToBase64String([4, 5, 6])
        },
        Licensing = new FurionPluginLicensing { Required = true },
        SharedContracts = ["Acme.Contracts"],
        HostAssemblies = ["Acme.Common"],
        AdministrationContracts = ["Acme.IAcmeStore"],
        TargetFrameworks = ["net11.0"],
        Process = new FurionPluginProcess { Command = ["dotnet"], Arguments = ["Demo.App.dll"] },
        Extensions = new Dictionary<string, JsonElement>
        {
            ["com.acme.category"] = JsonSerializer.SerializeToElement("tools")
        },
        Tags = ["search", "分类"]
    };
}
