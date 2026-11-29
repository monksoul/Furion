// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Furion.Health;

/// <summary>
/// 健康检查实例的归属裁决
/// </summary>
/// <remarks>
/// 构造线程与激活超时侧竞争实例归属，只有一方释放实例。
/// 构造线程取得归属时由超时侧释放，否则构造线程自行释放。
/// 线程安全。
/// </remarks>
internal sealed class FurionHealthCheckAdmission
{
    /// <summary>
    /// 构造中，初始状态
    /// </summary>
    private const int Constructing = 0;

    /// <summary>
    /// 归属已判定给构造结果
    /// </summary>
    private const int AdmittedState = 1;

    /// <summary>
    /// 归属已判定为超时侧撤销
    /// </summary>
    private const int Abandoned = 2;

    /// <summary>
    /// 当前裁决状态
    /// </summary>
    private int _state;

    /// <summary>
    /// 构造出的检查项实例
    /// </summary>
    private IHealthCheck? _check;

    /// <summary>
    /// 构造线程登记实例并尝试取得归属
    /// </summary>
    /// <param name="check">构造出的检查项实例</param>
    /// <returns>取得归属返回真，超时侧已撤销时返回假</returns>
    /// <exception cref="ArgumentNullException">检查项为空时抛出</exception>
    public bool TryAdmit(IHealthCheck check)
    {
        ArgumentNullException.ThrowIfNull(check);
        Volatile.Write(ref _check, check);
        return Interlocked.CompareExchange(ref _state, AdmittedState, Constructing) == Constructing;
    }

    /// <summary>
    /// 超时侧撤销归属
    /// </summary>
    /// <returns>构造线程已取得归属时返回实例，否则为空</returns>
    public IHealthCheck? TryAbandon()
    {
        return Interlocked.Exchange(ref _state, Abandoned) == AdmittedState ? Volatile.Read(ref _check) : null;
    }

    /// <summary>
    /// 已取得归属的检查项实例
    /// </summary>
    /// <returns>归属已判定给构造结果时返回实例，否则为空</returns>
    public IHealthCheck? Admitted => Volatile.Read(ref _state) == AdmittedState ? Volatile.Read(ref _check) : null;
}
