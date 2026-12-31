// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.Caching;
using System.Collections;
using System.Runtime.Loader;

namespace Furion.Tests;

/// <summary>
/// 宿主实例缓存扫描测试
/// </summary>
public sealed class FurionHostCacheEvictionTests
{
    /// <summary>
    /// 验证大字符串与大数值数组不占用扫描预算
    /// </summary>
    [Test]
    public async Task Evict_SkipsStringsAndValueArraysDuringSingletonCollection()
    {
        var provider = new FloodedProvider();

        var result = FurionHostCacheEviction.Evict(provider, AssemblyLoadContext.Default, TimeSpan.FromMilliseconds(500));

        await Assert.That(result.Truncated).IsFalse();
        await Assert.That(result.InspectedObjects).IsEqualTo(1);
    }

    /// <summary>
    /// 验证枚举失败的集合不中断扫描
    /// </summary>
    [Test]
    public async Task Evict_ThrowingEnumerableField_ContinuesScan()
    {
        var provider = new BrokenProvider();

        var result = FurionHostCacheEviction.Evict(provider, AssemblyLoadContext.Default, TimeSpan.FromMilliseconds(500));

        await Assert.That(result.Truncated).IsFalse();
        await Assert.That(result.InspectedObjects).IsEqualTo(1);
    }

    /// <summary>
    /// 含大文本与大数值数组的缓存提供器
    /// </summary>
    private sealed class FloodedProvider : IServiceProvider
    {
        /// <summary>
        /// 根作用域模拟对象
        /// </summary>
        private readonly FloodedScope _scope = new();

        /// <inheritdoc />
        public object? GetService(Type serviceType) => serviceType == typeof(FloodedScope) ? _scope : null;
    }

    /// <summary>
    /// 含大文本与大数值数组的作用域
    /// </summary>
    private sealed class FloodedScope
    {
        /// <summary>
        /// 长文本
        /// </summary>
        public string Text = new('x', 4096);

        /// <summary>
        /// 大数值数组
        /// </summary>
        public int[] Numbers = new int[4096];

        /// <summary>
        /// 已解析单例表
        /// </summary>
        public Dictionary<Type, object?> Resolved = new() { [typeof(object)] = new object() };
    }

    /// <summary>
    /// 含枚举失败集合的缓存提供器
    /// </summary>
    private sealed class BrokenProvider : IServiceProvider
    {
        /// <summary>
        /// 根作用域模拟对象
        /// </summary>
        private readonly BrokenScope _scope = new();

        /// <inheritdoc />
        public object? GetService(Type serviceType) => serviceType == typeof(BrokenScope) ? _scope : null;
    }

    /// <summary>
    /// 含枚举失败集合的作用域
    /// </summary>
    private sealed class BrokenScope
    {
        /// <summary>
        /// 枚举即抛错的集合
        /// </summary>
        public IEnumerable Broken = new ThrowingEnumerable();

        /// <summary>
        /// 已解析单例表
        /// </summary>
        public Dictionary<Type, object?> Resolved = new() { [typeof(object)] = new object() };
    }

    /// <summary>
    /// 枚举即抛错的集合
    /// </summary>
    private sealed class ThrowingEnumerable : IEnumerable
    {
        /// <summary>
        /// 返回枚举器时抛出异常
        /// </summary>
        /// <returns>不返回枚举器</returns>
        /// <exception cref="InvalidOperationException">调用时总是抛出</exception>
        public IEnumerator GetEnumerator() => throw new InvalidOperationException("enumeration failed.");
    }
}
