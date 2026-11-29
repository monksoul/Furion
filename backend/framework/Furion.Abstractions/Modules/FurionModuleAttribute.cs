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
    /// 本模块必须排在这些模块后面
    /// </summary>
    public Type[]? After { get; init; }

    /// <summary>
    /// 本模块必须排在这些模块前面
    /// </summary>
    public Type[]? Before { get; init; }
}
