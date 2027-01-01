// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.Extensions.Primitives;
using System.Collections.Immutable;
using System.Globalization;

namespace Furion.Tests;

/// <summary>
/// 运行时配置写入路径测试
/// </summary>
/// <remarks>
/// 已提交的读走不可变快照不加锁，遍历期间不受并发写入影响。
/// </remarks>
public sealed class FurionConfigurationProviderTests
{
    /// <summary>
    /// 验证表很大时单键写入不复制整表
    /// </summary>
    [Test]
    public async Task Set_LargeTable_DoesNotCopyTheWholeTable()
    {
        var provider = new FurionConfigurationProvider();
        for (var index = 0; index < 5000; index++)
        {
            await Assert.That(provider.Set("Seed:Key" + index.ToString(CultureInfo.InvariantCulture), "value", null)).IsTrue();
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var index = 0; index < 64; index++)
        {
            await Assert.That(provider.Set("Furion:Key" + index.ToString(CultureInfo.InvariantCulture), "1", null)).IsTrue();
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        await Assert.That(allocated < 1_000_000).IsTrue().Because($"Writing 64 keys into a 5000 key table must not copy the table, but {allocated} bytes were allocated.");
        await Assert.That(provider.TryGet("Seed:Key4999", out var seed)).IsTrue();
        await Assert.That(seed).IsEqualTo("value");
        await Assert.That(provider.TryGet("Furion:Key63", out var written)).IsTrue();
        await Assert.That(written).IsEqualTo("1");
    }

    /// <summary>
    /// 验证并发读写走不可变快照且读路径不分配
    /// </summary>
    [Test]
    public async Task ConcurrentReadsAndWrites_SeeLatestValueWithoutReadAllocation()
    {
        var provider = new FurionConfigurationProvider();
        await Assert.That(provider.Set("App:Name", "v0", null)).IsTrue();
        _ = provider.TryGet("App:Name", out _);

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var index = 0; index < 1024; index++)
        {
            _ = provider.TryGet("App:Name", out _);
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        await Assert.That(allocated).IsLessThan(1024)
            .Because($"lock-free reads must not allocate, but {allocated} bytes were allocated.");

        var writer = Task.Run(() =>
        {
            for (var index = 1; index <= 200; index++)
            {
                _ = provider.Set("App:Name", "v" + index.ToString(CultureInfo.InvariantCulture), null);
            }
        });
        var readers = Enumerable.Range(0, 4).Select(worker => Task.Run(() =>
        {
            for (var index = 0; index < 2000; index++)
            {
                _ = provider.TryGet("App:Name", out var value);
                _ = provider.GetChildKeys([], "App");
                if (value is null)
                {
                    throw new InvalidOperationException("a committed read must not observe a missing key");
                }
            }
        })).ToArray();
        await Task.WhenAll([writer, .. readers]);

        await Assert.That(provider.TryGet("App:Name", out var latest)).IsTrue();
        await Assert.That(latest).IsEqualTo("v200");
        await Assert.That(provider.GetChildKeys([], "App")).Contains("Name");
    }

    /// <summary>
    /// 验证按节整体替换只影响本节
    /// </summary>
    [Test]
    public async Task ReplaceSection_ReplacesOnlyTheSection()
    {
        var provider = new FurionConfigurationProvider();
        await Assert.That(provider.Set("Other:Keep", "keep", null)).IsTrue();

        var changed = provider.ReplaceSection("Section", new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
        {
            ["One"] = "1",
            ["Two"] = "2"
        });

        await Assert.That(changed).IsEqualTo(2);
        await Assert.That(provider.TryGet("Section:One", out var one)).IsTrue();
        await Assert.That(one).IsEqualTo("1");
        await Assert.That(provider.TryGet("Section:Two", out var two)).IsTrue();
        await Assert.That(two).IsEqualTo("2");

        var replaced = provider.ReplaceSection("Section", new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
        {
            ["One"] = "1"
        });

        await Assert.That(replaced).IsEqualTo(1);
        await Assert.That(provider.TryGet("Section:One", out var kept)).IsTrue();
        await Assert.That(kept).IsEqualTo("1");
        await Assert.That(provider.TryGet("Section:Two", out _)).IsFalse();
        await Assert.That(provider.TryGet("Other:Keep", out var other)).IsTrue();
        await Assert.That(other).IsEqualTo("keep");
    }

    /// <summary>
    /// 验证删除键后读不到
    /// </summary>
    [Test]
    public async Task Remove_KeyIsGone()
    {
        var provider = new FurionConfigurationProvider();
        await Assert.That(provider.Set("Furion:Alpha", "1", null)).IsTrue();

        await Assert.That(provider.Remove("Furion:Alpha")).IsTrue();

        await Assert.That(provider.TryGet("Furion:Alpha", out _)).IsFalse();
        await Assert.That(provider.Remove("Furion:Alpha")).IsFalse();
    }

    /// <summary>
    /// 验证空白节路径拒绝且不清空根节
    /// </summary>
    [Test]
    public async Task RemoveSection_Whitespace_ThrowsAndKeepsData()
    {
        var provider = new FurionConfigurationProvider();
        await Assert.That(provider.Set("Furion:Alpha", "1", null)).IsTrue();

        await Assert.That(() => provider.RemoveSection(" ")).ThrowsExactly<ArgumentException>();
        await Assert.That(provider.TryGet("Furion:Alpha", out var value)).IsTrue();
        await Assert.That(value).IsEqualTo("1");
    }

    /// <summary>
    /// 验证整节替换时同步清掉显式机密标记
    /// </summary>
    [Test]
    public async Task ReplaceSection_RemovedKey_AlsoDropsSecretMarker()
    {
        var provider = new FurionConfigurationProvider();
        await Assert.That(provider.Set("Section:Plain", "1", null, isSecret: true)).IsTrue();
        await Assert.That(provider.IsMarkedSecret("Section:Plain")).IsTrue();

        _ = provider.ReplaceSection("Section", new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase));

        await Assert.That(provider.IsMarkedSecret("Section:Plain")).IsFalse();
        await Assert.That(provider.Set("Section:Plain", "2", null)).IsTrue();
        await Assert.That(provider.IsMarkedSecret("Section:Plain")).IsFalse();
    }

