// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.Plugins.Storage;

namespace Furion.Tests;

/// <summary>
/// 文件系统插件记录存储故障隔离的测试
/// </summary>
/// <remarks>
/// 反序列化失败按损坏记录改名保留，不阻断其余记录。
/// 读取失败原样上抛，不改名也不从记录清单里抹掉插件。
/// 保存前校验插件标识与目标路径。
/// </remarks>
public sealed class FurionFileSystemPluginStoreFaultTests
{
    /// <summary>
    /// 验证插件标识越出记录目录时保存抛出参数异常且不写出文件
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SaveAsync_EscapingPluginId_ThrowsAndWritesNothing(CancellationToken cancellationToken)
    {
        var store = CreateStore(out var directory);
        var record = Record("../escape", "1.0.0");

        var exception = (await Assert.That(() => store.SaveAsync(record, cancellationToken)).ThrowsExactly<ArgumentException>())!;

        await Assert.That(exception.ParamName).IsEqualTo("record");
        await Assert.That(File.Exists(Path.Combine(directory, "furion-data", "escape.json"))).IsFalse();
        await Assert.That(File.Exists(Path.Combine(directory, "furion-data", "records", "escape.json"))).IsFalse();
    }

    /// <summary>
    /// 验证插件标识含路径分隔符时保存抛出参数异常
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SaveAsync_SeparatorPluginId_ThrowsArgumentException(CancellationToken cancellationToken)
    {
        var store = CreateStore(out _);
        var record = Record("bad/id", "1.0.0");

        var exception = (await Assert.That(() => store.SaveAsync(record, cancellationToken)).ThrowsExactly<ArgumentException>())!;

        await Assert.That(exception.ParamName).IsEqualTo("record");
    }

    /// <summary>
    /// 验证插件标识为空时保存抛出参数异常
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SaveAsync_BlankPluginId_ThrowsArgumentException(CancellationToken cancellationToken)
    {
        var store = CreateStore(out _);
        var record = Record(" ", "1.0.0");

        var exception = (await Assert.That(() => store.SaveAsync(record, cancellationToken)).ThrowsExactly<ArgumentException>())!;

        await Assert.That(exception.ParamName).IsEqualTo("record");
    }

    /// <summary>
    /// 验证记录文件读不出来时原样上抛且不按损坏记录隔离
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task LoadAsync_RecordFileUnreadable_PropagatesAndKeepsFile(CancellationToken cancellationToken)
    {
        var store = CreateStore(out var directory);
        var records = Path.Combine(directory, "furion-data", "records");
        await store.SaveAsync(Record("demo", "1.0.0"), cancellationToken);
        var path = Path.Combine(records, "demo.json");
        Exception? failure;
        if (OperatingSystem.IsWindows())
        {
            using var hold = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);
            failure = await CaptureLoadFailureAsync(store, cancellationToken);
        }
        else
        {
            File.Delete(path);
            File.CreateSymbolicLink(path, path);
            failure = await CaptureLoadFailureAsync(store, cancellationToken);
        }

        await Assert.That(failure).IsNotNull();
        await Assert.That(failure is IOException).IsTrue();
        await Assert.That(File.Exists(path)).IsTrue();
        await Assert.That(File.Exists(path + ".invalid")).IsFalse();
    }

    /// <summary>
    /// 验证反序列化失败仍按损坏记录改名保留并跳过
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task LoadAsync_CorruptJson_StillQuarantinesFile(CancellationToken cancellationToken)
    {
        var store = CreateStore(out var directory);
        var records = Path.Combine(directory, "furion-data", "records");
        Directory.CreateDirectory(records);
        var path = Path.Combine(records, "demo.json");
        await File.WriteAllTextAsync(path, "{ not json", cancellationToken);

        var loaded = await store.LoadAsync(cancellationToken);

        await Assert.That(loaded).IsEmpty();
        await Assert.That(File.Exists(path)).IsFalse();
        await Assert.That(File.Exists(path + ".invalid")).IsTrue();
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
    /// <param name="pluginId">插件标识</param>
    /// <param name="version">版本</param>
    /// <returns>插件记录</returns>
    private static FurionPluginRecord Record(string pluginId, string version) => new()
    {
        PluginId = pluginId,
        Manifest = TestHelpers.Manifest("demo", version: version),
        State = FurionPluginState.Enabled,
        InstallPath = "C:\\somewhere\\demo",
        InstalledAt = DateTimeOffset.UnixEpoch
    };

    /// <summary>
    /// 执行装载并取回失败异常
    /// </summary>
    /// <param name="store">插件记录存储</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>装载成功返回空，失败返回异常</returns>
    private static async Task<Exception?> CaptureLoadFailureAsync(FurionFileSystemPluginStore store, CancellationToken cancellationToken)
    {
        try
        {
            await store.LoadAsync(cancellationToken);
            return null;
        }
        catch (Exception exception)
        {
            return exception;
        }
    }
}
