// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Modules;

/// <summary>
/// 模块装配步骤
/// </summary>
/// <param name="Index">装配序号，从一开始算</param>
/// <param name="ModuleTypeName">模块类型全名</param>
/// <param name="AssemblyName">模块所在程序集简单名</param>
/// <param name="PluginId">插件标识，宿主与平台模块为空</param>
/// <param name="Source">来源</param>
/// <param name="AfterTypeNames">本模块必须排在这些模块之后的模块类型全名</param>
/// <param name="BeforeTypeNames">本模块必须排在这些模块之前的模块类型全名</param>
public sealed record FurionModuleStep(
    int Index,
    string ModuleTypeName,
    string AssemblyName,
    string? PluginId,
    FurionModuleSource Source,
    IReadOnlyList<string> AfterTypeNames,
    IReadOnlyList<string> BeforeTypeNames);
