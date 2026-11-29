// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Configuration;

/// <summary>
/// 运行时配置的存储驱动
/// </summary>
/// <remarks>
/// 运行时写入默认另存磁盘副本，进程重启时按副本恢复。
/// 宿主关闭持久化时数据只在进程内可见。
/// 需要外部持久源时直接用 <see cref="IConfigurationSource" />。
/// </remarks>
internal interface IFurionConfigurationStore
{
    /// <summary>
    /// 读取落盘副本
    /// </summary>
    /// <returns>已持久化的配置条目，机密值已解密</returns>
    IReadOnlyList<FurionConfigurationStoredEntry> Load();

    /// <summary>
    /// 覆盖写入全量快照
    /// </summary>
    /// <remarks>
    /// 代次号必须单调递增，小于等于最近一次成功保存的代次号时拒绝写入。
    /// </remarks>
    /// <param name="entries">当前运行时层的全部条目</param>
    /// <param name="generation">快照代次号，单调递增</param>
    void Save(IReadOnlyList<FurionConfigurationStoredEntry> entries, long generation);
}
