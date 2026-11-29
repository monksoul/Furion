// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Plugins.Storage;
using System.Collections.Concurrent;

namespace Furion.Tests;

/// <summary>
/// 数据目录内多处账本并发写测试
/// </summary>
/// <remarks>
/// 受管重启期间新旧实例共享同一数据目录，同一记录的写入必须靠唯一临时名与原子替换收敛。
/// 固定临时名会让两个实例互相截断或发布对方的半截文件。
/// </remarks>
public sealed class FurionDataDirectoryConcurrencyTests
{
    /// <summary>
    /// 验证两个实例并发写同一插件记录后仍留下完整最新记录
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task TwoInstancesWritingSameRecord_KeepLatestIntact(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var options = new FurionOptions();
            var environment = new TestHelpers.FakeEnvironment(directory);
            var first = new FurionFileSystemPluginStore(options, environment);
            var second = new FurionFileSystemPluginStore(options, environment);
            var errors = new ConcurrentQueue<Exception>();

            var writes = new List<Task>();
            for (var index = 0; index < 60; index++)
            {
                var version = $"1.0.{index}";
                writes.Add(Task.Run(async () =>
                {
                    try
                    {
                        await first.SaveAsync(CreateRecord(version), cancellationToken);
                    }
                    catch (Exception ex)
                    {
                        errors.Enqueue(ex);
                    }
                }, cancellationToken));
                writes.Add(Task.Run(async () =>
                {
                    try
                    {
                        await second.SaveAsync(CreateRecord(version), cancellationToken);
                    }
                    catch (Exception ex)
                    {
                        errors.Enqueue(ex);
                    }
                }, cancellationToken));
            }

            await Task.WhenAll(writes);

            await Assert.That(errors).IsEmpty()
                .Because("concurrent writers must converge through unique temporary names instead of failing on a shared one.");
            var records = await first.LoadAsync(cancellationToken);
            await Assert.That(records).HasSingleItem();
            await Assert.That(records[0].PluginId).IsEqualTo("demo");
            await Assert.That(records[0].Manifest.Version).StartsWith("1.0.")
                .Because("the surviving record must be one complete write, never a torn file.");
            var temporaryFiles = Directory.EnumerateFiles(directory, "*.tmp", SearchOption.AllDirectories).ToArray();
            await Assert.That(temporaryFiles).IsEmpty()
                .Because("temporary files must be removed after every successful or failed write.");
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 构造指定版本的插件记录
    /// </summary>
    /// <param name="version">版本号</param>
    /// <returns>插件记录</returns>
    private static FurionPluginRecord CreateRecord(string version) => new()
    {
        PluginId = "demo",
        Manifest = new FurionPluginManifest { Id = "demo", Name = "demo", Version = version, Entry = "demo.dll" },
        State = FurionPluginState.Enabled,
        InstallPath = $"install/demo-{version}",
        InstalledAt = DateTimeOffset.UnixEpoch,
        Entry = "demo.dll"
    };
}
