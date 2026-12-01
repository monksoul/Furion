// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests.ModuleFixtures.Broken;

/// <summary>
/// 两节点依赖环里的一个模块
/// </summary>
/// <remarks>
/// 它声明排在 <see cref="CycleBetaModule" /> 之后。
/// <see cref="CycleBetaModule" /> 也声明排在它之后，两者互相等待。
/// 装配这类模块必定失败，可检查环检测是否生效。
/// </remarks>
[FurionModule(After = [typeof(CycleBetaModule)])]
public sealed class CycleAlphaModule : IFurionModule;

/// <summary>
/// 两节点依赖环里的另一个模块
/// </summary>
/// <remarks>
/// 它声明排在 <see cref="CycleAlphaModule" /> 之后。
/// <see cref="CycleAlphaModule" /> 也声明排在它之后，两者互相等待。
/// 装配这类模块必定失败，可检查环检测是否生效。
/// </remarks>
[FurionModule(After = [typeof(CycleAlphaModule)])]
public sealed class CycleBetaModule : IFurionModule;

/// <summary>
/// 没有无参构造器的模块
/// </summary>
/// <remarks>
/// 只有一个带字符串参数的构造器。
/// 模块装配需要无参构造器，缺了就无法装配。
/// </remarks>
public sealed class NoConstructorModule : IFurionModule
{
    /// <summary>
    /// 初始化缺少无参构造器的模块
    /// </summary>
    /// <param name="value">构造参数</param>
    public NoConstructorModule(string value) => Value = value;

    /// <summary>
    /// 构造参数值
    /// </summary>
    public string Value { get; }
}

/// <summary>
/// 一构造就抛异常的模块
/// </summary>
/// <remarks>
/// 无参构造器一调用就抛出 <see cref="InvalidOperationException" />。
/// 装配这类模块必定失败。
/// </remarks>
public sealed class ThrowingConstructorModule : IFurionModule
{
    /// <summary>
    /// 初始化构造即失败的模块
    /// </summary>
    /// <exception cref="InvalidOperationException">始终抛出</exception>
    public ThrowingConstructorModule() => throw new InvalidOperationException("Module fixture constructor failure.");
}
