// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Modules;

/// <summary>
/// 一条模块发现信息
/// </summary>
/// <remarks>
/// 装配完成后由装配计划释放。
/// </remarks>
internal sealed class FurionModuleDescriptor
{
    /// <summary>
    /// 初始化模块描述符
    /// </summary>
    /// <param name="moduleType">模块实现类型</param>
    /// <param name="pluginId">插件标识，宿主与平台模块为空</param>
    /// <param name="source">来源</param>
    /// <param name="declaration">模块声明特性，未贴时为空</param>
    public FurionModuleDescriptor(Type moduleType, string? pluginId, FurionModuleSource source, FurionModuleAttribute? declaration)
    {
        ModuleType = moduleType;
        PluginId = pluginId;
        Source = source;
        After = declaration?.After ?? [];
        Before = declaration?.Before ?? [];
        ModuleTypeName = moduleType.FullName!;
        AssemblyName = moduleType.Assembly.GetName().Name!;
        AfterTypeNames = ProjectTypeNames(After);
        BeforeTypeNames = ProjectTypeNames(Before);
    }

    /// <summary>
    /// 模块实现类型
    /// </summary>
    public Type ModuleType { get; }

    /// <summary>
    /// 插件标识
    /// </summary>
    public string? PluginId { get; }

    /// <summary>
    /// 来源
    /// </summary>
    public FurionModuleSource Source { get; }

    /// <summary>
    /// 声明的后置依赖类型
    /// </summary>
    public Type[] After { get; }

    /// <summary>
    /// 声明的前置依赖类型
    /// </summary>
    public Type[] Before { get; }

    /// <summary>
    /// 模块类型全名
    /// </summary>
    public string ModuleTypeName { get; }

    /// <summary>
    /// 模块所在程序集简单名
    /// </summary>
    public string AssemblyName { get; }

    /// <summary>
    /// 后置依赖类型全名清单
    /// </summary>
    public IReadOnlyList<string> AfterTypeNames { get; }

    /// <summary>
    /// 前置依赖类型全名清单
    /// </summary>
    public IReadOnlyList<string> BeforeTypeNames { get; }

    /// <summary>
    /// 把类型数组转成全名清单
    /// </summary>
    /// <param name="types">类型清单</param>
    /// <returns>类型全名清单</returns>
    private static IReadOnlyList<string> ProjectTypeNames(Type[] types)
    {
        if (types.Length == 0)
        {
            return [];
        }

        var names = new string[types.Length];
        for (var index = 0; index < types.Length; index++)
        {
            names[index] = types[index].FullName!;
        }

        return names;
    }
}
