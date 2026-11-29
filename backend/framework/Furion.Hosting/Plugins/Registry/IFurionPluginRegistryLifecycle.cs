// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Registry;

/// <summary>
/// 注册中心生命周期
/// </summary>
/// <remarks>
/// 大脑指框架运行时本身。
/// 大脑内部入口，插件不要使用。
/// 公开面只暴露 <see cref="IFurionPluginLifecycleOperations.InitializeAsync"/>。
/// </remarks>
internal interface IFurionPluginRegistryLifecycle
{
    /// <summary>
    /// 初始化注册中心
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    Task InitializeAsync(CancellationToken cancellationToken);

    /// <summary>
    /// 启动时激活已启用插件
    /// </summary>
    /// <remarks>
    /// 启动时重试失败的插件一次，仍失败保持失败状态。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="OperationCanceledException">操作被取消时抛出</exception>
    Task ActivatePendingAsync(CancellationToken cancellationToken);

    /// <summary>
    /// 清扫待清理插件目录
    /// </summary>
    /// <remarks>
    /// 删除失败按次数重试，超过上限后放弃，残留需手工删除。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="IOException">启动清扫无法枚举插件目录时抛出</exception>
    /// <exception cref="UnauthorizedAccessException">启动清扫无法访问插件目录时抛出</exception>
    /// <exception cref="OperationCanceledException">操作被取消时抛出</exception>
    Task SweepPendingCleanupAsync(CancellationToken cancellationToken);

    /// <summary>
    /// 停用全部已激活插件
    /// </summary>
    /// <remarks>
    /// 单个插件停用失败不中断，其余插件照常停用，全部结束后抛出首个失败。
    /// 进程型插件停用失败只记日志，不向上抛出。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="OperationCanceledException">操作被取消时抛出</exception>
    Task ShutdownAsync(CancellationToken cancellationToken);
}