    /// <summary>
    /// 验证提供程序层直接拒绝受保护键写入
    /// </summary>
    [Test]
    public async Task Set_ProtectedKey_Throws()
    {
        var provider = new FurionConfigurationProvider();

        var exception = (await Assert.That(() => provider.Set("Furion:PluginHost:TrustPolicy", "Warn", null)).ThrowsExactly<FurionConfigurationException>())!;

        await Assert.That(exception.Code).IsEqualTo("configuration.protected_key");
        await Assert.That(provider.TryGet("Furion:PluginHost:TrustPolicy", out _)).IsFalse();
    }

    /// <summary>
    /// 验证整节替换删除受保护键时拒绝且无部分写入
    /// </summary>
    [Test]
    public async Task ReplaceSection_RemovingProtectedKey_ThrowsWithoutPartialWrite()
    {
        var provider = new FurionConfigurationProvider();
        SeedSnapshot(provider, "Furion:PluginHost:TrustedAuthors", "fingerprint");

        var exception = (await Assert.That(() =>
            provider.ReplaceSection("Furion:PluginHost", new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase))).ThrowsExactly<FurionConfigurationException>())!;

        await Assert.That(exception.Code).IsEqualTo("configuration.protected_key");
        await Assert.That(provider.TryGet("Furion:PluginHost:TrustedAuthors", out var value)).IsTrue();
        await Assert.That(value).IsEqualTo("fingerprint");
    }

    /// <summary>
    /// 验证同一节的多个键只列出一个子键名
    /// </summary>
    [Test]
    public async Task GetChildKeys_NestedKeys_ReturnsDistinctChildren()
    {
        var provider = new FurionConfigurationProvider();
        await Assert.That(provider.Set("Section:First", "1", null)).IsTrue();
        await Assert.That(provider.Set("Section:Second", "2", null)).IsTrue();
        await Assert.That(provider.Set("Section:Nested:Deep", "3", null)).IsTrue();
        await Assert.That(provider.Set("Other", "4", null)).IsTrue();

        var rootChildren = provider.GetChildKeys(["Other", "Extra"], null).ToArray();
        await Assert.That(rootChildren.Length).IsEqualTo(3);
        await Assert.That(rootChildren).IsEquivalentTo(["Extra", "Other", "Section"], CollectionOrdering.Matching);

        var sectionChildren = provider.GetChildKeys([], "Section").ToArray();
        await Assert.That(sectionChildren.Length).IsEqualTo(3);
        await Assert.That(sectionChildren).IsEquivalentTo(["First", "Nested", "Second"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 直接往运行时层落一个键
    /// </summary>
    /// <param name="provider">运行时配置提供程序</param>
    /// <param name="key">配置键全路径</param>
    /// <param name="value">配置值</param>
    private static void SeedSnapshot(FurionConfigurationProvider provider, string key, string? value)
    {
        var field = typeof(FurionConfigurationProvider).GetField("_snapshot", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var current = (ImmutableDictionary<string, string?>)field.GetValue(provider)!;
        field.SetValue(provider, current.SetItem(key, value));
    }

    /// <summary>
    /// 验证订阅者抛出时写入已提交且异常不外抛
    /// </summary>
    [Test]
    public async Task Set_SubscriberThrows_WriteCommitsAndExceptionIsIsolated()
    {
        var provider = new FurionConfigurationProvider();
        using var registration = ChangeToken.OnChange(
            provider.GetReloadToken,
            static () => throw new InvalidOperationException("subscriber failed"));

        await Assert.That(provider.Set("Furion:Subscriber", "value", null)).IsTrue();
        await Assert.That(provider.TryGet("Furion:Subscriber", out var value)).IsTrue();
        await Assert.That(value).IsEqualTo("value");
    }
}
