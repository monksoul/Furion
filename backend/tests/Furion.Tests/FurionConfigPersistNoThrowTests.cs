// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.PlatformModules;
using Microsoft.Extensions.Primitives;

namespace Furion.Tests;

/// <summary>
/// 运行时配置落盘不反噬写入路径测试
/// </summary>
/// <remarks>
/// 覆盖落盘抛异常时写入仍生效且节级变更令牌照常通知。
/// </remarks>
public sealed class FurionConfigPersistNoThrowTests
{
    /// <summary>
    /// 验证落盘抛异常时写入仍生效且节级令牌触发
    /// </summary>
    [Test]
    public async Task Set_WhenStoreThrows_DoesNotThrowAndNotifiesSection()
    {
        var builder = new ConfigurationBuilder();
        builder.AddFurionConfiguration();
        var configuration = builder.Build();
        var provider = configuration.GetFurionConfiguration()!;

        var store = new ThrowingConfigurationStore();
        _ = ChangeToken.OnChange(configuration.GetReloadToken, () =>
            FurionConfigurationModule.Persist(provider, store, NullLogger<FurionConfigurationModule>.Instance));

        var sectionToken = configuration.GetSection("Furion:Plugins:demo").GetReloadToken();

        provider.Set("Furion:Plugins:demo:Name", "value");

        await Assert.That(store.SaveCalls > 0).IsTrue();
        await Assert.That(configuration["Furion:Plugins:demo:Name"]).IsEqualTo("value");
        await Assert.That(sectionToken.HasChanged).IsTrue();
    }

    /// <summary>
    /// 保存恒抛异常的配置存储假实现
    /// </summary>
    /// <remarks>
    /// <c>Save</c> 每次递增计数并抛 IO 异常，模拟磁盘满或权限失败。
    /// </remarks>
    private sealed class ThrowingConfigurationStore : IFurionConfigurationStore
    {
        /// <summary>
        /// <c>Save</c> 调用次数
        /// </summary>
        public int SaveCalls;

        /// <inheritdoc />
        public IReadOnlyList<FurionConfigurationStoredEntry> Load() => [];

        /// <inheritdoc />
        public void Save(IReadOnlyList<FurionConfigurationStoredEntry> entries, long generation)
        {
            Interlocked.Increment(ref SaveCalls);
            throw new IOException("disk full");
        }
    }
}
