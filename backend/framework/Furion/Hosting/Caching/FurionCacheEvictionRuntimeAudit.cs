// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Hosting.Caching;

/// <summary>
/// 缓存驱逐规则的运行时区间审计器
/// </summary>
/// <remarks>
/// 越界时汇总告警一次。
/// 越界只停用规则，不阻断启动与卸载，对应插件程序集可能留到进程重启。
/// </remarks>
internal sealed class FurionCacheEvictionRuntimeAudit
{
    /// <summary>
    /// 越界汇总告警的消息模板
    /// </summary>
    /// <remarks>
    /// 日志消息含 <c>runtime_out_of_range</c> 标记，可按原因检索。
    /// </remarks>
    public const string OutOfRangeWarning = "Cache eviction rules are disabled (runtime_out_of_range): the host runs on .NET {RuntimeVersion}, but the rules were built for the {Range} runtime range. Plugin assemblies may stay referenced until the process restarts. RuleSetVersion={RuleSetVersion}. This warning is reported once per process.";

    /// <summary>
    /// 已告警标记，非零表示本进程已经告警过
    /// </summary>
    private int _reported;

    /// <summary>
    /// 初始化运行时区间审计器
    /// </summary>
    /// <param name="runtimeVersion">参与校验的运行时版本，默认空时取当前进程运行时版本</param>
    public FurionCacheEvictionRuntimeAudit(Version? runtimeVersion = null)
    {
        RuntimeVersion = runtimeVersion ?? Environment.Version;
    }

    /// <summary>
    /// 启动与卸载共用的进程级默认审计器
    /// </summary>
    public static FurionCacheEvictionRuntimeAudit Default { get; } = new();

    /// <summary>
    /// 参与校验的运行时版本
    /// </summary>
    public Version RuntimeVersion { get; }

    /// <summary>
    /// 规则表经构建目标验证的运行时区间
    /// </summary>
    public FurionCacheEvictionRuntimeRange Range => FurionCacheEvictionRules.RuntimeRange;

    /// <summary>
    /// 运行时是否落在规则表验证区间之外
    /// </summary>
    public bool IsOutOfRange => !Range.Contains(RuntimeVersion);

    /// <summary>
    /// 是否已经发出过越界汇总告警
    /// </summary>
    public bool HasReportedOutOfRange => Volatile.Read(ref _reported) != 0;

    /// <summary>
    /// 越界时汇总告警一次
    /// </summary>
    /// <remarks>
    /// 并发调用最多告警一次。
    /// 区间内返回假，不留下已告警标记。
    /// </remarks>
    /// <param name="logger">日志记录器</param>
    /// <returns>本次调用是否发出了告警</returns>
    /// <exception cref="ArgumentNullException">日志记录器为空时抛出</exception>
    public bool ReportOutOfRangeOnce(ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(logger);
        if (!IsOutOfRange || Interlocked.Exchange(ref _reported, 1) != 0)
        {
            return false;
        }

        logger.LogWarning(
            OutOfRangeWarning,
            RuntimeVersion,
            Range,
            FurionCacheEvictionRules.RuleSetVersion);
        return true;
    }
}
