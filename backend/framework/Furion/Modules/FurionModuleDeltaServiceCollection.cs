// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Collections;

namespace Furion.Modules;

/// <summary>
/// 模块装配期的宿主服务集合增量视图
/// </summary>
/// <remarks>
/// 新增先落增量区，读取同时看到宿主与增量。
/// 装配成功后增量一次并入宿主集合。
/// 装配失败或超时后写入被丢弃，删除与替换已落宿主且不回滚。
/// </remarks>
internal sealed class FurionModuleDeltaServiceCollection : IServiceCollection
{
    /// <summary>
    /// 宿主服务集合
    /// </summary>
    private readonly IList<ServiceDescriptor> _host;

    /// <summary>
    /// 本次模块的增量登记
    /// </summary>
    private readonly List<ServiceDescriptor> _pending = [];

    /// <summary>
    /// 视图是否已断开
    /// </summary>
    /// <remarks>
    /// 断开后读取只看宿主集合。
    /// </remarks>
    private volatile bool _detached;

    /// <summary>
    /// 视图是否已被丢弃
    /// </summary>
    /// <remarks>
    /// 装配失败或超时后为真，之后的任何写入都不再落到宿主集合。
    /// </remarks>
    private volatile bool _abandoned;

    /// <summary>
    /// 初始化增量视图
    /// </summary>
    /// <param name="host">宿主服务集合</param>
    /// <exception cref="ArgumentNullException">宿主集合为空时抛出</exception>
    public FurionModuleDeltaServiceCollection(IList<ServiceDescriptor> host)
    {
        ArgumentNullException.ThrowIfNull(host);
        _host = host;
    }

    /// <inheritdoc />
    public int Count => _host.Count + (_detached ? 0 : _pending.Count);

    /// <inheritdoc />
    public bool IsReadOnly => false;

    /// <inheritdoc />
    public ServiceDescriptor this[int index]
    {
        get
        {
            var hostCount = _host.Count;
            return index < hostCount ? _host[index] : _pending[index - hostCount];
        }
        set
        {
            if (_abandoned)
            {
                return;
            }

            var hostCount = _host.Count;
            if (index < hostCount)
            {
                _host[index] = value;
            }
            else if (!_detached)
            {
                _pending[index - hostCount] = value;
            }
        }
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">服务描述项为空时抛出</exception>
    public void Add(ServiceDescriptor item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (_detached)
        {
            return;
        }

        _pending.Add(item);
    }

    /// <summary>
    /// 清空本次模块的增量登记
    /// </summary>
    /// <remarks>
    /// 宿主集合不受影响。
    /// </remarks>
    public void Clear()
    {
        if (!_detached)
        {
            _pending.Clear();
        }
    }

    /// <inheritdoc />
    public bool Contains(ServiceDescriptor item) => _host.Contains(item) || (!_detached && _pending.Contains(item));

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">目标数组为空时抛出</exception>
    public void CopyTo(ServiceDescriptor[] array, int arrayIndex)
    {
        ArgumentNullException.ThrowIfNull(array);
        foreach (var descriptor in this)
        {
            array[arrayIndex++] = descriptor;
        }
    }

    /// <inheritdoc />
    public int IndexOf(ServiceDescriptor item)
    {
        var hostIndex = _host.IndexOf(item);
        if (hostIndex >= 0 || _detached)
        {
            return hostIndex;
        }

        var pendingIndex = _pending.IndexOf(item);
        return pendingIndex < 0 ? -1 : _host.Count + pendingIndex;
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">服务描述项为空时抛出</exception>
    /// <exception cref="InvalidOperationException">增量已提交后继续插入时抛出</exception>
    public void Insert(int index, ServiceDescriptor item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (_abandoned)
        {
            return;
        }

        if (_detached)
        {
            throw new InvalidOperationException("The module delta view has already been committed; an insert into it would be silently dropped. Add the service to the host collection instead.");
        }

        var pendingIndex = Math.Clamp(index - _host.Count, 0, _pending.Count);
        _pending.Insert(pendingIndex, item);
    }

    /// <inheritdoc />
    public bool Remove(ServiceDescriptor item)
    {
        if (_abandoned)
        {
            return false;
        }

        if (!_detached && _pending.Remove(item))
        {
            return true;
        }

        return _host.Remove(item);
    }

    /// <inheritdoc />
    public void RemoveAt(int index)
    {
        if (_abandoned)
        {
            return;
        }

        var hostCount = _host.Count;
        if (index < hostCount)
        {
            _host.RemoveAt(index);
        }
        else if (!_detached)
        {
            _pending.RemoveAt(index - hostCount);
        }
    }

    /// <summary>
    /// 本次模块并入宿主集合的服务描述项，默认空
    /// </summary>
    /// <remarks>
    /// 并入后保留当时快照。
    /// </remarks>
    public IReadOnlyList<ServiceDescriptor> Committed { get; private set; } = [];

    /// <summary>
    /// 把增量一次并入宿主集合并断开视图
    /// </summary>
    /// <remarks>
    /// 合并后本实例进入断开状态，新增不再并入宿主集合。
    /// </remarks>
    public void Commit()
    {
        if (_detached)
        {
            return;
        }

        Committed = [.. _pending];
        foreach (var descriptor in _pending)
        {
            _host.Add(descriptor);
        }

        _pending.Clear();
        _detached = true;
    }

    /// <summary>
    /// 丢弃增量并断开视图
    /// </summary>
    /// <remarks>
    /// 装配失败或超时后调用，未并入的增量被丢弃。
    /// </remarks>
    public void Detach()
    {
        _pending.Clear();
        _detached = true;
        _abandoned = true;
    }

    /// <summary>
    /// 枚举宿主登记与增量登记
    /// </summary>
    /// <returns>服务描述项枚举器</returns>
    public IEnumerator<ServiceDescriptor> GetEnumerator()
    {
        foreach (var descriptor in _host)
        {
            yield return descriptor;
        }

        if (_detached)
        {
            yield break;
        }

        foreach (var descriptor in _pending)
        {
            yield return descriptor;
        }
    }

    /// <summary>
    /// 枚举宿主登记与增量登记
    /// </summary>
    /// <returns>服务描述项枚举器</returns>
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
