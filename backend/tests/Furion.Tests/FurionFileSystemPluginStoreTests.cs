// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Dependency;
using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Plugins.Storage;

namespace Furion.Tests;

/// <summary>
/// 文件系统插件记录存储的测试
/// </summary>
/// <remarks>
/// 记录按插件一个 JSON 文件存放，保存同一插件会替换旧记录。
/// 单个文件损坏时装载会跳过，其余记录照常装载。
/// 记录里的安装目录不写进文件，装载回来是空字符串。
/// </remarks>
public sealed class FurionFileSystemPluginStoreTests
{
    /// <summary>
    /// 验证空配置抛出参数空异常
    /// </summary>
    [Test]
    public async Task Ctor_NullOptions_ThrowsArgumentNullException()
    {
        var exception = (await Assert.That(() => new FurionFileSystemPluginStore(null!, new TestHelpers.FakeEnvironment(TestHelpers.CreateTempDirectory()))).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("options");
    }

    /// <summary>
    /// 验证空宿主环境抛出参数空异常
    /// </summary>
    [Test]
    public async Task Ctor_NullEnvironment_ThrowsArgumentNullException()
    {
        var exception = (await Assert.That(() => new FurionFileSystemPluginStore(new FurionOptions(), null!)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("environment");
    }

    /// <summary>
    /// 验证记录文件缺失时装载返回空清单
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task LoadAsync_MissingFile_ReturnsEmpty(CancellationToken cancellationToken)
    {
        var store = CreateStore(out _);
        await Assert.That(await store.LoadAsync(cancellationToken)).IsEmpty();
    }

    /// <summary>
    /// 验证保存与装载往返一致且安装目录不持久化
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SaveAndLoad_RoundTripsFieldsWithoutInstallPath(CancellationToken cancellationToken)
    {
        var store = CreateStore(out _);
        var manifest = new FurionPluginManifest
        {
            Id = "demo",
            Name = "演示",
            Version = "1.2.3",
            Description = "desc",
            Author = "author",
            License = "Apache-2.0",
            Dependencies = [FurionPluginDependency.Parse("furion-sqlite>=1.0.0")],
            Entry = "demo.dll",
            IsSystem = true,
            Endpoints = [new FurionPluginEndpoint { Method = "GET", Path = "/list", Description = "列表", Permission = "demo.list", Handler = "Demo:List" }],
            Frontend = new FurionPluginFrontend { Path = "wwwroot", Entry = "index.html" },
        };
        var record = new FurionPluginRecord
        {
            PluginId = "demo",
            Manifest = manifest,
            State = FurionPluginState.Failed,
            InstallPath = "C:\\somewhere\\demo",
            InstalledAt = DateTimeOffset.UnixEpoch,
            Failure = "boom",
            Entry = "demo.dll"
        };
        await store.SaveAsync(record, cancellationToken);
        var loaded = await store.LoadAsync(cancellationToken);
        var item = (await Assert.That(loaded).HasSingleItem())!;
        await Assert.That(item.PluginId).IsEqualTo("demo");
        await Assert.That(item.State).IsEqualTo(FurionPluginState.Failed);
        await Assert.That(item.InstalledAt).IsEqualTo(DateTimeOffset.UnixEpoch);
        await Assert.That(item.Failure).IsEqualTo("boom");
        await Assert.That(item.Entry).IsEqualTo("demo.dll");
        await Assert.That(item.InstallPath).IsEqualTo(string.Empty);
        await Assert.That(item.Manifest.Name).IsEqualTo("演示");
        await Assert.That(item.Manifest.IsSystem).IsTrue();
        await Assert.That((await Assert.That(item.Manifest.Endpoints).HasSingleItem())!.Method).IsEqualTo("GET");
        await Assert.That(item.Manifest.Frontend!.Path).IsEqualTo("wwwroot");
        await Assert.That((await Assert.That(item.Manifest.Dependencies).HasSingleItem())!.ToString()).IsEqualTo("furion-sqlite>=1.0.0");
    }

    /// <summary>
    /// 验证签名、是否签名与作者信任状态随记录往返
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SaveAndLoad_PreservesSignatureAndTrustStatus(CancellationToken cancellationToken)
    {
        var store = CreateStore(out _);
        var signature = new FurionPluginSignature
        {
            Algorithm = IFurionPackageSignature.AlgorithmName,
            Fingerprint = new string('A', 64),
            Signer = "tester",
            SignedAtUtc = DateTimeOffset.UnixEpoch,
            PublicKey = "cGtleQ==",
            Value = "c2ln"
        };
        var record = new FurionPluginRecord
        {
            PluginId = "demo",
            Manifest = new FurionPluginManifest { Id = "demo", Name = "demo", Version = "1.0.0", Entry = "demo.dll" },
            State = FurionPluginState.Enabled,
            InstallPath = "/srv/demo",
            InstalledAt = DateTimeOffset.UnixEpoch,
            Entry = "demo.dll",
            Signature = signature,
            TrustStatus = FurionPackageTrustStatus.Trusted
        };

        await store.SaveAsync(record, cancellationToken);
        var item = (await Assert.That(await store.LoadAsync(cancellationToken)).HasSingleItem())!;

        await Assert.That(item.Signed).IsTrue();
        await Assert.That(item.TrustStatus).IsEqualTo(FurionPackageTrustStatus.Trusted);
        await Assert.That(item.Signature).IsNotNull();
        await Assert.That(item.Signature!.Fingerprint).IsEqualTo(signature.Fingerprint);
        await Assert.That(item.Signature.Signer).IsEqualTo(signature.Signer);
        await Assert.That(item.Signature.Value).IsEqualTo(signature.Value);
    }

    /// <summary>
    /// 验证记录文件以 UTF-8 原样落盘中文与依赖约束
    /// </summary>
    /// <remarks>
    /// 无转义，人眼可检视。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Save_WritesReadableUtf8Chinese(CancellationToken cancellationToken)
    {
        var store = CreateStore(out var directory);
        var record = new FurionPluginRecord
        {
            PluginId = "demo",
            Manifest = new FurionPluginManifest { Id = "demo", Name = "中文名", Version = "1.0.0", Dependencies = [FurionPluginDependency.Parse("furion>=6.0.0-preview.1<7.0.0")] },
            State = FurionPluginState.Enabled,
            InstallPath = "/srv/demo",
            InstalledAt = DateTimeOffset.UnixEpoch
        };
        await store.SaveAsync(record, cancellationToken);

        var json = File.ReadAllText(Path.Combine(directory, "furion-data", "records", "demo.json"));

        await Assert.That(json).Contains("中文名");
        var reloaded = await store.LoadAsync(cancellationToken);
        var dependency = (await Assert.That(reloaded.Single(record => record.PluginId == "demo").Manifest.Dependencies).HasSingleItem())!;
        await Assert.That(dependency.ToString()).IsEqualTo("furion>=6.0.0-preview.1<7.0.0");
    }

    /// <summary>
    /// 验证同一插件重复保存只保留最新一条且不影响其他插件
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SaveAsync_SamePlugin_ReplacesAndPreservesOthers(CancellationToken cancellationToken)
    {
        var store = CreateStore(out _);
        var first = Record("a", "1.0.0", DateTimeOffset.UnixEpoch);
        var second = Record("b", "1.0.0", DateTimeOffset.UnixEpoch);
        await store.SaveAsync(first, cancellationToken);
        await store.SaveAsync(second, cancellationToken);
        var replaced = Record("a", "2.0.0", DateTimeOffset.UnixEpoch.AddHours(1));
        await store.SaveAsync(replaced, cancellationToken);
        var loaded = await store.LoadAsync(cancellationToken);
        await Assert.That(loaded).Count().IsEqualTo(2);
        await Assert.That(loaded.Single(record => record.PluginId == "a").Manifest.Version).IsEqualTo("2.0.0");
        await Assert.That(loaded.Single(record => record.PluginId == "b").Manifest.Version).IsEqualTo("1.0.0");
    }

    /// <summary>
    /// 验证删除插件记录且保留其余记录
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DeleteAsync_RemovesOnlyTarget(CancellationToken cancellationToken)
    {
        var store = CreateStore(out _);
        await store.SaveAsync(Record("a", "1.0.0", DateTimeOffset.UnixEpoch), cancellationToken);
        await store.SaveAsync(Record("b", "1.0.0", DateTimeOffset.UnixEpoch), cancellationToken);
        await store.DeleteAsync("a", cancellationToken);
        var loaded = await store.LoadAsync(cancellationToken);
        await Assert.That((await Assert.That(loaded).HasSingleItem())!.PluginId).IsEqualTo("b");
    }

    /// <summary>
    /// 验证删除不存在的插件不改变记录文件
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DeleteAsync_MissingPlugin_NoChange(CancellationToken cancellationToken)
    {
        var store = CreateStore(out _);
        await store.DeleteAsync("ghost", cancellationToken);
        await Assert.That(await store.LoadAsync(cancellationToken)).IsEmpty();
    }

    /// <summary>
    /// 验证删除文件内不存在的插件时原样保留全部记录
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DeleteAsync_UnknownPluginWithRecords_KeepsRecords(CancellationToken cancellationToken)
    {
        var store = CreateStore(out _);
        await store.SaveAsync(Record("a", "1.0.0", DateTimeOffset.UnixEpoch), cancellationToken);
        await store.DeleteAsync("ghost", cancellationToken);
        await Assert.That((await Assert.That(await store.LoadAsync(cancellationToken)).HasSingleItem())!.PluginId).IsEqualTo("a");
    }

    /// <summary>
    /// 验证空插件标识抛出参数异常
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DeleteAsync_BlankPluginId_ThrowsArgumentException(CancellationToken cancellationToken)
    {
        var exception = (await Assert.That(() => new FurionFileSystemPluginStore(new FurionOptions(), new TestHelpers.FakeEnvironment(TestHelpers.CreateTempDirectory())).DeleteAsync(" ", cancellationToken)).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("pluginId");
    }

    /// <summary>
    /// 验证空记录抛出参数空异常
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SaveAsync_NullRecord_ThrowsArgumentNullException(CancellationToken cancellationToken)
    {
        var exception = (await Assert.That(() => new FurionFileSystemPluginStore(new FurionOptions(), new TestHelpers.FakeEnvironment(TestHelpers.CreateTempDirectory())).SaveAsync(null!, cancellationToken)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("record");
    }

    /// <summary>
    /// 验证损坏的记录文件装载时被跳过且其余记录照常装载
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task LoadAsync_CorruptFile_SkipsAndKeepsOthers(CancellationToken cancellationToken)
    {
        var store = CreateStore(out var directory);
        var dataPath = Path.Combine(directory, "furion-data", "records");
        Directory.CreateDirectory(dataPath);
        await File.WriteAllTextAsync(Path.Combine(dataPath, "demo.json"), "{ not json", cancellationToken);
        await store.SaveAsync(Record("a", "1.0.0", DateTimeOffset.UnixEpoch), cancellationToken);

        var loaded = await store.LoadAsync(cancellationToken);

        await Assert.That((await Assert.That(loaded).HasSingleItem())!.PluginId).IsEqualTo("a");
        await Assert.That(File.Exists(Path.Combine(dataPath, "demo.json.invalid"))).IsTrue();
        await Assert.That(File.Exists(Path.Combine(dataPath, "demo.json"))).IsFalse();
    }

    /// <summary>
    /// 验证保存只写自身记录文件，损坏的兄弟文件在装载时被跳过
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SaveAsync_CorruptSibling_StillSavesAndSkipsCorrupt(CancellationToken cancellationToken)
    {
        var store = CreateStore(out var directory);
        var dataPath = Path.Combine(directory, "furion-data", "records");
        Directory.CreateDirectory(dataPath);
        await File.WriteAllTextAsync(Path.Combine(dataPath, "ghost.json"), "{ not json", cancellationToken);
        await store.SaveAsync(Record("a", "1.0.0", DateTimeOffset.UnixEpoch), cancellationToken);

        var loaded = await store.LoadAsync(cancellationToken);

        await Assert.That((await Assert.That(loaded).HasSingleItem())!.PluginId).IsEqualTo("a");
    }

    /// <summary>
    /// 验证删除只针对目标记录文件，损坏的兄弟文件在装载时被跳过
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DeleteAsync_CorruptSibling_DeletesTargetAndSkipsCorrupt(CancellationToken cancellationToken)
    {
        var store = CreateStore(out var directory);
        var dataPath = Path.Combine(directory, "furion-data", "records");
        Directory.CreateDirectory(dataPath);
        await File.WriteAllTextAsync(Path.Combine(dataPath, "ghost.json"), "{ not json", cancellationToken);
        await store.SaveAsync(Record("a", "1.0.0", DateTimeOffset.UnixEpoch), cancellationToken);
        await store.SaveAsync(Record("b", "1.0.0", DateTimeOffset.UnixEpoch), cancellationToken);
        await store.DeleteAsync("a", cancellationToken);

        var loaded = await store.LoadAsync(cancellationToken);

        await Assert.That((await Assert.That(loaded).HasSingleItem())!.PluginId).IsEqualTo("b");
    }

    /// <summary>
    /// 验证单文件形态只读删除失败时保留并下次重试
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task LoadAsync_ReadOnlySingleFile_KeepsFileAndLoadsRecords(CancellationToken cancellationToken)
    {
        var store = CreateStore(out var directory);
        var dataPath = Path.Combine(directory, "furion-data");
        Directory.CreateDirectory(dataPath);
        var singleFilePath = Path.Combine(dataPath, "records.json");
        await File.WriteAllTextAsync(singleFilePath, "[]", cancellationToken);
        File.SetAttributes(singleFilePath, FileAttributes.ReadOnly);
        try
        {
            await Assert.That(await store.LoadAsync(cancellationToken)).IsEmpty();
            await Assert.That(File.Exists(singleFilePath)).IsTrue();
        }
        finally
        {
            File.SetAttributes(singleFilePath, FileAttributes.Normal);
        }
    }

    /// <summary>
    /// 验证装载真实记录往返一致
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>完成断言的任务</returns>
    [Test]
    public async Task LoadAsync_RealRecords_RoundTripsAsync(CancellationToken cancellationToken)
    {
        var store = CreateStore(out _);
        await store.SaveAsync(Record("a", "1.0.0", DateTimeOffset.UnixEpoch), cancellationToken);
        var loaded = await store.LoadAsync(cancellationToken);
        await Assert.That((await Assert.That(loaded).HasSingleItem())!.PluginId).IsEqualTo("a");
        await Assert.That(loaded[0].InstallPath).IsEqualTo(string.Empty);
    }

    /// <summary>
    /// 验证内容为 null 的记录文件装载按空清单处理
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>完成断言的任务</returns>
    [Test]
    public async Task LoadAsync_NullContent_ReturnsEmptyAsync(CancellationToken cancellationToken)
    {
        var store = CreateStore(out var directory);
        var dataPath = Path.Combine(directory, "furion-data");
        Directory.CreateDirectory(dataPath);
        await File.WriteAllTextAsync(Path.Combine(dataPath, "records.json"), "null", cancellationToken);
        await Assert.That(await store.LoadAsync(cancellationToken)).IsEmpty();
    }

    /// <summary>
    /// 验证内容为 null 的记录文件删除时原样保留
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DeleteAsync_NullContent_KeepsFile(CancellationToken cancellationToken)
    {
        var store = CreateStore(out var directory);
        var dataPath = Path.Combine(directory, "furion-data");
        Directory.CreateDirectory(dataPath);
        var filePath = Path.Combine(dataPath, "records.json");
        await File.WriteAllTextAsync(filePath, "null", cancellationToken);
        await store.DeleteAsync("a", cancellationToken);
        await Assert.That(await File.ReadAllTextAsync(filePath, cancellationToken)).IsEqualTo("null");
    }

    /// <summary>
    /// 验证内容为 null 的记录文件按空清单装载
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task LoadAsync_NullContent_ReturnsEmpty(CancellationToken cancellationToken)
    {
        var store = CreateStore(out var directory);
        var dataPath = Path.Combine(directory, "furion-data");
        Directory.CreateDirectory(dataPath);
        await File.WriteAllTextAsync(Path.Combine(dataPath, "records.json"), "null", cancellationToken);
        await Assert.That(await store.LoadAsync(cancellationToken)).IsEmpty();
    }

    /// <summary>
    /// 验证已取消令牌装载抛出操作取消异常
    /// </summary>
    [Test]
    public async Task LoadAsync_Canceled_ThrowsOperationCanceledException()
    {
        var store = CreateStore(out _);
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.That(async () => await store.LoadAsync(cts.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>
    /// 验证已取消令牌保存抛出操作取消异常
    /// </summary>
    [Test]
    public async Task SaveAsync_Canceled_ThrowsOperationCanceledException()
    {
        var store = CreateStore(out _);
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.That(() => store.SaveAsync(Record("a", "1.0.0", DateTimeOffset.UnixEpoch), cts.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>
    /// 验证已取消令牌删除抛出操作取消异常
    /// </summary>
    [Test]
    public async Task DeleteAsync_Canceled_ThrowsOperationCanceledException()
    {
        var store = CreateStore(out _);
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.That(() => store.DeleteAsync("a", cts.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>
    /// 创建临时文件系统存储
    /// </summary>
    /// <param name="directory">临时目录</param>
    /// <returns>文件系统存储</returns>
    private static FurionFileSystemPluginStore CreateStore(out string directory)
    {
        directory = TestHelpers.CreateTempDirectory();
        return new FurionFileSystemPluginStore(new FurionOptions(), new TestHelpers.FakeEnvironment(directory));
    }

    /// <summary>
    /// 构建插件记录
    /// </summary>
    /// <param name="id">插件标识</param>
    /// <param name="version">版本</param>
    /// <param name="installedAt">安装时间</param>
    /// <returns>插件记录</returns>
    private static FurionPluginRecord Record(string id, string version, DateTimeOffset installedAt) => new()
    {
        PluginId = id,
        Manifest = TestHelpers.Manifest(id, version: version),
        State = FurionPluginState.Enabled,
        InstallPath = "C:\\somewhere\\" + id,
        InstalledAt = installedAt
    };
}
