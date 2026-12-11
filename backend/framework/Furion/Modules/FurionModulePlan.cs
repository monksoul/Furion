// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Modules;

/// <summary>
/// 排好序的模块装配计划
/// </summary>
/// <param name="steps">装配步骤</param>
/// <param name="descriptors">装配顺序上的模块描述符</param>
internal sealed class FurionModulePlan(IReadOnlyList<FurionModuleStep> steps, IReadOnlyList<FurionModuleDescriptor> descriptors)
{
    /// <summary>
    /// 模块执行项清单，释放时清空
    /// </summary>
    private readonly List<FurionModuleExecution> _executors = [];

    /// <summary>
    /// 装配步骤
    /// </summary>
    public IReadOnlyList<FurionModuleStep> Steps { get; } = steps;

    /// <summary>
    /// 装配顺序上的模块描述符
    /// </summary>
    public IReadOnlyList<FurionModuleDescriptor> Descriptors { get; private set; } = descriptors;

    /// <summary>
    /// 模块执行项
    /// </summary>
    public IReadOnlyList<FurionModuleExecution> Executors => _executors;

    /// <summary>
    /// 追加模块执行项
    /// </summary>
    /// <param name="executor">模块执行项</param>
    public void AddExecutor(FurionModuleExecution executor) => _executors.Add(executor);

    /// <summary>
    /// 释放模块实例与模块类型引用
    /// </summary>
    /// <remarks>
    /// 实现 <see cref="IDisposable" /> 的模块实例在释放时一并释放。
    /// 释放后执行项与描述符清空，装配步骤保留。
    /// </remarks>
    public void Release()
    {
        foreach (var executor in _executors)
        {
            if (executor.Instance is IDisposable disposable)
            {
                disposable.Dispose();
            }
        }

        _executors.Clear();
        Descriptors = [];
    }
}
