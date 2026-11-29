// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Modules;

/// <summary>
/// 模块装配结果的只读视图
/// </summary>
/// <param name="assembly">模块装配对象</param>
internal sealed class FurionModuleSnapshot(FurionModuleComposition assembly) : IFurionModuleSnapshot
{
    /// <summary>
    /// 服务注册记录缓存
    /// </summary>
    private IReadOnlyList<FurionServiceRegistration>? _services;

    /// <summary>
    /// 获取装配顺序
    /// </summary>
    /// <returns>实际装配顺序</returns>
    public IReadOnlyList<FurionModuleStep> GetModules() => assembly.Plan.Steps.ToArray();

    /// <summary>
    /// 获取服务注册记录
    /// </summary>
    /// <returns>服务注册记录</returns>
    public IReadOnlyList<FurionServiceRegistration> GetServices() => _services ??= FurionServiceLedger.Project(assembly.Services, assembly.Ranges);
}
