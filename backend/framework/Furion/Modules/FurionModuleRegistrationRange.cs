// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Modules;

/// <summary>
/// 一个模块在服务集合里贡献的服务描述项
/// </summary>
/// <remarks>
/// 按描述项引用判断某个服务注册来自哪个模块。
/// 描述项从集合里删除后不再参与归属判断。
/// </remarks>
internal sealed class FurionModuleRegistrationRange
{
    /// <summary>
    /// 初始化模块注册项集合
    /// </summary>
    /// <param name="descriptors">模块贡献的服务描述项</param>
    /// <param name="source">来源</param>
    /// <exception cref="ArgumentNullException">服务描述项集合为空时抛出</exception>
    public FurionModuleRegistrationRange(IReadOnlyList<ServiceDescriptor> descriptors, FurionModuleSource source)
    {
        ArgumentNullException.ThrowIfNull(descriptors);
        Descriptors = descriptors;
        Source = source;
    }

    /// <summary>
    /// 模块贡献的服务描述项
    /// </summary>
    public IReadOnlyList<ServiceDescriptor> Descriptors { get; }

    /// <summary>
    /// 来源
    /// </summary>
    public FurionModuleSource Source { get; }
}
