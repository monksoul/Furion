// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Collections.ObjectModel;

namespace Furion.Modules;

/// <summary>
/// 模块选项
/// </summary>
/// <remarks>
/// 配置节 <c>Furion:Modules</c>。
/// </remarks>
public sealed class FurionModuleOptions
{
    /// <summary>
    /// 额外扫描的程序集名，默认空
    /// </summary>
    /// <remarks>
    /// 只解析已经装载的程序集，不主动加载。
    /// 校验后不可再改。
    /// </remarks>
    /// <exception cref="NotSupportedException">冻结后修改时抛出</exception>
    public IReadOnlyList<string> Assemblies
    {
        get => _assemblies;
        set
        {
            ThrowIfFrozen();
            _assemblies = value;
        }
    }

    /// <summary>
    /// 是否在启动时打印装配顺序
    /// </summary>
    /// <remarks>
    /// 默认真。
    /// 信息级只输出数量汇总，调试级逐条列出完整顺序。
    /// 校验后不可再改。
    /// </remarks>
    /// <exception cref="NotSupportedException">冻结后修改时抛出</exception>
    [ConfigurationKeyName("LogOrder")]
    public bool LogOrderEnabled
    {
        get => _logOrderEnabled;
        set
        {
            ThrowIfFrozen();
            _logOrderEnabled = value;
        }
    }

    /// <summary>
    /// 程序集清单
    /// </summary>
    private IReadOnlyList<string> _assemblies = [];

    /// <summary>
    /// 是否打印装配顺序
    /// </summary>
    private bool _logOrderEnabled = true;

    /// <summary>
    /// 是否已冻结
    /// </summary>
    private bool _frozen;

    /// <summary>
    /// 校验选项是否合法
    /// </summary>
    /// <exception cref="ArgumentNullException">程序集清单为空时抛出</exception>
    /// <exception cref="ArgumentException">程序集名为空白或重复声明时抛出</exception>
    internal void Validate()
    {
        ArgumentNullException.ThrowIfNull(Assemblies);
        var declared = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var assembly in Assemblies)
        {
            if (string.IsNullOrWhiteSpace(assembly))
            {
                throw new ArgumentException("Module assembly names must not be empty.", nameof(Assemblies));
            }

            if (!declared.Add(assembly))
            {
                throw new ArgumentException($"Module assembly '{assembly}' is declared more than once.", nameof(Assemblies));
            }
        }

        _assemblies = new ReadOnlyCollection<string>([.. _assemblies]);
        _frozen = true;
    }

    /// <summary>
    /// 已冻结时拒绝修改
    /// </summary>
    /// <exception cref="NotSupportedException">冻结后修改时抛出</exception>
    private void ThrowIfFrozen()
    {
        if (_frozen)
        {
            throw new NotSupportedException("Module options are frozen after validation; change them only during host configuration.");
        }
    }

    /// <summary>
    /// 用另一份选项整体替换本选项的取值
    /// </summary>
    /// <param name="source">来源选项</param>
    /// <exception cref="ArgumentNullException">来源选项为空时抛出</exception>
    internal void ReplaceWith(FurionModuleOptions source)
    {
        ArgumentNullException.ThrowIfNull(source);
        _assemblies = new ReadOnlyCollection<string>([.. source.Assemblies]);
        _logOrderEnabled = source.LogOrderEnabled;
        _frozen = true;
    }
}
