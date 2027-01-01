// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.Caching;
using Furion.Plugins.Runtime;
using System.Runtime.Loader;
using System.Runtime.Versioning;

namespace Furion.Tests;

/// <summary>
/// 缓存驱逐规则表的测试
/// </summary>
/// <remarks>
/// 规则表是反射清理的唯一准入口。
/// 没有规则的锚点不许上线，版本区间外与目标缺失必须自动停用。
/// 配置里关闭的规则必须被跳过且不计为失败。
/// </remarks>
public sealed class FurionCacheEvictionRulesTests
{
    /// <summary>
    /// 验证规则表覆盖全部锚点且版本区间有效
    /// </summary>
    [Test]
    public async Task Rules_CoverEveryAnchorImplementation()
    {
        var anchorTypes = typeof(FurionCacheEvictionRules).Assembly
            .GetTypes()
            .Where(static type => type is { IsAbstract: false, IsInterface: false } && typeof(IFurionCacheAnchor).IsAssignableFrom(type))
            .ToHashSet();

        var ruleAnchorTypes = FurionCacheEvictionRules.All.Select(static rule => rule.AnchorType).ToHashSet();

        await Assert.That(FurionCacheEvictionRules.All).IsNotEmpty();
        await Assert.That(anchorTypes.SetEquals(ruleAnchorTypes)).IsTrue().Because($"Anchor types without a rule: {string.Join(", ", anchorTypes.Except(ruleAnchorTypes).Select(static type => type.Name))}. Rule types without an anchor: {string.Join(", ", ruleAnchorTypes.Except(anchorTypes).Select(static type => type.Name))}.");
        await Assert.That(FurionCacheEvictionRules.All.Select(static rule => rule.Name).Distinct(StringComparer.Ordinal)).Count().IsEqualTo(FurionCacheEvictionRules.All.Count);
        foreach (var rule in FurionCacheEvictionRules.All)
        {
            await Assert.That(rule.MinimumVersion < rule.MaximumVersion).IsTrue().Because($"Rule '{rule.Name}' has an inverted version range.");
        }
    }

    /// <summary>
    /// 验证版本低于区间下限时全部规则停用并给出原因
    /// </summary>
    [Test]
    public async Task RuleOutsideRuntimeRange_IsDisabledWithReason()
    {
        var statuses = FurionCacheEvictionRules.Evaluate(new Version(9, 0), static _ => true, []);

        await Assert.That(statuses).Count().IsEqualTo(FurionCacheEvictionRules.All.Count);
        foreach (var status in statuses)
        {
            await Assert.That(status.Enabled).IsFalse();
            await Assert.That(status.Reason).IsEqualTo(FurionCacheEvictionRules.RuntimeOutOfRangeReason);
        }
    }

    /// <summary>
    /// 验证目标类型解析不到时规则停用并带上缺失目标名
    /// </summary>
    [Test]
    public async Task RuleWithMissingTarget_IsDisabledWithReason()
    {
        var missing = FurionCacheAnchorTargets.ActivatorUtilities;
        var statuses = FurionCacheEvictionRules.Evaluate(new Version(11, 0), target => target != missing, []);

        var activatorRule = (await Assert.That(statuses).HasSingleItem(static status => status.Name == FurionCacheEvictionRules.ActivatorUtilities))!;
        await Assert.That(activatorRule.Enabled).IsFalse();
        await Assert.That(activatorRule.Reason).IsEqualTo(FurionCacheEvictionRules.TargetMissingReason + ":" + missing);

        var jsonRule = (await Assert.That(statuses).HasSingleItem(static status => status.Name == FurionCacheEvictionRules.Json))!;
        await Assert.That(jsonRule.Enabled).IsTrue();
        await Assert.That(jsonRule.Reason).IsEqualTo(FurionCacheEvictionRules.AppliedReason);
    }

