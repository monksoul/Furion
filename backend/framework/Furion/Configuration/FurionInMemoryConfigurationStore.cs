// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Configuration;

/// <summary>
/// 内存中的运行时配置存储
/// </summary>
/// <remarks>
/// 不保存任何条目，进程重启后全部丢失。
/// </remarks>
internal sealed class FurionInMemoryConfigurationStore : IFurionConfigurationStore
{
    /// <inheritdoc />
    public IReadOnlyList<FurionConfigurationStoredEntry> Load() => [];

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">条目集合为空时抛出</exception>
    public void Save(IReadOnlyList<FurionConfigurationStoredEntry> entries, long generation)
    {
        ArgumentNullException.ThrowIfNull(entries);
    }
}
