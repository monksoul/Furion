// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Collections.ObjectModel;

namespace Furion;

/// <summary>
/// 缓存驱逐选项
/// </summary>
/// <remarks>
/// 配置节 <c>Furion:CacheEviction</c>，第三方静态缓存按类型名指定。
/// 关闭总开关只跳过锚点释放，仍执行卸载与回收确认。
/// 逐条关闭只跳过该规则，未知规则名忽略。
/// </remarks>
public sealed class FurionCacheEvictionOptions
{
    /// <summary>
    /// 是否在插件卸载时释放宿主缓存锚点，默认真
    /// </summary>
    /// <exception cref="NotSupportedException">选项已冻结后赋值时抛出</exception>
    public bool Enabled
    {
        get => _enabled;
        set
        {
            ThrowIfFrozen();
            _enabled = value;
        }
    }

    /// <summary>
    /// 总开关的存储字段
    /// </summary>
    private bool _enabled = true;

    /// <summary>
    /// 逐条关闭的缓存驱逐规则名，默认空
    /// </summary>
    /// <remarks>
    /// 规则名见 <c>FurionCacheEvictionRules</c> 的常量，例如 <c>mvc</c>、<c>json</c>。
    /// </remarks>
    /// <exception cref="ArgumentNullException">赋值为空时抛出</exception>
    /// <exception cref="NotSupportedException">选项已冻结后赋值时抛出</exception>
    public IReadOnlyList<string> DisabledRules
    {
        get => _disabledRulesView;
        set
        {
            ThrowIfFrozen();
            ArgumentNullException.ThrowIfNull(value);
            _disabledRules = [.. value];
            _disabledRulesView = _disabledRules.AsReadOnly();
        }
    }

    /// <summary>
    /// 逐条关闭的规则名的存储字段
    /// </summary>
    private List<string> _disabledRules = [];

    /// <summary>
    /// 逐条关闭规则名的只读视图
    /// </summary>
    private ReadOnlyCollection<string> _disabledRulesView = new List<string>().AsReadOnly();

    /// <summary>
    /// 额外清扫的第三方静态缓存类型名，默认空
    /// </summary>
    /// <remarks>
    /// 每项写成 <c>类型全名, 程序集名</c> 或只写类型全名。
    /// 例如 <c>AutoMapper.Mappers.MapperRegistry, AutoMapper</c>。
    /// 只剔除键引用被卸载插件的条目，其余条目原样保留。
    /// </remarks>
    /// <exception cref="NotSupportedException">选项已冻结后赋值时抛出</exception>
    public IReadOnlyList<string> StaticSweepTargets
    {
        get => _staticSweepTargetsView;
        set
        {
            ThrowIfFrozen();
            _staticSweepTargets = value is null ? [] : [.. value];
            _staticSweepTargetsView = _staticSweepTargets.AsReadOnly();
        }
    }

    /// <summary>
    /// 第三方静态缓存清扫目标的存储字段
    /// </summary>
    private List<string> _staticSweepTargets = [];

    /// <summary>
    /// 第三方静态缓存清扫目标的只读视图
    /// </summary>
    private ReadOnlyCollection<string> _staticSweepTargetsView = new List<string>().AsReadOnly();

    /// <summary>
    /// 冻结标记
    /// </summary>
    private bool _frozen;

    /// <summary>
    /// 创建独立快照
    /// </summary>
    /// <returns>列表已复制的快照</returns>
    internal FurionCacheEvictionOptions Snapshot()
    {
        return new FurionCacheEvictionOptions
        {
            _enabled = _enabled,
            _disabledRules = [.. _disabledRules],
            _disabledRulesView = new List<string>(_disabledRules).AsReadOnly(),
            _staticSweepTargets = [.. _staticSweepTargets],
            _staticSweepTargetsView = new List<string>(_staticSweepTargets).AsReadOnly()
        };
    }

    /// <summary>
    /// 冻结选项，冻结后赋值抛出异常
    /// </summary>
    internal void Freeze() => _frozen = true;

    /// <summary>
    /// 已冻结时抛出异常
    /// </summary>
    /// <exception cref="NotSupportedException">选项已冻结时抛出</exception>
    private void ThrowIfFrozen()
    {
        if (_frozen)
        {
            throw new NotSupportedException("Plugin cache eviction options are frozen after validation; configure them before AddFurion.");
        }
    }

    /// <summary>
    /// 校验配置
    /// </summary>
    /// <exception cref="ArgumentException">规则名或清扫目标含空白条目时抛出</exception>
    internal void Validate()
    {
        foreach (var ruleName in DisabledRules)
        {
            if (string.IsNullOrWhiteSpace(ruleName))
            {
                throw new ArgumentException($"{nameof(DisabledRules)} must not contain a blank rule name.", nameof(DisabledRules));
            }
        }

        foreach (var target in StaticSweepTargets)
        {
            if (string.IsNullOrWhiteSpace(target))
            {
                throw new ArgumentException($"{nameof(StaticSweepTargets)} must not contain a blank type name.", nameof(StaticSweepTargets));
            }
        }
    }
}
