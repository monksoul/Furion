// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Modules;

/// <summary>
/// 模块声明特性
/// </summary>
/// <remarks>
/// 声明模块之间的顺序依赖。
/// 不贴这个特性就是独立模块，没有顺序要求。
/// 依赖用类型引用表达，不接受数字序号。
/// </remarks>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
public sealed class FurionModuleAttribute : Attribute
{
    /// <summary>
    /// 本模块必须排在其后的模块类型，未声明时为空
    /// </summary>
    /// <remarks>
    /// 赋值时复制一份，改动传入的数组不影响本特性。
    /// </remarks>
    public Type[]? After
    {
        get => _after;
        init => _after = value is null ? null : [.. value];
    }

    /// <summary>
    /// 本模块必须排在其前的模块类型，未声明时为空
    /// </summary>
    /// <remarks>
    /// 赋值时复制一份，改动传入的数组不影响本特性。
    /// </remarks>
    public Type[]? Before
    {
        get => _before;
        init => _before = value is null ? null : [.. value];
    }

    /// <summary>
    /// 后置依赖类型数组
    /// </summary>
    private Type[]? _after;

    /// <summary>
    /// 前置依赖类型数组
    /// </summary>
    private Type[]? _before;
}
