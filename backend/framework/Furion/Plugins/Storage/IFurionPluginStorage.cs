// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Storage;

/// <summary>
/// 插件文件存储，插件包解开后放进安装目录
/// </summary>
/// <remarks>
/// 提供落地、备份、恢复和删除插件目录的入口。
/// 由宿主运行时实现，插件代码不需要实现这个接口。
/// </remarks>
internal interface IFurionPluginStorage
{
    /// <summary>
    /// 获取插件安装目录
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <returns>安装目录绝对路径</returns>
    /// <exception cref="ArgumentException">插件标识为空或格式非法时抛出</exception>
    string GetInstallPath(string pluginId);

    /// <summary>
    /// 解包落地插件
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="package">zip 包流</param>
    /// <param name="cancellationToken">取消令牌</param>
    Task StageAsync(string pluginId, Stream package, CancellationToken cancellationToken);

    /// <summary>
    /// 删除插件目录
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    Task DeleteAsync(string pluginId, CancellationToken cancellationToken);

    /// <summary>
    /// 备份插件目录
    /// </summary>
    /// <remarks>
    /// 升级前调用，升级失败时用备份回滚。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <returns>备份标识，目录不存在时为空</returns>
    string? Backup(string pluginId);

    /// <summary>
    /// 恢复备份目录
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="backupId">备份标识，空即无操作</param>
    void RestoreBackup(string pluginId, string? backupId);

    /// <summary>
    /// 最近一次升级备份恢复
    /// </summary>
    /// <remarks>
    /// 安装目录缺失时调用，用备份恢复。
    /// 只恢复清单版本与期望版本一致的备份。
    /// 没有可用备份或备份不可移动时返回假。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <param name="expectedVersion">期望的备份清单版本，默认空时不校验版本</param>
    /// <returns>恢复成功返回真，没有可用备份或备份不可移动时返回假</returns>
    bool TryRestoreLatestBackup(string pluginId, string? expectedVersion = null) => false;

    /// <summary>
    /// 丢弃备份目录
    /// </summary>
    /// <remarks>
    /// 安装成功后调用，清除备份残留。
    /// </remarks>
    /// <param name="backupId">备份标识，空即无操作</param>
    void DiscardBackup(string? backupId);

    /// <summary>
    /// 标记备份为已提交事务的清理对象
    /// </summary>
    /// <remarks>
    /// 标记后备份不再作为回滚材料，清理失败由启动或周期清扫继续删。
    /// </remarks>
    /// <param name="backupId">备份标识</param>
    void MarkBackupCommitted(string backupId) { }

    /// <summary>
    /// 清理一份已提交事务的升级备份
    /// </summary>
    /// <remarks>
    /// 被占用的文件留待后续清扫。
    /// </remarks>
    /// <param name="backupId">备份标识</param>
    /// <returns>备份目录已完全删除返回真</returns>
    bool TryPurgeBackup(string backupId) => false;

    /// <summary>
    /// 清扫全部已提交事务的升级备份
    /// </summary>
    /// <remarks>
    /// 只处理带提交标记的备份，不参与崩溃恢复材料的保留判断。
    /// </remarks>
    /// <returns>已删除与仍被占用的备份数</returns>
    FurionStorageSweepResult SweepCommittedBackups() => new(0, 0);

    /// <summary>
    /// 把安装目录移入待重启升级目录
    /// </summary>
    /// <remarks>
    /// 旧副本当场回收不了时调用。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <exception cref="ArgumentException">插件标识为空或格式非法时抛出</exception>
    void HoldInstalledForPendingUpgrade(string pluginId);

    /// <summary>
    /// 备份安装目录并把待重启副本移入安装路径
    /// </summary>
    /// <remarks>
    /// 宿主启动激活插件前调用，备份标识供激活后丢弃。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <returns>备份标识，无待重启副本或安装目录不存在时为空</returns>
    /// <exception cref="ArgumentException">插件标识为空或格式非法时抛出</exception>
    string? ApplyPendingUpgrade(string pluginId);

    /// <summary>
    /// 丢弃待重启升级目录
    /// </summary>
    /// <remarks>
    /// 插件卸载或待重启条目撤销时调用，无待重启目录时为空操作。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <exception cref="ArgumentException">插件标识为空或格式非法时抛出</exception>
    void DiscardPendingUpgrade(string pluginId);

    /// <summary>
    /// 判断待重启升级副本是否存在
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <returns>待重启目录存在返回真</returns>
    /// <exception cref="ArgumentException">插件标识为空或格式非法时抛出</exception>
    bool PendingUpgradeExists(string pluginId);

    /// <summary>
    /// 获取待重启升级目录
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <returns>待重启升级目录绝对路径</returns>
    string GetPendingUpgradePath(string pluginId);

    /// <summary>
    /// 清理安装根里没有记录的孤儿插件目录
    /// </summary>
    /// <remarks>
    /// 只删除根级、带清单、且不在已知插件标识集合内的目录。
    /// 点号开头的保留目录与未知非插件目录一律跳过。
    /// 默认实现不打扫，由文件系统存储覆盖。
    /// </remarks>
    /// <param name="knownPluginIds">仍有记录或待清理的插件标识集合</param>
    /// <returns>已删除与跳过的目录数</returns>
    /// <exception cref="ArgumentNullException">已知插件标识集合为空时抛出</exception>
    FurionStorageSweepResult SweepOrphanInstalls(IReadOnlySet<string> knownPluginIds) => new(0, 0);

    /// <summary>
    /// 清扫升级残留并保留待升级插件备份
    /// </summary>
    /// <remarks>
    /// 仍待应用升级的插件保留副本与备份供回滚。
    /// 默认实现不打扫，由文件系统存储覆盖。
    /// </remarks>
    /// <param name="retainedUpgradePluginIds">仍待应用升级的插件标识</param>
    /// <param name="installedVersions">已安装版本记录，默认空，空时不保留崩溃窗口备份</param>
    /// <param name="onPreservedBackup">保留崩溃窗口备份时的通知回调，默认空，空时不通知</param>
    /// <returns>已删除、仍被占用与保留的目录数</returns>
    FurionStorageSweepResult SweepUpgradeResidue(IReadOnlySet<string> retainedUpgradePluginIds, IReadOnlyDictionary<string, string>? installedVersions = null, Action<string>? onPreservedBackup = null) => new(0, 0);
}
