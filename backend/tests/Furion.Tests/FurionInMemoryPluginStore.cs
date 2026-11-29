// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;

namespace Furion.Plugins.Storage;

/// <summary>
/// 进程内插件记录存储，把插件记录放在内存里
/// </summary>
/// <remarks>
/// 进程结束记录就清空，适合测试和不需要持久化的场景。
/// 读写用同一个同步信号串行，可以并发调用。
/// </remarks>
internal sealed class FurionInMemoryPluginStore : IFurionPluginStore
{
    /// <summary>
    /// 插件记录字典
    /// </summary>
    private readonly Dictionary<string, FurionPluginRecord> _records = new(StringComparer.Ordinal);

    /// <summary>
    /// 读写串行化同步信号
    /// </summary>
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <inheritdoc />
    public async Task<IReadOnlyList<FurionPluginRecord>> LoadAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            return [.. _records.Values.OrderBy(record => record.InstalledAt).ThenBy(record => record.PluginId, StringComparer.Ordinal)];
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">record 为 null 时抛出</exception>
    public async Task SaveAsync(FurionPluginRecord record, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(record);
        await _gate.WaitAsync(cancellationToken);
        try
        {
            _records[record.PluginId] = record;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">pluginId 为 null 时抛出</exception>
    /// <exception cref="ArgumentException">pluginId 为空或只含空白时抛出</exception>
    public async Task DeleteAsync(string pluginId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        await _gate.WaitAsync(cancellationToken);
        try
        {
            _records.Remove(pluginId);
        }
        finally
        {
            _gate.Release();
        }
    }
}
