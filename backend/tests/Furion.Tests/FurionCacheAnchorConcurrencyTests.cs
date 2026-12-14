// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.Caching;
using System.Collections;
using System.Collections.Concurrent;
using System.Runtime.Loader;

namespace Furion.Tests;

/// <summary>
/// 缓存锚点并发安全替换测试
/// </summary>
/// <remarks>
/// 卸载期反射清理不得原地改写框架持有的普通字典。
/// 普通字典整体替换字段引用，读取方要么看到旧表要么看到新表。
/// </remarks>
public sealed class FurionCacheAnchorConcurrencyTests
{
    /// <summary>
    /// 验证替换条目后不改动原字典实例
    /// </summary>
    [Test]
    public async Task ReplaceOwnedEntries_PlainDictionary_ReplacesReferenceAndKeepsUnowned()
    {
        var host = new DictionaryHost();
        host.Table["owned"] = 1;
        host.Table["keep"] = 2;
        var field = typeof(DictionaryHost).GetField("_table", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var original = host.Table;

        var ok = FurionCacheReflection.TryReplaceOwnedEntries(field, host, key => (string)key == "owned", out var removed);

        await Assert.That(ok).IsTrue();
        await Assert.That(removed).IsEqualTo(1);
        await Assert.That(ReferenceEquals(host.Table, original)).IsFalse()
            .Because("a plain dictionary must be replaced as a whole instead of being mutated in place.");
        await Assert.That(host.Table.ContainsKey("keep")).IsTrue();
        await Assert.That(host.Table.ContainsKey("owned")).IsFalse();
        await Assert.That(original.ContainsKey("owned")).IsTrue()
            .Because("the original instance is left to whoever already holds it; the sweep only swaps the field reference.");
    }

    /// <summary>
    /// 验证替换普通字典时保留原比较器
    /// </summary>
    [Test]
    public async Task ReplaceOwnedEntries_CustomComparer_PreservesComparer()
    {
        var host = new DictionaryHost();
        var field = typeof(DictionaryHost).GetField("_table", BindingFlags.Instance | BindingFlags.NonPublic)!;
        field.SetValue(host, new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["owned"] = 1,
            ["keep"] = 2
        });

        var ok = FurionCacheReflection.TryReplaceOwnedEntries(field, host, key => (string)key == "owned", out var removed);

        await Assert.That(ok).IsTrue();
        await Assert.That(removed).IsEqualTo(1);
        await Assert.That(host.Table.Comparer).IsSameReferenceAs(StringComparer.OrdinalIgnoreCase);
        await Assert.That(host.Table.ContainsKey("KEEP")).IsTrue();
    }

    /// <summary>
    /// 验证并发写入期间替换后宿主表仍然可用
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ReplaceOwnedEntries_WithConcurrentWriter_KeepsHostTableUsable(CancellationToken cancellationToken)
    {
        var host = new DictionaryHost();
        for (var index = 0; index < 64; index++)
        {
            host.Table["keep" + index] = index;
        }

        var field = typeof(DictionaryHost).GetField("_table", BindingFlags.Instance | BindingFlags.NonPublic)!;
        using var stop = new CancellationTokenSource();
        var writer = Task.Run(async () =>
        {
            var index = 0;
            while (!stop.IsCancellationRequested)
            {
                try
                {
                    if (field.GetValue(host) is Dictionary<string, int> current)
                    {
                        current["live" + index++] = index;
                    }
                }
                catch (Exception exception) when (exception is InvalidOperationException or IndexOutOfRangeException or ArgumentException)
                {
                }

                await Task.Yield();
            }
        }, cancellationToken);

        for (var round = 0; round < 32; round++)
        {
            _ = FurionCacheReflection.TryReplaceOwnedEntries(field, host, key => (string)key == "owned", out _);
        }

        await stop.CancelAsync();
        await writer;

        var table = (IDictionary)field.GetValue(host)!;
        table["probe"] = 1;
        await Assert.That(table.Contains("probe")).IsTrue()
            .Because("the host table must stay a usable dictionary after repeated concurrent replacement.");
        await Assert.That(table.Count).IsGreaterThanOrEqualTo(64);
    }

    /// <summary>
    /// 验证普通字典判为不安全而并发字典判为安全
    /// </summary>
    [Test]
    public async Task IsSafeForConcurrentMutation_PlainFalse_ConcurrentTrue()
    {
        await Assert.That(FurionCacheReflection.IsSafeForConcurrentMutation(new Dictionary<string, int>())).IsFalse();
        await Assert.That(FurionCacheReflection.IsSafeForConcurrentMutation(new ConcurrentDictionary<string, int>())).IsTrue();
    }

    /// <summary>
    /// 装载插件程序集的测试装载上下文
    /// </summary>
    private sealed class ProbeLoadContext() : AssemblyLoadContext("cache-dict-probe-" + Guid.NewGuid().ToString("N"), isCollectible: true)
    {
        /// <inheritdoc />
        protected override Assembly? Load(AssemblyName assemblyName) => null;
    }

    /// <summary>
    /// 带普通字典字段的宿主
    /// </summary>
    private sealed class DictionaryHost
    {
        /// <summary>
        /// 宿主缓存表
        /// </summary>
        private Dictionary<string, int> _table = new();

        /// <summary>
        /// 宿主当前缓存表
        /// </summary>
        public Dictionary<string, int> Table => _table;
    }
}
