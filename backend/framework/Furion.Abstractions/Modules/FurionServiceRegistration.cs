// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Modules;

/// <summary>
/// 服务注册记录条目
/// </summary>
/// <param name="ServiceTypeName">服务类型全名</param>
/// <param name="ImplementationTypeName">生效实现类型全名，工厂注册与实例注册为空</param>
/// <param name="Lifetime">生命周期</param>
/// <param name="Source">来源</param>
/// <param name="Count">被注册次数</param>
/// <param name="ServiceAssemblyName">服务类型所在程序集简单名</param>
public sealed record FurionServiceRegistration(
    string ServiceTypeName,
    string? ImplementationTypeName,
    ServiceLifetime Lifetime,
    FurionModuleSource Source,
    int Count,
    string ServiceAssemblyName = "");