    /// <summary>
    /// 验证可选目标缺失时规则保持启用
    /// </summary>
    [Test]
    public async Task RuleWithMissingOptionalTarget_StaysEnabled()
    {
        var optional = FurionCacheAnchorTargets.MvcOptions;
        var statuses = FurionCacheEvictionRules.Evaluate(new Version(11, 0), target => target != optional, []);

        var jsonRule = (await Assert.That(statuses).HasSingleItem(static status => status.Name == FurionCacheEvictionRules.Json))!;
        await Assert.That(jsonRule.Enabled).IsTrue();
        await Assert.That(jsonRule.Reason).IsEqualTo(FurionCacheEvictionRules.AppliedReason);
    }

    /// <summary>
    /// 验证规则表不含运行时 BCL 缓存规则
    /// </summary>
    [Test]
    public async Task RuntimeRule_IsRemovedFromRuleTable()
    {
        await Assert.That(FurionCacheEvictionRules.All).DoesNotContain(static rule => string.Equals(rule.Name, "runtime", StringComparison.Ordinal));
        await Assert.That(FurionCacheEvictionRules.All).DoesNotContain(static rule => string.Equals(rule.AnchorType.Name, "FurionRuntimeCacheAnchor", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证配置关闭的规则被跳过且不计为失败
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DisabledRule_IsSkippedAndNotCountedAsFailure(CancellationToken cancellationToken)
    {
        var assembly = typeof(FurionCacheEvictionRulesTests).Assembly;
        await Assert.That(AssemblyLoadContext.GetLoadContext(assembly)).IsNotNull();
        using var services = new ServiceCollection()
            .AddSingleton<IFurionCacheAnchor, FurionJsonCacheAnchor>()
            .BuildServiceProvider();
        var options = new FurionCacheEvictionOptions { DisabledRules = [FurionCacheEvictionRules.Json] };

        var result = await FurionCacheAnchorReleaser.EvictAllAsync(
            services,
            assembly,
            "rule-switch-probe",
            NullLogger.Instance,
            TimeProvider.System,
            TimeSpan.FromSeconds(5),
            options,
            cancellationToken);

        await Assert.That(result.SkippedAnchors).IsEqualTo(1);
        await Assert.That(result.FailedAnchors).IsEqualTo(0);
        await Assert.That(result.HasSkipped).IsTrue();
        await Assert.That(result.HasFailures).IsFalse();
    }

    /// <summary>
    /// 验证属性助手缓存由 MVC 规则覆盖
    /// </summary>
    [Test]
    public async Task PropertyHelperTarget_IsCoveredByMvcRule()
    {
        var mvcRule = (await Assert.That(FurionCacheEvictionRules.All).HasSingleItem(static rule => rule.Name == FurionCacheEvictionRules.Mvc))!;

        await Assert.That(mvcRule.Targets).Contains(FurionCacheAnchorTargets.PropertyHelper);
    }

    /// <summary>
    /// 验证 EF 规则在目标类型未装载时仍启用
    /// </summary>
    /// <remarks>
    /// EF Core 未装载时必须保持启用并由锚点自行判断。
    /// 停用会误报 <c>target_missing</c> 并声称插件需要重启。
    /// </remarks>
    [Test]
    public async Task Evaluate_EntityFrameworkRule_StaysEnabledWithoutTarget()
    {
        var statuses = FurionCacheEvictionRules.Evaluate(
            Environment.Version,
            static _ => false,
            []);

        var status = (await Assert.That(statuses).HasSingleItem(static entry => entry.Name == FurionCacheEvictionRules.EntityFramework))!;
        await Assert.That(status.Enabled).IsTrue();
        await Assert.That(status.Reason).IsEqualTo(FurionCacheEvictionRules.AppliedReason);
    }

    /// <summary>
    /// 验证运行时越界只在启动期告警一次
    /// </summary>
    /// <remarks>
    /// 启动期校验两次只落一条告警，连续两次卸载也不再写越界告警。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Rules_RuntimeOutsideRange_IsLoudOnceNotPerUninstall(CancellationToken cancellationToken)
    {
        var range = FurionCacheEvictionRules.RuntimeRange;
        await AssertRangeFollowsBuildTargetAsync(range);

        var startupLogger = new RecordingLogger();
        var startupAudit = new FurionCacheEvictionRuntimeAudit(range.MaximumVersion);
        await Assert.That(startupAudit.IsOutOfRange).IsTrue();
        await Assert.That(startupAudit.ReportOutOfRangeOnce(startupLogger)).IsTrue();
        await Assert.That(startupAudit.ReportOutOfRangeOnce(startupLogger)).IsFalse();
        await Assert.That(RuntimeRangeWarnings(startupLogger)).Count().IsEqualTo(1);

        var uninstallLogger = new RecordingLogger();
        var uninstallAudit = new FurionCacheEvictionRuntimeAudit(range.MaximumVersion);
        var assembly = typeof(FurionCacheEvictionRulesTests).Assembly;
        using var services = new ServiceCollection()
            .AddSingleton(uninstallAudit)
            .AddSingleton<IFurionCacheAnchor, FurionJsonCacheAnchor>()
            .BuildServiceProvider();
        for (var round = 0; round < 2; round++)
        {
            await FurionCacheAnchorReleaser.EvictAllAsync(
                services,
                assembly,
                "runtime-range-probe",
                uninstallLogger,
                TimeProvider.System,
                TimeSpan.FromSeconds(5),
                new FurionCacheEvictionOptions(),
                cancellationToken);
        }

        var warnings = RuntimeRangeWarnings(uninstallLogger);
        await Assert.That(warnings).Count().IsEqualTo(1);
        await Assert.That(warnings[0]).Contains(range.ToString());
        await Assert.That(warnings[0]).Contains(uninstallAudit.RuntimeVersion.ToString());
        await Assert.That(uninstallAudit.HasReportedOutOfRange).IsTrue();

        var inRangeLogger = new RecordingLogger();
        var inRangeAudit = new FurionCacheEvictionRuntimeAudit(range.MinimumVersion);
        await Assert.That(inRangeAudit.IsOutOfRange).IsFalse();
        await Assert.That(inRangeAudit.ReportOutOfRangeOnce(inRangeLogger)).IsFalse();
        await Assert.That(inRangeAudit.HasReportedOutOfRange).IsFalse();
        await Assert.That(RuntimeRangeWarnings(inRangeLogger)).Count().IsEqualTo(0);
    }

    /// <summary>
    /// 验证规则表区间与构建目标框架标注一致
    /// </summary>
    /// <param name="range">规则表运行时区间</param>
    private static async Task AssertRangeFollowsBuildTargetAsync(FurionCacheEvictionRuntimeRange range)
    {
        const string versionMarker = "Version=v";
        var frameworkName = typeof(FurionCacheEvictionRules).Assembly.GetCustomAttribute<TargetFrameworkAttribute>()!.FrameworkName!;
        var target = Version.Parse(frameworkName[(frameworkName.IndexOf(versionMarker, StringComparison.Ordinal) + versionMarker.Length)..]);
        await Assert.That(range.MinimumVersion).IsEqualTo(new Version(target.Major, target.Minor));
        await Assert.That(range.MaximumVersion).IsEqualTo(new Version(target.Major + 1, target.Minor));
        await Assert.That(range.ToString()).Contains("[" + range.MinimumVersion + "," + range.MaximumVersion + ")");
    }

    /// <summary>
    /// 筛出运行时区间越界的告警正文
    /// </summary>
    /// <param name="logger">日志收集器</param>
    /// <returns>匹配的告警正文</returns>
    private static List<string> RuntimeRangeWarnings(RecordingLogger logger)
    {
        return [.. logger.Entries
            .Where(static entry => entry.Level == LogLevel.Warning && entry.Message.Contains(FurionCacheEvictionRules.RuntimeOutOfRangeReason, StringComparison.Ordinal))
            .Select(static entry => entry.Message)];
    }

    /// <summary>
    /// 收集日志级别与正文的记录器
    /// </summary>
    private sealed class RecordingLogger : ILogger
    {
        /// <summary>
        /// 已记录的日志条目
        /// </summary>
        public List<(LogLevel Level, string Message)> Entries { get; } = [];

        /// <inheritdoc />
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        /// <inheritdoc />
        public bool IsEnabled(LogLevel logLevel) => true;

        /// <inheritdoc />
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (Entries)
            {
                Entries.Add((logLevel, formatter(state, exception)));
            }
        }
    }
}
