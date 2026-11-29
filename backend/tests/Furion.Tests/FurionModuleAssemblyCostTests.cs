// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Collections;

namespace Furion.Tests;

/// <summary>
/// 模块装配对宿主服务集合的操作纪律测试
/// </summary>
/// <remarks>
/// 装配器不得清空宿主服务集合并回填，宿主集合是持续累积的共享对象，
/// 清空会让已持有集合视图的调用方看到空集合，代价也随模块数乘注册数增长。
/// </remarks>
internal sealed class FurionModuleAssemblyCostTests
{
    /// <summary>
    /// 服务相位不清空宿主服务集合
    /// </summary>
    [Test]
    public async Task ServicePhase_DoesNotClearHostCollection()
    {
        var builder = WebApplication.CreateBuilder();
        var tracking = new TrackingServiceCollection(builder.Services);

        _ = FurionModuleAssembler.RunServicePhase(
            tracking,
            new FurionOptions { Modules = new FurionModuleOptions { LogOrderEnabled = false } },
            new FurionModuleSeed(builder));

        await Assert.That(tracking.ClearCount).IsEqualTo(0);
        await Assert.That(builder.Services.Count).IsGreaterThan(0);
    }

    /// <summary>
    /// 记录清空次数的服务集合包装
    /// </summary>
    /// <param name="inner">被包装的宿主服务集合</param>
    private sealed class TrackingServiceCollection(IServiceCollection inner) : IServiceCollection
    {
        /// <summary>
        /// 清空调用次数
        /// </summary>
        public int ClearCount { get; private set; }

        /// <inheritdoc />
        public ServiceDescriptor this[int index]
        {
            get => inner[index];
            set => inner[index] = value;
        }

        /// <inheritdoc />
        public int Count => inner.Count;

        /// <inheritdoc />
        public bool IsReadOnly => inner.IsReadOnly;

        /// <inheritdoc />
        public void Add(ServiceDescriptor item) => inner.Add(item);

        /// <inheritdoc />
        public void Clear()
        {
            ClearCount++;
            inner.Clear();
        }

        /// <inheritdoc />
        public bool Contains(ServiceDescriptor item) => inner.Contains(item);

        /// <inheritdoc />
        public void CopyTo(ServiceDescriptor[] array, int arrayIndex) => inner.CopyTo(array, arrayIndex);

        /// <inheritdoc />
        public IEnumerator GetEnumerator() => inner.GetEnumerator();

        /// <summary>
        /// 泛型枚举
        /// </summary>
        /// <returns>服务描述项枚举器</returns>
        IEnumerator<ServiceDescriptor> IEnumerable<ServiceDescriptor>.GetEnumerator() => inner.GetEnumerator();

        /// <inheritdoc />
        public int IndexOf(ServiceDescriptor item) => inner.IndexOf(item);

        /// <inheritdoc />
        public void Insert(int index, ServiceDescriptor item) => inner.Insert(index, item);

        /// <inheritdoc />
        public bool Remove(ServiceDescriptor item) => inner.Remove(item);

        /// <inheritdoc />
        public void RemoveAt(int index) => inner.RemoveAt(index);
    }
}
