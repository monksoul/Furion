// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Dependency;
using Furion.Plugins.Registry;
using System.Globalization;

namespace Furion.Tests;

/// <summary>
/// 验证插件依赖解析器的单元测试
/// </summary>
/// <remarks>
/// 覆盖安装规划、卸载规划和依赖排序三组行为。
/// 依赖缺失、版本不符、自依赖与循环依赖都要求抛出依赖异常。
/// </remarks>
public sealed class FurionPluginDependencyResolverTests
{
    /// <summary>
    /// 构建插件记录
    /// </summary>
    /// <param name="id">插件标识</param>
    /// <param name="dependencies">依赖声明</param>
    /// <param name="state">运行状态</param>
    /// <param name="installedAt">安装时间，空表示当前时间</param>
    /// <returns>插件记录</returns>
    private static FurionPluginRecord Record(string id, string[]? dependencies = null, FurionPluginState state = FurionPluginState.Enabled, DateTimeOffset? installedAt = null) => new()
    {
        PluginId = id,
        Manifest = TestHelpers.Manifest(id, dependencies: dependencies),
        State = state,
        InstallPath = "path",
        InstalledAt = installedAt ?? DateTimeOffset.UtcNow
    };

    /// <summary>
    /// 验证空清单与查找器抛出参数空异常
    /// </summary>
    [Test]
    public async Task PlanInstall_NullArguments_ThrowsArgumentNullException()
    {
        var exception = (await Assert.That(() => FurionPluginDependencyResolver.PlanInstall(null!, _ => null)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("manifest");
        var exception2 = (await Assert.That(() => FurionPluginDependencyResolver.PlanInstall(TestHelpers.Manifest("a"), null!)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception2.ParamName).IsEqualTo("find");
    }

    /// <summary>
    /// 验证依赖链超过深度上限时按冻结码失败
    /// </summary>
    /// <remarks>
    /// 深度上限按参数传入，用六层短链验证判定，不构造超长拓扑。
    /// </remarks>
    [Test]
    public async Task PlanInstall_ChainDeeperThanLimit_ThrowsFrozenCode()
    {
        var records = new Dictionary<string, FurionPluginRecord>(StringComparer.Ordinal);
        for (var index = 0; index < 8; index++)
        {
            var id = "chain-" + index.ToString(CultureInfo.InvariantCulture);
            records[id] = Record(id, index == 7 ? null : ["chain-" + (index + 1).ToString(CultureInfo.InvariantCulture)]);
        }

        var error = (await Assert.That(() => FurionPluginDependencyResolver.PlanInstall(TestHelpers.Manifest("chain-0", dependencies: ["chain-1"]), id => records.GetValueOrDefault(id), maxDepth: 3)).ThrowsExactly<FurionPluginDependencyException>())!;

        await Assert.That(error.Code).IsEqualTo("plugin.dependency.depth_exceeded");
    }

    /// <summary>
    /// 验证无依赖时顺序只含自身
    /// </summary>
    [Test]
    public async Task PlanInstall_NoDependencies_OrderContainsSelfOnly()
    {
        var plan = FurionPluginDependencyResolver.PlanInstall(TestHelpers.Manifest("a"), _ => null);

        await Assert.That(plan.Missing).IsEmpty();
        await Assert.That(plan.ToEnable).IsEmpty();
        await Assert.That(plan.Order).IsEquivalentTo(["a"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证依赖已安装时依赖在前
    /// </summary>
    [Test]
    public async Task PlanInstall_InstalledDependency_OrdersDependencyFirst()
    {
        var records = new Dictionary<string, FurionPluginRecord> { ["b"] = Record("b") };

        var plan = FurionPluginDependencyResolver.PlanInstall(TestHelpers.Manifest("a", ["b"]), id => records.GetValueOrDefault(id));

        await Assert.That(plan.Order).IsEquivalentTo(["b", "a"], CollectionOrdering.Matching);
        await Assert.That(plan.ToEnable).IsEmpty();
    }

    /// <summary>
    /// 验证缺失依赖被收集
    /// </summary>
    [Test]
    public async Task PlanInstall_MissingDependency_CollectsMissing()
    {
        var plan = FurionPluginDependencyResolver.PlanInstall(TestHelpers.Manifest("a", ["b>=1.0.0"]), _ => null);

        await Assert.That(plan.Missing).HasSingleItem();
        await Assert.That(plan.Missing[0].Id).IsEqualTo("b");
        await Assert.That(plan.Order).IsEquivalentTo(["a"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证重复声明同一缺失依赖只收集一次
    /// </summary>
    [Test]
    public async Task PlanInstall_DuplicateMissingDependency_CollectsOnce()
    {
        var plan = FurionPluginDependencyResolver.PlanInstall(TestHelpers.Manifest("a", ["b", "b>=1.0.0"]), _ => null);

        await Assert.That(plan.Missing).HasSingleItem();
    }

    /// <summary>
    /// 验证大脑依赖被跳过
    /// </summary>
    [Test]
    public async Task PlanInstall_BrainDependency_IsSatisfied()
    {
        var plan = FurionPluginDependencyResolver.PlanInstall(TestHelpers.Manifest("a", [FurionDefaults.BrainId]), _ => null);

        await Assert.That(plan.Missing).IsEmpty();
        await Assert.That(plan.Order).IsEquivalentTo(["a"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证依赖自身被拒绝
    /// </summary>
    [Test]
    public async Task PlanInstall_SelfDependency_ThrowsSelf()
    {
        var exception = (await Assert.That(() => FurionPluginDependencyResolver.PlanInstall(TestHelpers.Manifest("a", ["a"]), _ => null)).ThrowsExactly<FurionPluginDependencyException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.dependency.self");
    }

    /// <summary>
    /// 验证版本不满足被拒绝
    /// </summary>
    [Test]
    public async Task PlanInstall_VersionMismatch_ThrowsVersionMismatch()
    {
        var records = new Dictionary<string, FurionPluginRecord> { ["b"] = Record("b") };

        var exception = (await Assert.That(() => FurionPluginDependencyResolver.PlanInstall(TestHelpers.Manifest("a", ["b>=2.0.0"]), id => records.GetValueOrDefault(id))).ThrowsExactly<FurionPluginDependencyException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.dependency.version_mismatch");
    }

    /// <summary>
    /// 验证未启用状态的依赖进入待启用清单
    /// </summary>
    /// <param name="state">插件状态</param>
    [Test]
    [Arguments(FurionPluginState.Installed)]
    [Arguments(FurionPluginState.Disabled)]
    [Arguments(FurionPluginState.Failed)]
    public async Task PlanInstall_NotEnabledDependency_CollectsToEnable(FurionPluginState state)
    {
        var records = new Dictionary<string, FurionPluginRecord> { ["b"] = Record("b", state: state) };

        var plan = FurionPluginDependencyResolver.PlanInstall(TestHelpers.Manifest("a", ["b"]), id => records.GetValueOrDefault(id));

        await Assert.That(plan.ToEnable).IsEquivalentTo(["b"], CollectionOrdering.Matching);
        await Assert.That(plan.Order).IsEquivalentTo(["b", "a"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证传递依赖按拓扑排序
    /// </summary>
    [Test]
    public async Task PlanInstall_TransitiveDependencies_OrdersTopologically()
    {
        var records = new Dictionary<string, FurionPluginRecord>
        {
            ["b"] = Record("b", ["c"]),
            ["c"] = Record("c")
        };

        var plan = FurionPluginDependencyResolver.PlanInstall(TestHelpers.Manifest("a", ["b"]), id => records.GetValueOrDefault(id));

        await Assert.That(plan.Order).IsEquivalentTo(["c", "b", "a"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证已安装插件间循环依赖给出完整路径
    /// </summary>
    [Test]
    public async Task PlanInstall_CycleAmongInstalled_ThrowsCycleWithPath()
    {
        var records = new Dictionary<string, FurionPluginRecord>
        {
            ["b"] = Record("b", ["c"]),
            ["c"] = Record("c", ["b"])
        };

        var exception = (await Assert.That(() => FurionPluginDependencyResolver.PlanInstall(TestHelpers.Manifest("a", ["b"]), id => records.GetValueOrDefault(id))).ThrowsExactly<FurionPluginDependencyException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.dependency.cycle");
        await Assert.That(exception.Chain).Contains("b");
        await Assert.That(exception.Chain).Contains("c");
    }

    /// <summary>
    /// 验证卸载规划空参数抛出异常
    /// </summary>
    [Test]
    public async Task PlanUninstall_NullArguments_ThrowsExceptions()
    {
        var exception = (await Assert.That(() => FurionPluginDependencyResolver.PlanUninstall(" ", [], false)).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("pluginId");
        var exception2 = (await Assert.That(() => FurionPluginDependencyResolver.PlanUninstall("a", null!, false)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception2.ParamName).IsEqualTo("installed");
    }

    /// <summary>
    /// 验证无反向依赖时顺序只含自身
    /// </summary>
    [Test]
    public async Task PlanUninstall_NoDependents_OrderContainsSelfOnly()
    {
        var plan = FurionPluginDependencyResolver.PlanUninstall("b", [Record("b")], false);

        await Assert.That(plan.BlockedBy).IsEmpty();
        await Assert.That(plan.Order).IsEquivalentTo(["b"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证不级联且存在反向依赖者时被拒绝
    /// </summary>
    [Test]
    public async Task PlanUninstall_BlockedWithoutCascade_ThrowsBlockedBy()
    {
        var exception = (await Assert.That(() => FurionPluginDependencyResolver.PlanUninstall("b", [Record("a", ["b"]), Record("b")], false)).ThrowsExactly<FurionPluginDependencyException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.dependency.blocked_by");
        await Assert.That(exception.Chain).IsEquivalentTo(["a"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证级联卸载按反向拓扑排序
    /// </summary>
    [Test]
    public async Task PlanUninstall_WithCascade_OrdersDependentsFirst()
    {
        var plan = FurionPluginDependencyResolver.PlanUninstall("c", [Record("a", ["b"]), Record("b", ["c"]), Record("c")], true);

        await Assert.That(plan.Order).IsEquivalentTo(["a", "b", "c"], CollectionOrdering.Matching);
        await Assert.That(plan.BlockedBy).IsEquivalentTo(["b"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证反向依赖者查找空参数抛出异常
    /// </summary>
    [Test]
    public async Task FindDependents_NullArguments_ThrowsExceptions()
    {
        var exception = (await Assert.That(() => FurionPluginDependencyResolver.FindDependents(" ", [])).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("pluginId");
        var exception2 = (await Assert.That(() => FurionPluginDependencyResolver.FindDependents("a", null!)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception2.ParamName).IsEqualTo("installed");
    }

    /// <summary>
    /// 验证反向依赖者查找结果排序且排除自身
    /// </summary>
    [Test]
    public async Task FindDependents_ReturnsSortedDependents()
    {
        var dependents = FurionPluginDependencyResolver.FindDependents("b", [Record("c", ["b"]), Record("a", ["b"]), Record("b"), Record("d", ["a"])]);

        await Assert.That(dependents).IsEquivalentTo(["a", "c"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证拓扑排序空参数抛出参数空异常
    /// </summary>
    [Test]
    public async Task SortByDependencies_Null_ThrowsArgumentNullException()
    {
        var exception = (await Assert.That(() => FurionPluginDependencyResolver.SortByDependencies(null!)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("records");
    }

    /// <summary>
    /// 验证拓扑排序空集合返回空
    /// </summary>
    [Test]
    public async Task SortByDependencies_Empty_ReturnsEmpty() => await Assert.That(FurionPluginDependencyResolver.SortByDependencies([])).IsEmpty();

    /// <summary>
    /// 验证依赖链排序依赖在前
    /// </summary>
    [Test]
    public async Task SortByDependencies_Chain_OrdersDependenciesFirst()
    {
        var sorted = FurionPluginDependencyResolver.SortByDependencies([Record("a", ["b"]), Record("b", ["c"]), Record("c")]);

        await Assert.That(sorted.Select(record => record.PluginId)).IsEquivalentTo(["c", "b", "a"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证同级无依赖插件按安装时间排序
    /// </summary>
    [Test]
    public async Task SortByDependencies_IndependentPlugins_OrdersByInstallTime()
    {
        var time = DateTimeOffset.UtcNow;
        var first = Record("c", installedAt: time);
        var second = Record("a", installedAt: time.AddSeconds(1));
        var third = Record("b", installedAt: time.AddSeconds(2));
        var sorted = FurionPluginDependencyResolver.SortByDependencies([third, first, second]);

        await Assert.That(sorted.Select(record => record.PluginId)).IsEquivalentTo(["c", "a", "b"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证同安装时间按标识序数排序
    /// </summary>
    [Test]
    public async Task SortByDependencies_SameInstallTime_OrdersById()
    {
        var time = DateTimeOffset.UtcNow;
        var records = new[] { Record("c", installedAt: time), Record("a", installedAt: time), Record("b", installedAt: time) };

        var sorted = FurionPluginDependencyResolver.SortByDependencies(records);

        await Assert.That(sorted.Select(record => record.PluginId)).IsEquivalentTo(["a", "b", "c"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证依赖者就绪后不插队到先安装的并列项之前
    /// </summary>
    [Test]
    public async Task SortByDependencies_EdgeDependents_DoNotJumpAheadOfEarlierInstalledPeers()
    {
        var time = DateTimeOffset.UtcNow;
        var sqlite = Record("sqlite", installedAt: time);
        var audit = Record("audit", ["sqlite"], installedAt: time.AddSeconds(1));
        var consumer = Record("consumer", installedAt: time.AddSeconds(2));

        var sorted = FurionPluginDependencyResolver.SortByDependencies([consumer, audit, sqlite]);

        await Assert.That(sorted.Select(record => record.PluginId)).IsEquivalentTo(["sqlite", "audit", "consumer"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证缺失依赖与大脑依赖在排序时被跳过
    /// </summary>
    [Test]
    public async Task SortByDependencies_MissingAndBrainDependencies_AreSkipped()
    {
        var sorted = FurionPluginDependencyResolver.SortByDependencies([Record("a", [FurionDefaults.BrainId, "ghost"])]);

        await Assert.That(sorted.Select(record => record.PluginId)).IsEquivalentTo(["a"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证存在循环时给出环路路径
    /// </summary>
    [Test]
    public async Task SortByDependencies_Cycle_ThrowsCycleWithPath()
    {
        var exception = (await Assert.That(() => FurionPluginDependencyResolver.SortByDependencies([Record("a", ["b"]), Record("b", ["c"]), Record("c", ["a"])])).ThrowsExactly<FurionPluginDependencyException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.dependency.cycle");
        await Assert.That(exception.Chain[^1]).IsEqualTo(exception.Chain[0]);
        await Assert.That(exception.Chain.Distinct()).Count().IsEqualTo(3);
    }

    /// <summary>
    /// 验证尾部死路回溯后仍能找到环路且跳过已访问起点
    /// </summary>
    [Test]
    public async Task SortByDependencies_CycleWithTail_BacktracksAndFindsCycle()
    {
        var exception = (await Assert.That(() => FurionPluginDependencyResolver.SortByDependencies([
            Record("a", ["z1"]),
            Record("b", ["a"]),
            Record("z1", ["z2"]),
            Record("z2", ["z1"])
        ])).ThrowsExactly<FurionPluginDependencyException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.dependency.cycle");
        await Assert.That(exception.Chain).IsEquivalentTo(["z1", "z2", "z1"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证记录版本不可解析时按无版本处理并触发版本冲突
    /// </summary>
    [Test]
    public async Task PlanInstall_UnparsableInstalledVersion_TreatsAsUnsatisfied()
    {
        var record = new FurionPluginRecord
        {
            PluginId = "b",
            Manifest = TestHelpers.Manifest("b", version: "not-a-version"),
            State = FurionPluginState.Enabled,
            InstallPath = "p",
            InstalledAt = DateTimeOffset.UtcNow
        };
        var records = new Dictionary<string, FurionPluginRecord> { ["b"] = record };

        var exception = (await Assert.That(() => FurionPluginDependencyResolver.PlanInstall(TestHelpers.Manifest("a", ["b>=1.0.0"]), id => records.GetValueOrDefault(id))).ThrowsExactly<FurionPluginDependencyException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.dependency.version_mismatch");
    }

    /// <summary>
    /// 验证大脑依赖满足版本约束时通过
    /// </summary>
    [Test]
    public async Task PlanInstall_BrainDependencyWithinRange_IsSatisfied()
    {
        var brain = typeof(IFurionPlugin).Assembly.GetName().Version!;
        var spec = "furion>=" + brain.Major + "." + brain.Minor + "." + brain.Build + "<" + brain.Major + "." + (brain.Minor + 1) + ".0";

        var plan = FurionPluginDependencyResolver.PlanInstall(TestHelpers.Manifest("a", [spec]), _ => null);

        await Assert.That(plan.Missing).IsEmpty();
        await Assert.That(plan.Order).IsEquivalentTo(["a"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证大脑依赖超出契约版本区间时被拒绝
    /// </summary>
    [Test]
    public async Task PlanInstall_BrainDependencyOutOfRange_ThrowsVersionMismatch()
    {
        var brain = typeof(IFurionPlugin).Assembly.GetName().Version!;
        var spec = "furion<" + brain.Major + "." + brain.Minor + ".0";

        var exception = (await Assert.That(() => FurionPluginDependencyResolver.PlanInstall(TestHelpers.Manifest("a", [spec]), _ => null)).ThrowsExactly<FurionPluginDependencyException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.dependency.version_mismatch");
    }

    /// <summary>
    /// 验证已安装插件超出依赖最高版本时被拒绝
    /// </summary>
    [Test]
    public async Task PlanInstall_InstalledAboveMaximum_ThrowsVersionMismatch()
    {
        var records = new Dictionary<string, FurionPluginRecord> { ["b"] = Record("b") };

        var exception = (await Assert.That(() => FurionPluginDependencyResolver.PlanInstall(TestHelpers.Manifest("a", ["b<1.0.0"]), id => records.GetValueOrDefault(id))).ThrowsExactly<FurionPluginDependencyException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.dependency.version_mismatch");
    }
}
