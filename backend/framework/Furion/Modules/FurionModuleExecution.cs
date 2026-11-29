// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Modules;

/// <summary>
/// 一个待装配模块的执行项
/// </summary>
/// <remarks>
/// 应用期结束后随装配计划一起释放。
/// </remarks>
/// <param name="instance">模块实例</param>
/// <param name="descriptor">模块描述符</param>
internal sealed class FurionModuleExecution(IFurionModule instance, FurionModuleDescriptor descriptor)
{
    /// <summary>
    /// 模块实例
    /// </summary>
    public IFurionModule Instance { get; } = instance;

    /// <summary>
    /// 模块实现类型
    /// </summary>
    public Type ModuleType { get; } = descriptor.ModuleType;

    /// <summary>
    /// 模块类型全名
    /// </summary>
    public string ModuleTypeName { get; } = descriptor.ModuleTypeName;

    /// <summary>
    /// 插件标识
    /// </summary>
    public string? PluginId { get; } = descriptor.PluginId;
}
