// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 配置键别名与属性名一致性测试
/// </summary>
/// <remarks>
/// 配置键取选项属性名，不另设别名属性。
/// </remarks>
public sealed class FurionConfigurationKeyAliasTests
{
    /// <summary>
    /// 验证各选项的开关属性与配置键同名
    /// </summary>
    [Test]
    public async Task ConfigurationKeys_UsePropertyNamesDirectly()
    {
        await Assert.That(typeof(FurionCacheEvictionOptions).GetProperty(nameof(FurionCacheEvictionOptions.Enabled))).IsNotNull();
        await Assert.That(typeof(FurionCacheEvictionOptions).GetProperty("CacheEvictionEnabled")).IsNull();
        await Assert.That(typeof(FurionDiscoveryOptions).GetProperty(nameof(FurionDiscoveryOptions.Enabled))).IsNotNull();
        await Assert.That(typeof(FurionDiscoveryOptions).GetProperty("DiscoveryEnabled")).IsNull();
        await Assert.That(typeof(FurionWatchdogOptions).GetProperty(nameof(FurionWatchdogOptions.Enabled))).IsNotNull();
        await Assert.That(typeof(FurionWatchdogOptions).GetProperty("WatchdogEnabled")).IsNull();
        await Assert.That(typeof(FurionModuleOptions).GetProperty(nameof(FurionModuleOptions.LogOrder))).IsNotNull();
        await Assert.That(typeof(FurionModuleOptions).GetProperty("LogOrderEnabled")).IsNull();
    }
}
