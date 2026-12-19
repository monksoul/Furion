// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Sandbox.Models;

/// <summary>
/// 模块装配步骤行
/// </summary>
/// <param name="Index">装配序号，从一开始算</param>
/// <param name="ModuleTypeName">模块类型全名</param>
/// <param name="AssemblyName">模块所在程序集简单名</param>
/// <param name="PluginId">插件标识，宿主与平台模块为空</param>
/// <param name="Source">来源小写标识</param>
/// <param name="AfterTypeNames">排在其后的模块类型全名</param>
/// <param name="BeforeTypeNames">排在其前的模块类型全名</param>
public sealed record FurionSandboxModuleStepRow(
    int Index,
    string ModuleTypeName,
    string AssemblyName,
    string? PluginId,
    string Source,
    IReadOnlyList<string> AfterTypeNames,
    IReadOnlyList<string> BeforeTypeNames);

/// <summary>
/// 服务注册记录行
/// </summary>
/// <param name="ServiceTypeName">服务类型全名</param>
/// <param name="ServiceAssemblyName">服务类型所在程序集简单名</param>
/// <param name="ImplementationTypeName">生效实现类型全名，工厂与实例注册为空</param>
/// <param name="Lifetime">生命周期小写标识</param>
/// <param name="Source">来源小写标识</param>
/// <param name="Count">被注册次数</param>
public sealed record FurionSandboxServiceRegistrationRow(
    string ServiceTypeName,
    string ServiceAssemblyName,
    string? ImplementationTypeName,
    string Lifetime,
    string Source,
    int Count);

/// <summary>
/// 模块装配快照响应
/// </summary>
/// <param name="Modules">实际装配顺序</param>
/// <param name="Services">全部服务注册记录</param>
public sealed record FurionSandboxCompositionRow(
    IReadOnlyList<FurionSandboxModuleStepRow> Modules,
    IReadOnlyList<FurionSandboxServiceRegistrationRow> Services);
