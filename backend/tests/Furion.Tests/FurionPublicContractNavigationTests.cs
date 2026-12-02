// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Runtime;

namespace Furion.Tests;

/// <summary>
/// 公开契约导航完整性测试
/// </summary>
/// <remarks>
/// 契约总目录与索引登记的扩展契约必须真实公开且形状可用。
/// </remarks>
public sealed class FurionPublicContractNavigationTests
{
    /// <summary>
    /// 验证三个扩展契约公开且形状可用
    /// </summary>
    [Test]
    public async Task DocumentedExtensionContracts_ArePublic()
    {
        await Assert.That(typeof(IFurionStartupNoticeProvider).IsPublic).IsTrue();
        await Assert.That(typeof(IFurionStartupNoticeProvider).GetMethod(nameof(IFurionStartupNoticeProvider.GetStartupNotices))).IsNotNull();
        await Assert.That(typeof(IFurionTenantScope).IsPublic).IsTrue();
        await Assert.That(typeof(IFurionTenantScope).GetMethod(nameof(IFurionTenantScope.Change))).IsNotNull();
        await Assert.That(typeof(IFurionHostOnlyEvent).IsPublic).IsTrue();
        await Assert.That(typeof(IFurionHostOnlyEvent).IsInterface).IsTrue();
    }
}
