// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Hosting;

/// <summary>
/// 宿主受管生命周期契约
/// </summary>
/// <remarks>
/// 普通插件解析不到本契约，只有宿主与管理控制台槽位插件能调用。
/// 准备前失败旧实例继续服务，准备后失败不可回滚且旧实例仍会停止。
/// 就绪超时后新进程保留并等待端口释放。
/// </remarks>
public interface IFurionHostLifecycle
{
    /// <summary>
    /// 受管重启宿主
    /// </summary>
    /// <remarks>
    /// 优雅停机用原生 <see cref="Microsoft.Extensions.Hosting.IHostApplicationLifetime" />。
    /// 交接提交后的失败通过返回结果表达，不抛出。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>重启结果</returns>
    /// <exception cref="OperationCanceledException">发布重启事件或交接提交前的启动、准备等待取消时抛出</exception>
    Task<FurionRestartResult> RestartAsync(CancellationToken cancellationToken = default);
}
