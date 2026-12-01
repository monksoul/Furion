// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Globalization;

namespace Furion.Tests;

/// <summary>
/// 插件注册中心并发变更测试
/// </summary>
/// <remarks>
/// 变更锁与暂停屏障串行化所有管理操作。
/// 并发安装必须全部成功，不能死锁或丢记录。
/// </remarks>
public sealed class FurionPluginRegistryConcurrencyTests
{
    /// <summary>
    /// 验证并发安装全部成功且记录完整
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ConcurrentInstalls_AllCompleteWithoutDeadlock(CancellationToken cancellationToken)
    {
        using var context = new RegistryTestContext();
        var installs = Enumerable.Range(0, 8)
            .Select(index => context.Registry.InstallAsync(
                TestHelpers.PackageWithManifest(TestHelpers.Manifest("concurrent-" + index.ToString(CultureInfo.InvariantCulture), version: "1.0.0")),
                new FurionInstallOptions { ActivateAfterInstall = true },
                cancellationToken))
            .ToArray();

        var results = await Task.WhenAll(installs).WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);

        await Assert.That(results).Count().IsEqualTo(8);
        foreach (var chain in results)
        {
            await Assert.That(chain).HasSingleItem();
        }
        var installed = context.Registry.Installed;
        await Assert.That(installed.Count(static record => record.PluginId.StartsWith("concurrent-", StringComparison.Ordinal))).IsEqualTo(8);
    }
}
