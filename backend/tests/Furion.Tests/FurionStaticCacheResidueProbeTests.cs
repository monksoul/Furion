// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Residue;
using System.Collections;
using System.Runtime.Loader;

namespace Furion.Tests;

/// <summary>
/// 静态缓存残留探针测试
/// </summary>
/// <remarks>
/// 以测试程序集自有的静态字典作为观测点，验证探针能指出真正的持有字段。
/// </remarks>
public sealed class FurionStaticCacheResidueProbeTests
{
    /// <summary>
    /// 被扫描的静态字典
    /// </summary>
    private static readonly Dictionary<Type, object> s_probeEntries = [];

    /// <summary>
    /// 无法安全检查的静态字典
    /// </summary>
    /// <remarks>
    /// 模拟平台差异或并发枚举导致探针取不到内容的缓存。
    /// </remarks>
    private static readonly ThrowingDictionary s_unverifiableCache = new();

    /// <summary>
    /// 静态字典持有插件类型时报告字段名和数量
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>测试任务</returns>
    [Test]
    public async Task Inspect_StaticDictionaryHoldsContextType_ReportsField(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        var loadContext = new AssemblyLoadContext("static-cache-probe", isCollectible: true);
        try
        {
            var assembly = loadContext.LoadFromAssemblyPath(typeof(FurionStaticCacheResidueProbeTests).Assembly.Location);
            var pluginType = assembly.GetTypes().First(static type => type.FullName?.Contains(nameof(FurionStaticCacheResidueProbeTests), StringComparison.Ordinal) == true);
            s_probeEntries[pluginType] = new object();

            var probe = new FurionStaticCacheResidueProbe();
            var leak = probe.Inspect("plugin.static-cache", new WeakReference<AssemblyLoadContext>(loadContext));

            await Assert.That(leak).IsNotNull();
            await Assert.That(leak!.Source).IsEqualTo(FurionPluginResidueSources.StaticCaches);
            await Assert.That(leak.RetainedCount).IsNotNull();
            await Assert.That(leak.RetainedCount!.Value).IsGreaterThan(0);
            await Assert.That(leak.Detail).Contains(nameof(s_probeEntries));
        }
        finally
        {
            s_probeEntries.Clear();
            loadContext.Unload();
        }
    }

    /// <summary>
    /// 静态字典只放无关条目时不报告这个字段
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>测试任务</returns>
    [Test]
    public async Task Inspect_StaticDictionaryWithoutContextType_DoesNotReportField(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        var loadContext = new AssemblyLoadContext("static-cache-clean", isCollectible: true);
        try
        {
            loadContext.LoadFromAssemblyPath(typeof(FurionStaticCacheResidueProbeTests).Assembly.Location);
            s_probeEntries[typeof(string)] = new object();

            var probe = new FurionStaticCacheResidueProbe();
            var leak = probe.Inspect("plugin.static-cache-clean", new WeakReference<AssemblyLoadContext>(loadContext));

            await Assert.That(leak?.Detail?.Contains(nameof(s_probeEntries), StringComparison.Ordinal) == true).IsFalse();
        }
        finally
        {
            s_probeEntries.Clear();
            loadContext.Unload();
        }
    }

    /// <summary>
    /// 静态字典无法安全检查时不报告为已定位泄漏
    /// </summary>
    /// <remarks>
    /// 无法枚举的字典只代表未知，不能当成确认持有的残留。否则跨平台或并发场景会误报泄漏。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>测试任务</returns>
    [Test]
    public async Task Inspect_UnverifiableStaticDictionary_DoesNotReportLeak(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        GC.KeepAlive(s_unverifiableCache);
        var loadContext = new AssemblyLoadContext("static-cache-unverifiable", isCollectible: true);
        try
        {
            loadContext.LoadFromAssemblyPath(typeof(FurionStaticCacheResidueProbeTests).Assembly.Location);

            var probe = new FurionStaticCacheResidueProbe();
            var leak = probe.Inspect("plugin.static-cache-unverifiable", new WeakReference<AssemblyLoadContext>(loadContext));

            await Assert.That(leak).IsNull()
                .Because("A dictionary that cannot be inspected is unknown, not a confirmed retained reference.");
        }
        finally
        {
            loadContext.Unload();
        }
    }

    /// <summary>
    /// 枚举即抛异常的字典
    /// </summary>
    /// <remarks>
    /// 静态字段扫描发现该类型后，探针按“无法安全检查”处理而不是报告泄漏。
    /// </remarks>
    private sealed class ThrowingDictionary : IDictionary
    {
        /// <summary>
        /// 按对象取或写值，始终抛异常
        /// </summary>
        /// <param name="key">字典键</param>
        public object? this[object key]
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        /// <summary>
        /// 键集合，访问即抛异常
        /// </summary>
        public ICollection Keys => throw new NotSupportedException();

        /// <summary>
        /// 值集合，访问即抛异常
        /// </summary>
        public ICollection Values => throw new NotSupportedException();

        /// <summary>
        /// 是否只读
        /// </summary>
        public bool IsReadOnly => false;

        /// <summary>
        /// 是否固定大小
        /// </summary>
        public bool IsFixedSize => false;

        /// <summary>
        /// 条目数
        /// </summary>
        public int Count => 0;

        /// <summary>
        /// 同步根对象
        /// </summary>
        public object SyncRoot => this;

        /// <summary>
        /// 是否同步访问
        /// </summary>
        public bool IsSynchronized => false;

        /// <summary>
        /// 添加条目，始终抛异常
        /// </summary>
        /// <param name="key">字典键</param>
        /// <param name="value">字典值</param>
        public void Add(object key, object? value) => throw new NotSupportedException();

        /// <summary>
        /// 清空字典
        /// </summary>
        public void Clear()
        {
        }

        /// <summary>
        /// 判断是否包含键
        /// </summary>
        /// <param name="key">字典键</param>
        /// <returns>恒为假</returns>
        public bool Contains(object key) => false;

        /// <summary>
        /// 获取枚举器，始终抛异常
        /// </summary>
        /// <returns>不会返回</returns>
        public IDictionaryEnumerator GetEnumerator() => throw new NotSupportedException();

        /// <summary>
        /// 获取非泛型枚举器，始终抛异常
        /// </summary>
        /// <returns>不会返回</returns>
        IEnumerator IEnumerable.GetEnumerator() => throw new NotSupportedException();

        /// <summary>
        /// 移除条目
        /// </summary>
        /// <param name="key">字典键</param>
        public void Remove(object key)
        {
        }

        /// <summary>
        /// 复制条目，始终抛异常
        /// </summary>
        /// <param name="array">目标数组</param>
        /// <param name="index">起始索引</param>
        public void CopyTo(Array array, int index) => throw new NotSupportedException();
    }
}
