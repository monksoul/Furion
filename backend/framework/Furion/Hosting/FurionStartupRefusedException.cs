// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Hosting;

/// <summary>
/// 生产安全检查不通过导致的启动拒绝
/// </summary>
/// <remarks>
/// 宿主启动时抛出并中止启动。
/// 错误码为 <see cref="Code" />。
/// </remarks>
internal sealed class FurionStartupRefusedException : InvalidOperationException
{
    /// <summary>
    /// 错误码
    /// </summary>
    public const string Code = "brain.startup_refused_unsafe_defaults";

    /// <summary>
    /// 初始化启动拒绝异常
    /// </summary>
    /// <param name="reason">拒绝原因</param>
    /// <exception cref="ArgumentNullException">未给出拒绝原因时抛出</exception>
    public FurionStartupRefusedException(string reason)
        : base($"Furion refused to start because the host configuration is unsafe for this environment: {reason}. Set Furion:Security:AllowEphemeralKeys to true only if you accept that protected values and external login state will not survive a restart, or configure a writable key ring directory.")
    {
        ArgumentNullException.ThrowIfNull(reason);
        Reason = reason;
    }

    /// <summary>
    /// 初始化带处置建议的启动拒绝异常
    /// </summary>
    /// <param name="reason">拒绝原因</param>
    /// <param name="remedy">处置建议</param>
    /// <exception cref="ArgumentNullException">原因或处置建议为空时抛出</exception>
    public FurionStartupRefusedException(string reason, string remedy)
        : base($"Furion refused to start because the host configuration is unsafe: {reason}. {remedy}")
    {
        ArgumentNullException.ThrowIfNull(reason);
        ArgumentNullException.ThrowIfNull(remedy);
        Reason = reason;
    }

    /// <summary>
    /// 拒绝原因
    /// </summary>
    public string Reason { get; }
}
