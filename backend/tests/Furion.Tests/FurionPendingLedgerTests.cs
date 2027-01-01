// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 待重启与待清理记录表的测试
/// </summary>
/// <remarks>
/// 记录写在数据目录的 <c>pending.json</c> 里，进程重启后仍在。
/// 文件缺失、损坏或内容为空时降级为空清单，不抛异常。
/// 读不到时保留原文件，损坏文件改名后重建，失败达上界转为放弃。
/// </remarks>
public sealed class FurionPendingLedgerTests
{
    /// <summary>
    /// 验证配置为空时抛出参数异常
    /// </summary>
    [Test]
    public async Task Ctor_NullOptions_ThrowsArgumentNullException()
    {
        var exception = (await Assert.That(() => new FurionPendingLedger(null!, new TestHelpers.FakeEnvironment(TestHelpers.CreateTempDirectory()), NullLogger<FurionPendingLedger>.Instance)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("options");
    }

    /// <summary>
    /// 验证宿主环境为空时抛出参数异常
    /// </summary>
    [Test]
    public async Task Ctor_NullEnvironment_ThrowsArgumentNullException()
    {
        var exception = (await Assert.That(() => new FurionPendingLedger(new FurionOptions(), null!, NullLogger<FurionPendingLedger>.Instance)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("environment");
    }

    /// <summary>
    /// 验证日志记录器为空时抛出参数异常
    /// </summary>
    [Test]
    public async Task Ctor_NullLogger_ThrowsArgumentNullException()
    {
        var exception = (await Assert.That(() => new FurionPendingLedger(new FurionOptions(), new TestHelpers.FakeEnvironment(TestHelpers.CreateTempDirectory()), null!)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("logger");
    }

    /// <summary>
    /// 验证台账文件里的显式 null 集合降级为空清单
    /// </summary>
    [Test]
    public async Task Read_NullCollections_DegradeToEmpty()
    {
        var ledger = CreateLedger(out var directory);
        var path = Path.Combine(directory, new FurionOptions().PluginHost.DataDirectory, "pending.json");
        _ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, "{\"restarts\":null,\"cleanups\":null,\"operations\":null}");

        await Assert.That(ledger.GetRestarts()).IsEmpty();
        await Assert.That(ledger.GetCleanups()).IsEmpty();
        await Assert.That(ledger.GetOperations()).IsEmpty();
    }

    /// <summary>
    /// 验证记录文件缺失时两类清单均为空
    /// </summary>
    [Test]
    public async Task Read_EmptyLedger_ReturnsEmptyLists()
    {
        var ledger = CreateLedger(out _);
        await Assert.That(ledger.GetRestarts()).IsEmpty();
        await Assert.That(ledger.GetCleanups()).IsEmpty();
    }

    /// <summary>
    /// 验证登记待重启操作可读取且同插件同原因覆盖
    /// </summary>
    [Test]
    public async Task RegisterRestart_StoresAndOverwritesByPluginAndReason()
    {
        var ledger = CreateLedger(out _);
        ledger.RegisterRestart("a", "1.0.0", "install");
        ledger.RegisterRestart("b", "2.0.0", "enable");
        ledger.RegisterRestart("a", "1.1.0", "upgrade");
        ledger.RegisterRestart("a", "1.0.1", "install");
        var restarts = ledger.GetRestarts();
        await Assert.That(restarts).Count().IsEqualTo(3);
        await Assert.That(restarts).Contains(entry => entry.PluginId == "a" && entry.Reason == "install" && entry.Version == "1.0.1");
        await Assert.That(restarts).Contains(entry => entry.PluginId == "a" && entry.Reason == "upgrade" && entry.Version == "1.1.0");
        await Assert.That(restarts.Single(record => record.PluginId == "b").Reason).IsEqualTo("enable");
    }

    /// <summary>
    /// 验证非升级原因登记保留同插件的契约待重启条目
    /// </summary>
    [Test]
    public async Task RegisterRestart_DisableAfterContract_KeepsContractEntry()
    {
        var ledger = CreateLedger(out _);
        ledger.RegisterRestart("a", "2.0.0", FurionDefaults.PendingRestartReasonContract);

        ledger.RegisterRestart("a", "2.0.0", FurionDefaults.PendingRestartReasonDisable);

        var restarts = ledger.GetRestarts();
        await Assert.That(restarts).Count().IsEqualTo(2);
        await Assert.That(restarts).Contains(entry => entry.PluginId == "a" && entry.Reason == FurionDefaults.PendingRestartReasonContract);
        await Assert.That(restarts).Contains(entry => entry.PluginId == "a" && entry.Reason == FurionDefaults.PendingRestartReasonDisable);
    }

    /// <summary>
    /// 验证升级原因登记保留同插件的其他原因条目
    /// </summary>
    [Test]
    public async Task RegisterRestart_UpgradeKeepsOtherReasons()
    {
        var ledger = CreateLedger(out _);
        ledger.RegisterRestart("a", "1.0.0", FurionDefaults.PendingRestartReasonUnload);

        ledger.RegisterRestart("a", "2.0.0", FurionDefaults.PendingRestartReasonUpgrade);

        var restarts = ledger.GetRestarts();
        await Assert.That(restarts).Count().IsEqualTo(2);
        await Assert.That(restarts).Contains(entry => entry.PluginId == "a" && entry.Reason == FurionDefaults.PendingRestartReasonUnload);
        await Assert.That(restarts).Contains(entry => entry.PluginId == "a" && entry.Reason == FurionDefaults.PendingRestartReasonUpgrade);
    }

    /// <summary>
    /// 验证放行标记随升级待重启条目保存并随移除清除
    /// </summary>
    [Test]
    public async Task RegisterRestart_AllowUnsigned_RoundTripsAndClears()
    {
        var ledger = CreateLedger(out var directory);
        ledger.RegisterRestart("a", "2.0.0", FurionDefaults.PendingRestartReasonUpgrade, allowUnsigned: true);
        ledger.RegisterRestart("b", "2.0.0", FurionDefaults.PendingRestartReasonUpgrade);

        await Assert.That(ledger.IsRestartAllowedUnsigned("a", FurionDefaults.PendingRestartReasonUpgrade)).IsTrue();
        await Assert.That(ledger.IsRestartAllowedUnsigned("b", FurionDefaults.PendingRestartReasonUpgrade)).IsFalse();

        var reopened = OpenLedger(directory);
        await Assert.That(reopened.IsRestartAllowedUnsigned("a", FurionDefaults.PendingRestartReasonUpgrade)).IsTrue();
        reopened.RemoveRestart("a", FurionDefaults.PendingRestartReasonUpgrade);
        await Assert.That(reopened.IsRestartAllowedUnsigned("a", FurionDefaults.PendingRestartReasonUpgrade)).IsFalse();

        reopened.RegisterRestart("b", "2.0.0", FurionDefaults.PendingRestartReasonUpgrade, allowUnsigned: true);
        reopened.RegisterRestart("b", "3.0.0", FurionDefaults.PendingRestartReasonUpgrade);
        await Assert.That(reopened.IsRestartAllowedUnsigned("b", FurionDefaults.PendingRestartReasonUpgrade)).IsFalse();
    }

    /// <summary>
    /// 验证查询待重启清单不触发落盘
    /// </summary>
    /// <remarks>
    /// 读路径不得写文件，否则管理面每次查询都会写盘并抢数据目录锁。
    /// </remarks>
    [Test]
    public async Task GetRestarts_DoesNotWriteFile()
    {
        var ledger = CreateLedger(out _);
        ledger.RegisterRestart("a", "1.0.0", "install");
        var writesAfterRegistration = ledger.WriteCount;

        _ = ledger.GetRestarts();
        _ = ledger.GetRestarts();

        await Assert.That(ledger.WriteCount).IsEqualTo(writesAfterRegistration);
        await Assert.That(writesAfterRegistration).IsEqualTo(1);
    }

    /// <summary>
    /// 验证数据目录锁被占时变更等锁不阻塞读路径
    /// </summary>
    /// <remarks>
    /// 变更等锁期间读路径不得被阻塞。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ConcurrentMutations_DoNotBlockCallerThread(CancellationToken cancellationToken)
    {
        var ledger = CreateLedger(out var directory);
        ledger.RegisterRestart("seed", "1.0.0", "install");
        var ledgerDirectory = Path.GetDirectoryName(Directory.GetFiles(directory, "pending.json", SearchOption.AllDirectories).Single())!;
        using var heldLock = new FileStream(
            Path.Combine(ledgerDirectory, ".furion-data.lock"),
            FileMode.OpenOrCreate,
            FileAccess.ReadWrite,
            FileShare.None);

        var mutation = Task.Run(() => ledger.RegisterRestart("demo", "2.0.0", "upgrade"), cancellationToken);
        await Task.Delay(TimeSpan.FromMilliseconds(20), cancellationToken); // furion-wait-discipline-ignore: 20ms startup window so the mutation task reaches the cross-process lock wait | 为何有界: 固定 20 毫秒一次，随后等待由取消令牌与用例超时兜底
        var stopwatch = Stopwatch.StartNew();
        var restarts = ledger.GetRestarts();
        stopwatch.Stop();

        await Assert.That(restarts).Contains(entry => entry.PluginId == "seed");
        await Assert.That(stopwatch.Elapsed).IsLessThan(TimeSpan.FromMilliseconds(150))
            .Because("holding the cross-process data lock must not block the in-process read path.");

        await mutation;
        await Assert.That(ledger.GetRestarts()).Contains(entry => entry.PluginId == "demo");
    }

    /// <summary>
    /// 验证禁用登记不覆盖同插件的待重启升级条目
    /// </summary>
    [Test]
    public async Task RegisterRestart_DisableAfterUpgrade_KeepsUpgradeEntry()
    {
        var ledger = CreateLedger(out _);
        ledger.RegisterRestart("a", "2.0.0", FurionDefaults.PendingRestartReasonUpgrade);

        ledger.RegisterRestart("a", "1.0.0", FurionDefaults.PendingRestartReasonDisable);

        var restarts = ledger.GetRestarts();
        await Assert.That(restarts).Contains(entry => entry.PluginId == "a" && entry.Reason == FurionDefaults.PendingRestartReasonUpgrade && entry.Version == "2.0.0");
        await Assert.That(restarts).Contains(entry => entry.PluginId == "a" && entry.Reason == FurionDefaults.PendingRestartReasonDisable && entry.Version == "1.0.0");
    }

    /// <summary>
    /// 验证登记待重启操作的空参数逐一抛出参数异常
    /// </summary>
    [Test]
    public async Task RegisterRestart_BlankArguments_ThrowsArgumentException()
    {
        var ledger = CreateLedger(out _);
        var exception = (await Assert.That(() => ledger.RegisterRestart(" ", "1.0.0", "install")).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("pluginId");
        var exception2 = (await Assert.That(() => ledger.RegisterRestart("a", " ", "install")).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception2.ParamName).IsEqualTo("version");
        var exception3 = (await Assert.That(() => ledger.RegisterRestart("a", "1.0.0", " ")).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception3.ParamName).IsEqualTo("reason");
    }

    /// <summary>
    /// 验证按原因移除待重启操作且忽略不存在的条目
    /// </summary>
    [Test]
    public async Task RemoveRestart_RemovesTargetReasonAndIgnoresMissing()
    {
        var ledger = CreateLedger(out _);
        ledger.RegisterRestart("a", "1.0.0", FurionDefaults.PendingRestartReasonDisable);
        ledger.RegisterRestart("a", "1.0.0", FurionDefaults.PendingRestartReasonContract);
        ledger.RemoveRestart("a", FurionDefaults.PendingRestartReasonDisable);
        await Assert.That((await Assert.That(ledger.GetRestarts()).HasSingleItem())!.Reason).IsEqualTo(FurionDefaults.PendingRestartReasonContract);
        ledger.RemoveRestart("ghost", FurionDefaults.PendingRestartReasonUnload);
        ledger.RemoveRestart("a", FurionDefaults.PendingRestartReasonUpgrade);
        await Assert.That((await Assert.That(ledger.GetRestarts()).HasSingleItem())!.Reason).IsEqualTo(FurionDefaults.PendingRestartReasonContract);
    }

    /// <summary>
    /// 验证空插件标识或空原因移除时抛出参数异常
    /// </summary>
    [Test]
    public async Task RemoveRestart_BlankArguments_ThrowArgumentException()
    {
        var exception = (await Assert.That(() => CreateLedger(out _).RemoveRestart(" ", FurionDefaults.PendingRestartReasonUnload)).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("pluginId");
        var exception2 = (await Assert.That(() => CreateLedger(out _).RemoveRestart("a", " ")).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception2.ParamName).IsEqualTo("reason");
    }

    /// <summary>
    /// 验证登记待清理插件去重且可移除
    /// </summary>
    [Test]
    public async Task RegisterCleanup_DeduplicatesAndRemoves()
    {
        var ledger = CreateLedger(out _);
        ledger.RegisterCleanup("a");
        ledger.RegisterCleanup("a");
        ledger.RegisterCleanup("b");
        await Assert.That(ledger.GetCleanups()).Count().IsEqualTo(2);
        ledger.RemoveCleanup("a");
        await Assert.That((await Assert.That(ledger.GetCleanups()).HasSingleItem())!).IsEqualTo("b");
    }

    /// <summary>
    /// 验证待清理条目保留删除数据目录标记且重复登记合并
    /// </summary>
    [Test]
    public async Task RegisterCleanup_RemoveDataFlag_RoundTripsAndMerges()
    {
        var ledger = CreateLedger(out _);
        ledger.RegisterCleanup("data", removeData: true);
        ledger.RegisterCleanup("data");

        var entry = (await Assert.That(ledger.GetCleanupEntries()).HasSingleItem())!;
        await Assert.That(entry.PluginId).IsEqualTo("data");
        await Assert.That(entry.RemoveData).IsTrue();
        await Assert.That(ledger.GetCleanups()).IsEquivalentTo(["data"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证空插件标识登记待清理时抛出参数异常
    /// </summary>
    [Test]
    public async Task RegisterCleanup_BlankPluginId_ThrowsArgumentException()
    {
        var exception = (await Assert.That(() => CreateLedger(out _).RegisterCleanup(" ")).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("pluginId");
    }

    /// <summary>
    /// 验证空插件标识移除待清理时抛出参数异常
    /// </summary>
    [Test]
    public async Task RemoveCleanup_BlankPluginId_ThrowsArgumentException()
    {
        var exception = (await Assert.That(() => CreateLedger(out _).RemoveCleanup(" ")).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("pluginId");
    }

    /// <summary>
    /// 验证清空待重启操作且空记录不落盘
    /// </summary>
    [Test]
    public async Task ClearRestarts_ClearsEntriesAndSkipsEmpty()
    {
        var ledger = CreateLedger(out _);
        ledger.ClearRestarts();
        await Assert.That(ledger.GetRestarts()).IsEmpty();
        ledger.RegisterRestart("a", "1.0.0", "install");
        ledger.ClearRestarts();
        await Assert.That(ledger.GetRestarts()).IsEmpty();
        await Assert.That(ledger.GetCleanups()).IsEmpty();
    }

    /// <summary>
    /// 验证损坏的记录文件读取时降级为空清单
    /// </summary>
    [Test]
    public async Task Read_CorruptLedger_DegradesToEmpty()
    {
        var ledger = CreateLedger(out var directory);
        var dataPath = Path.Combine(directory, "furion-data");
        Directory.CreateDirectory(dataPath);
        File.WriteAllText(Path.Combine(dataPath, "pending.json"), "{ not json");
        await Assert.That(ledger.GetRestarts()).IsEmpty();
        await Assert.That(ledger.GetCleanups()).IsEmpty();
    }

    /// <summary>
    /// 验证内容为空的记录文件按空文档读取
    /// </summary>
    [Test]
    public async Task Read_NullContent_DegradesToEmpty()
    {
        var ledger = CreateLedger(out var directory);
        var dataPath = Path.Combine(directory, "furion-data");
        Directory.CreateDirectory(dataPath);
        File.WriteAllText(Path.Combine(dataPath, "pending.json"), "null");
        await Assert.That(ledger.GetRestarts()).IsEmpty();
        await Assert.That(ledger.GetCleanups()).IsEmpty();
    }

    /// <summary>
    /// 验证记录跨实例持久化
    /// </summary>
    [Test]
    public async Task Persistence_SurvivesAcrossInstances()
    {
        var directory = TestHelpers.CreateTempDirectory();
        var environment = new TestHelpers.FakeEnvironment(directory);
        var first = new FurionPendingLedger(new FurionOptions(), environment, NullLogger<FurionPendingLedger>.Instance);
        first.RegisterRestart("a", "1.0.0", "install");
        first.RegisterCleanup("b");
        var second = new FurionPendingLedger(new FurionOptions(), environment, NullLogger<FurionPendingLedger>.Instance);
        await Assert.That((await Assert.That(second.GetRestarts()).HasSingleItem())!.Reason).IsEqualTo("install");
        await Assert.That((await Assert.That(second.GetCleanups()).HasSingleItem())!).IsEqualTo("b");
    }

    /// <summary>
    /// 验证两个已预读的实例先后写入仍保留双方条目
    /// </summary>
    /// <remarks>
    /// 写入必须基于最新磁盘内容，否则后写者会覆盖先写者的条目。
    /// </remarks>
    [Test]
    public async Task Persistence_TwoPreloadedInstances_KeepBothEntries()
    {
        var directory = TestHelpers.CreateTempDirectory();
        var environment = new TestHelpers.FakeEnvironment(directory);
        var first = new FurionPendingLedger(new FurionOptions(), environment, NullLogger<FurionPendingLedger>.Instance);
        var second = new FurionPendingLedger(new FurionOptions(), environment, NullLogger<FurionPendingLedger>.Instance);
        await Assert.That(first.GetRestarts()).IsEmpty();
        await Assert.That(second.GetRestarts()).IsEmpty();

        first.RegisterRestart("a", "1.0.0", "install");
        second.RegisterRestart("b", "1.0.0", "install");

        var reopened = new FurionPendingLedger(new FurionOptions(), environment, NullLogger<FurionPendingLedger>.Instance);
        var restarts = reopened.GetRestarts();
        await Assert.That(restarts).Contains(static entry => entry.PluginId == "a");
        await Assert.That(restarts).Contains(static entry => entry.PluginId == "b");
    }

    /// <summary>
    /// 验证字符串数组形态的待清理清单可被兼容读取
    /// </summary>
    [Test]
    public async Task Read_LegacyStringCleanups_Compatible()
    {
        var ledger = CreateLedger(out var directory);
        var dataPath = Path.Combine(directory, "furion-data");
        Directory.CreateDirectory(dataPath);
        File.WriteAllText(Path.Combine(dataPath, "pending.json"), "{\"restarts\":[],\"cleanups\":[\"a\",\"b\"]}");

        await Assert.That(ledger.GetCleanups()).IsEquivalentTo(["a", "b"], CollectionOrdering.Matching);
        await Assert.That(ledger.GetAbandonedCleanups()).IsEmpty();
    }

    /// <summary>
    /// 验证每次清理失败都立即落盘计数
    /// </summary>
    [Test]
    public async Task RecordCleanupFailure_PersistsEachAttempt()
    {
        var ledger = CreateLedger(out _);
        ledger.RegisterCleanup("a");

        for (var attempt = 1; attempt <= 100; attempt++)
        {
            await Assert.That(ledger.RecordCleanupFailure("a")).IsEqualTo(attempt);
        }

        await Assert.That(ledger.WriteCount).IsEqualTo(101)
            .Because("each failure is persisted so a crash cannot lose attempts; the upper bound is MaxCleanupAttempts.");
        await Assert.That(ledger.GetCleanups()).IsEquivalentTo(["a"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证操作意图跨实例保留且可移除与清空
    /// </summary>
    [Test]
    public async Task Operations_RoundTripAndClear()
    {
        var ledger = CreateLedger(out var directory);
        ledger.RegisterOperation("demo", "upgrade", "2.0.0", backupId: "backup-1");

        var reopened = new FurionPendingLedger(
            new FurionOptions(),
            new TestHelpers.FakeEnvironment(directory),
            NullLogger<FurionPendingLedger>.Instance);
        var operations = reopened.GetOperations();
        await Assert.That(operations).HasSingleItem();
        await Assert.That(operations[0].Operation).IsEqualTo("upgrade");
        await Assert.That(operations[0].TargetVersion).IsEqualTo("2.0.0");
        await Assert.That(operations[0].BackupId).IsEqualTo("backup-1");

        reopened.RemoveOperation("demo");
        await Assert.That(reopened.GetOperations()).IsEmpty();

        reopened.RegisterOperation("demo", "upgrade", "3.0.0");
        reopened.ClearOperations();
        await Assert.That(reopened.GetOperations()).IsEmpty();
    }

    /// <summary>
    /// 验证失败计数落盘并跨实例保留
    /// </summary>
    [Test]
    public async Task CleanupFailure_PersistsOnReadAndSurvivesRestart()
    {
        var ledger = CreateLedger(out var directory);
        ledger.RegisterCleanup("a");
        await Assert.That(ledger.RecordCleanupFailure("a")).IsEqualTo(1);
        await Assert.That(ledger.RecordCleanupFailure("a")).IsEqualTo(2);

        _ = ledger.GetCleanups();

        var reopened = new FurionPendingLedger(
            new FurionOptions(),
            new TestHelpers.FakeEnvironment(directory),
            NullLogger<FurionPendingLedger>.Instance);
        await Assert.That(reopened.RecordCleanupFailure("a")).IsEqualTo(3);
    }

    /// <summary>
    /// 验证失败计数累加且放弃后退出活动清单并跨实例持久化
    /// </summary>
    [Test]
    public async Task CleanupFailure_AccumulatesAndAbandonsPersistently()
    {
        var directory = TestHelpers.CreateTempDirectory();
        var environment = new TestHelpers.FakeEnvironment(directory);
        var ledger = new FurionPendingLedger(new FurionOptions(), environment, NullLogger<FurionPendingLedger>.Instance);
        ledger.RegisterCleanup("a");

        await Assert.That(ledger.RecordCleanupFailure("a")).IsEqualTo(1);
        await Assert.That(ledger.RecordCleanupFailure("a")).IsEqualTo(2);
        await Assert.That(ledger.GetCleanups()).IsEquivalentTo(["a"], CollectionOrdering.Matching);

        ledger.AbandonCleanup("a", 2);
        await Assert.That(ledger.GetCleanups()).IsEmpty();
        await Assert.That((await Assert.That(ledger.GetAbandonedCleanups()).HasSingleItem())!).IsEqualTo(("a", 2));

        var reopened = new FurionPendingLedger(new FurionOptions(), environment, NullLogger<FurionPendingLedger>.Instance);
        await Assert.That(reopened.GetCleanups()).IsEmpty();
        await Assert.That((await Assert.That(reopened.GetAbandonedCleanups()).HasSingleItem())!).IsEqualTo(("a", 2));
    }

    /// <summary>
    /// 验证重新登记撤销放弃记录且移除一并撤销
    /// </summary>
    [Test]
    public async Task RegisterCleanup_ResetsAbandonedAndRemoveClearsEither()
    {
        var ledger = CreateLedger(out _);
        ledger.RegisterCleanup("a");
        ledger.AbandonCleanup("a", 5);
        await Assert.That(ledger.GetCleanups()).IsEmpty();

        ledger.RegisterCleanup("a");
        await Assert.That(ledger.GetCleanups()).IsEquivalentTo(["a"], CollectionOrdering.Matching);
        await Assert.That(ledger.GetAbandonedCleanups()).IsEmpty();
        await Assert.That(ledger.RecordCleanupFailure("a")).IsEqualTo(1);

        ledger.AbandonCleanup("a", 1);
        ledger.RemoveCleanup("a");
        await Assert.That(ledger.GetCleanups()).IsEmpty();
        await Assert.That(ledger.GetAbandonedCleanups()).IsEmpty();
    }

    /// <summary>
    /// 验证台账读不到时不覆盖原文件且其它条目保留
    /// </summary>
    [Test]
    public async Task RegisterRestart_WhenLedgerCannotBeRead_LeavesFileUntouched()
    {
        var directory = TestHelpers.CreateTempDirectory();
        var environment = new TestHelpers.FakeEnvironment(directory);
        var path = Path.Combine(directory, new FurionOptions().PluginHost.DataDirectory, "pending.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var original = """{"restarts":[{"pluginId":"other","version":"1.0.0","reason":"install"}],"cleanups":[]}""";
        File.WriteAllText(path, original);

        using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            var ledger = new FurionPendingLedger(new FurionOptions(), environment, NullLogger<FurionPendingLedger>.Instance);
            ledger.RegisterRestart("a", "1.0.0", "install");
        }

        await Assert.That(File.ReadAllText(path)).IsEqualTo(original);
    }

    /// <summary>
    /// 验证缓存后文件不可读时跳过变更且读取不到本次写入
    /// </summary>
    [Test]
    public async Task RegisterRestart_LoadedLedgerBecomesUnreadable_SkipsChangeWithoutPhantomEntry()
    {
        var directory = TestHelpers.CreateTempDirectory();
        var environment = new TestHelpers.FakeEnvironment(directory);
        var path = Path.Combine(directory, new FurionOptions().PluginHost.DataDirectory, "pending.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var original = """{"restarts":[{"pluginId":"other","version":"1.0.0","reason":"install"}],"cleanups":[]}""";
        File.WriteAllText(path, original);
        var ledger = new FurionPendingLedger(new FurionOptions(), environment, NullLogger<FurionPendingLedger>.Instance);
        await Assert.That(ledger.GetRestarts()).HasSingleItem();

        using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            ledger.RegisterRestart("dropped", "1.0.0", "install");

            await Assert.That(ledger.GetRestarts()).DoesNotContain(static entry => entry.PluginId == "dropped");
        }

        await Assert.That(File.ReadAllText(path)).IsEqualTo(original);

        ledger.RegisterRestart("recovered", "1.0.0", "install");

        var restarts = ledger.GetRestarts();
        await Assert.That(restarts).Contains(static entry => entry.PluginId == "other");
        await Assert.That(restarts).Contains(static entry => entry.PluginId == "recovered");
        await Assert.That(restarts).DoesNotContain(static entry => entry.PluginId == "dropped");
    }

    /// <summary>
    /// 验证台账恢复可读后重新读取并持久化后续写入
    /// </summary>
    [Test]
    public async Task RegisterRestart_AfterLedgerBecomesReadable_RecoversAndPersists()
    {
        var directory = TestHelpers.CreateTempDirectory();
        var environment = new TestHelpers.FakeEnvironment(directory);
        var path = Path.Combine(directory, new FurionOptions().PluginHost.DataDirectory, "pending.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var original = """{"restarts":[{"pluginId":"other","version":"1.0.0","reason":"install"}],"cleanups":[]}""";
        File.WriteAllText(path, original);

        var ledger = new FurionPendingLedger(new FurionOptions(), environment, NullLogger<FurionPendingLedger>.Instance);
        using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            ledger.RegisterRestart("dropped", "1.0.0", "install");
        }

        await Assert.That(File.ReadAllText(path)).IsEqualTo(original);

        ledger.RegisterRestart("recovered", "1.0.0", "install");

        var reopened = new FurionPendingLedger(new FurionOptions(), environment, NullLogger<FurionPendingLedger>.Instance);
        var restarts = reopened.GetRestarts();
        await Assert.That(restarts).Contains(static entry => entry.PluginId == "other");
        await Assert.That(restarts).Contains(static entry => entry.PluginId == "recovered");
        await Assert.That(restarts).DoesNotContain(static entry => entry.PluginId == "dropped");
    }

    /// <summary>
    /// 验证数据目录锁被占用时不无限阻塞写入，按原子替换落盘
    /// </summary>
    /// <remarks>
    /// 读-改-写整段最多等待 250 毫秒。
    /// 拿不到锁仍在有界时间内按原子替换写入，文件不会出现半个内容。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RegisterRestart_WithHeldDataDirectoryLock_WritesWithinBoundedWait(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        var environment = new TestHelpers.FakeEnvironment(directory);
        var ledger = new FurionPendingLedger(new FurionOptions(), environment, NullLogger<FurionPendingLedger>.Instance);
        var dataDirectory = Path.Combine(directory, new FurionOptions().PluginHost.DataDirectory);
        Directory.CreateDirectory(dataDirectory);
        using var held = new FileStream(Path.Combine(dataDirectory, ".furion-data.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);

        var started = Stopwatch.GetTimestamp();
        var register = Task.Run(() => ledger.RegisterRestart("a", "1.0.0", "install"), cancellationToken);
        await register.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
        var elapsed = Stopwatch.GetElapsedTime(started);

        await Assert.That(elapsed < TimeSpan.FromSeconds(1)).IsTrue().Because($"A write must not block unboundedly while the lock is held, but took {elapsed}.");
        await Assert.That(ledger.GetRestarts()).Contains(static entry => entry.PluginId == "a");
        await Assert.That(ledger.WriteCount).IsEqualTo(1);
    }

    /// <summary>
    /// 验证另一个实例持锁时本次写入先等待锁
    /// </summary>
    /// <remarks>
    /// 锁必须覆盖读取、改写与写入整段，否则两个实例都会读到旧内容。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task RegisterRestart_WhileAnotherInstanceHoldsDataLock_WaitsThenKeepsBothEntries(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        var environment = new TestHelpers.FakeEnvironment(directory);
        var dataDirectory = Path.Combine(directory, new FurionOptions().PluginHost.DataDirectory);
        Directory.CreateDirectory(dataDirectory);
        var first = new FurionPendingLedger(new FurionOptions(), environment, NullLogger<FurionPendingLedger>.Instance);
        first.RegisterRestart("a", "1.0.0", "install");
        var second = new FurionPendingLedger(new FurionOptions(), environment, NullLogger<FurionPendingLedger>.Instance);

        Task write;
        using (new FileStream(Path.Combine(dataDirectory, ".furion-data.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
        {
            write = Task.Run(() => second.RegisterRestart("b", "1.0.0", "install"), cancellationToken);
            await Assert.That(write.Wait(TimeSpan.FromMilliseconds(100))).IsFalse()
                .Because("The read-modify-write must wait for the data directory lock instead of writing past it.");
        }

        await write.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);

        var reopened = new FurionPendingLedger(new FurionOptions(), environment, NullLogger<FurionPendingLedger>.Instance);
        var restarts = reopened.GetRestarts();
        await Assert.That(restarts).Contains(static entry => entry.PluginId == "a");
        await Assert.That(restarts).Contains(static entry => entry.PluginId == "b");
    }

    /// <summary>
    /// 验证写入失败后未落盘的变更在下一次变更前被保留并重试
    /// </summary>
    /// <remarks>
    /// 写入失败只留在内存里，下一次变更必须带上它，否则会被磁盘内容覆盖。
    /// </remarks>
    [Test]
    public async Task SaveFailure_KeepsUnpersistedChange()
    {
        var directory = TestHelpers.CreateTempDirectory();
        var environment = new TestHelpers.FakeEnvironment(directory);
        var path = Path.Combine(directory, new FurionOptions().PluginHost.DataDirectory, "pending.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var ledger = new FurionPendingLedger(new FurionOptions(), environment, NullLogger<FurionPendingLedger>.Instance);
        ledger.RegisterRestart("kept", "1.0.0", "install");

        using (HoldFileOpenExclusively(path))
        {
            ledger.RegisterRestart("dropped", "1.0.0", "install");
        }

        ledger.RegisterRestart("next", "1.0.0", "install");

        var reopened = new FurionPendingLedger(new FurionOptions(), environment, NullLogger<FurionPendingLedger>.Instance);
        var restarts = reopened.GetRestarts();
        await Assert.That(restarts).Contains(static entry => entry.PluginId == "kept");
        await Assert.That(restarts).Contains(static entry => entry.PluginId == "dropped")
            .Because("A change that could not be persisted must survive the next mutation instead of being overwritten by the on-disk copy.");
        await Assert.That(restarts).Contains(static entry => entry.PluginId == "next");
    }

    /// <summary>
    /// 验证台账损坏时先改名保留原文件再按空清单重建
    /// </summary>
    [Test]
    public async Task RegisterRestart_WhenLedgerIsCorrupt_QuarantinesFileAndRebuilds()
    {
        var directory = TestHelpers.CreateTempDirectory();
        var environment = new TestHelpers.FakeEnvironment(directory);
        var path = Path.Combine(directory, new FurionOptions().PluginHost.DataDirectory, "pending.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "{ this is not json");

        var ledger = new FurionPendingLedger(new FurionOptions(), environment, NullLogger<FurionPendingLedger>.Instance);
        ledger.RegisterRestart("a", "1.0.0", "install");

        await Assert.That(File.ReadAllText(path + ".invalid")).IsEqualTo("{ this is not json");
        await Assert.That(File.ReadAllText(path)).Contains("\"a\"");
        await Assert.That((await Assert.That(ledger.GetRestarts()).HasSingleItem())!.PluginId).IsEqualTo("a");
    }

    /// <summary>
    /// 验证还有其他待清理条目时延后写回，刷新后只保留其余条目
    /// </summary>
    [Test]
    public async Task RemoveCleanup_OtherEntryRemains_CoalescesUntilFlush()
    {
        var ledger = CreateLedger(out var directory);
        ledger.RegisterCleanup("a");
        ledger.RegisterCleanup("b");
        var writesBeforeRemoval = ledger.WriteCount;

        ledger.RemoveCleanup("a");
        await Assert.That(ledger.WriteCount).IsEqualTo(writesBeforeRemoval);
        await Assert.That(ledger.GetCleanups()).IsEquivalentTo(["b"], CollectionOrdering.Matching);

        ledger.FlushPendingCleanupRemovals();

        var reopened = OpenLedger(directory);
        await Assert.That(reopened.GetCleanups()).IsEquivalentTo(["b"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证下一次台账变更会写回清理移除，只落盘一次
    /// </summary>
    [Test]
    public async Task RemoveCleanup_NextMutation_MergesPendingRemoval()
    {
        var ledger = CreateLedger(out var directory);
        ledger.RegisterCleanup("a");
        ledger.RegisterCleanup("b");
        var writesBeforeRemoval = ledger.WriteCount;
        ledger.RemoveCleanup("a");

        ledger.RegisterCleanup("c");

        await Assert.That(ledger.WriteCount).IsEqualTo(writesBeforeRemoval + 1);
        var reopened = OpenLedger(directory);
        await Assert.That(reopened.GetCleanups()).IsEquivalentTo(["b", "c"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证刷新清理移除时保留其他实例重新登记的条目
    /// </summary>
    [Test]
    public async Task RemoveCleanup_FlushKeepsReRegisteredEntry()
    {
        var ledger = CreateLedger(out var directory);
        ledger.RegisterCleanup("a");
        ledger.RegisterCleanup("b");
        ledger.RemoveCleanup("a");

        var other = OpenLedger(directory);
        other.RegisterCleanup("a");
        ledger.FlushPendingCleanupRemovals();

        var reopened = OpenLedger(directory);
        await Assert.That(reopened.GetCleanups()).IsEquivalentTo(["a", "b"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证登记清理并清除待重启条目时移除卸载、禁用和升级原因
    /// </summary>
    [Test]
    public async Task RegisterCleanup_ClearRestarts_RemovesOnlyUnloadReasons()
    {
        var ledger = CreateLedger(out _);
        ledger.RegisterRestart("a", "1.0.0", FurionDefaults.PendingRestartReasonUnload);
        ledger.RegisterRestart("a", "1.0.0", FurionDefaults.PendingRestartReasonDisable);
        ledger.RegisterRestart("a", "1.0.0", FurionDefaults.PendingRestartReasonUpgrade);
        ledger.RegisterRestart("a", "1.0.0", FurionDefaults.PendingRestartReasonContract);

        ledger.RegisterCleanup("a", clearRestarts: true);

        await Assert.That(ledger.GetCleanups()).IsEquivalentTo(["a"], CollectionOrdering.Matching);
        var remaining = await Assert.That(ledger.GetRestarts()).HasSingleItem();
        await Assert.That(remaining!.Reason).IsEqualTo(FurionDefaults.PendingRestartReasonContract);
    }

    /// <summary>
    /// 创建临时台账
    /// </summary>
    /// <param name="directory">临时目录</param>
    /// <returns>台账实例</returns>
    private static FurionPendingLedger CreateLedger(out string directory)
    {
        directory = TestHelpers.CreateTempDirectory();
        return new FurionPendingLedger(new FurionOptions(), new TestHelpers.FakeEnvironment(directory), NullLogger<FurionPendingLedger>.Instance);
    }

    /// <summary>
    /// 打开指定目录的台账
    /// </summary>
    /// <param name="directory">临时目录</param>
    /// <returns>台账实例</returns>
    private static FurionPendingLedger OpenLedger(string directory) =>
        new(new FurionOptions(), new TestHelpers.FakeEnvironment(directory), NullLogger<FurionPendingLedger>.Instance);

    /// <summary>
    /// 验证待清理清单转换器注册到选项后不会无限递归
    /// </summary>
    /// <remarks>
    /// 转换器写出时若再序列化同类型就会递归到栈溢出。
    /// </remarks>
    [Test]
    public async Task CleanupConverter_RegisteredOnOptions_DoesNotRecurse()
    {
        var options = new JsonSerializerOptions();
        options.Converters.Add(new FurionPendingCleanupListConverter());
        var entries = new List<FurionPendingCleanupEntry>
        {
            new() { PluginId = "demo", RemoveData = true, Attempts = 2 }
        };

        var json = JsonSerializer.Serialize(entries, options);

        await Assert.That(json).Contains("\"PluginId\":\"demo\"");
        await Assert.That(json).Contains("\"RemoveData\":true");
        await Assert.That(json).Contains("\"Attempts\":2");
    }

    /// <summary>
    /// 以只读方式打开文件并阻止其他写入
    /// </summary>
    /// <remarks>
    /// 保持文件可读但不可替换，模拟磁盘满、目标被占用或权限受限导致的写入失败。
    /// </remarks>
    /// <param name="path">文件路径</param>
    /// <returns>保持文件打开的流，释放后其他写入恢复</returns>
    private static FileStream HoldFileOpenExclusively(string path) => new(path, FileMode.Open, FileAccess.Read, FileShare.Read);
}
