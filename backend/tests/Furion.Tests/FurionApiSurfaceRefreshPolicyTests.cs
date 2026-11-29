// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Runtime;

namespace Furion.Tests;

/// <summary>
/// 插件接口面重建策略测试
/// </summary>
/// <remarks>
/// 停用只置失效，由下次文档请求按需重建。
/// 卸载与退役立刻重建。
/// </remarks>
public sealed class FurionApiSurfaceRefreshPolicyTests
{
    /// <summary>
    /// 验证只有卸载与退役需要立刻重建
    /// </summary>
    [Test]
    public async Task NeedsEagerRebuild_OnlyForRemovalReasons()
    {
        await Assert.That(FurionApiSurfaceRefreshPolicy.NeedsEagerRebuild(FurionDiscoveryRetireReason.Disabled)).IsFalse()
            .Because("disabling a plugin must not rebuild the whole API surface inside the exclusive management gate");
        await Assert.That(FurionApiSurfaceRefreshPolicy.NeedsEagerRebuild(FurionDiscoveryRetireReason.Uninstalled)).IsTrue();
        await Assert.That(FurionApiSurfaceRefreshPolicy.NeedsEagerRebuild(FurionDiscoveryRetireReason.Retired)).IsTrue();
    }
}
