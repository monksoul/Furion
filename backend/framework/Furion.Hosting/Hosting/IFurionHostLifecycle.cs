// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Hosting;

/// <summary>
/// 宿主受管生命周期契约
/// </summary>
/// <remarks>
/// 普通插件解析不到本契约，只有宿主与管理控制台槽位插件能调用。
/// 新实例写出准备信号前失败时旧实例继续服务，写出准备信号后失败需外部重新启动。
/// 优雅停机不用本契约，用原生 <c>IHostApplicationLifetime.StopApplication</c> 即可。
/// </remarks>
public interface IFurionHostLifecycle
{
    /// <summary>
    /// 受管重启宿主
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>重启结果</returns>
    /// <exception cref="OperationCanceledException">启动或等待准备信号期间取消时抛出</exception>
    Task<FurionRestartResult> RestartAsync(CancellationToken cancellationToken = default);
}
