// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;

namespace Furion.Tests;

/// <summary>
/// 包入口布局裁决的测试
/// </summary>
/// <remarks>
/// 验签侧与装载侧使用同一裁决器。
/// </remarks>
public sealed class FurionPackageLayoutParityTests
{
    /// <summary>
    /// 验证未声明目标框架的分层入口与共享裁决器结果一致
    /// </summary>
    [Test]
    public async Task ResolveEntry_EmptyTargetFrameworks_LayeredEntry_MatchesSharedAdjudicator()
    {
        var installPath = TestHelpers.CreateTempDirectory();
        try
        {
            var layeredDirectory = Path.Combine(installPath, "lib", "net11.0");
            Directory.CreateDirectory(layeredDirectory);
            File.WriteAllBytes(Path.Combine(layeredDirectory, "Demo.dll"), [1, 2, 3]);

            var manifest = new FurionPluginManifest
            {
                Id = "demo",
                Name = "demo",
                Version = "1.0.0",
                Entry = "Demo.dll"
            };

            var resolved = FurionPluginPackageLayout.ResolveEntry(manifest, installPath, "Demo.dll");
            var sharedResolved = FurionPackageEntryPaths.Resolve(["lib/net11.0/Demo.dll"], "Demo.dll", []);

            await Assert.That(sharedResolved).Count().IsEqualTo(1);
            await Assert.That(resolved).IsEqualTo(sharedResolved[0])
                .Because("the loader must delegate to the shared package layout adjudicator instead of assuming a flat entry");
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(installPath);
        }
    }
}
