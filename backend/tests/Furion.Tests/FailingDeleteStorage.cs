// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Storage;

namespace Furion.Tests;

/// <summary>
/// 删除与丢弃备份按构造参数失败的存储假件
/// </summary>
/// <remarks>
/// 实现插件文件存储契约，内部包装真实文件系统存储。
/// 删除与丢弃按构造参数抛异常，其余全部转发给内层存储。
/// 未指定删除异常时固定抛 <see cref="InvalidOperationException" />。
/// </remarks>
internal sealed class FailingDeleteStorage : IFurionPluginStorage
{
    /// <summary>
    /// 内部存储
    /// </summary>
    private readonly IFurionPluginStorage _inner;

    /// <summary>
    /// 删除异常，空表示删除抛固定异常
    /// </summary>
    private readonly Exception? _deleteError;

    /// <summary>
    /// 丢弃异常，空表示丢弃正常
    /// </summary>
    private readonly Exception? _discardError;

    /// <summary>
    /// 初始化删除失败存储
    /// </summary>
    /// <param name="environment">宿主环境</param>
    /// <param name="deleteError">删除时抛出的异常，空表示删除抛固定异常</param>
    /// <param name="discardError">备份丢弃时抛出的异常，空表示正常丢弃</param>
    public FailingDeleteStorage(TestHelpers.FakeEnvironment environment, Exception? deleteError = null, Exception? discardError = null)
    {
        _inner = new FurionFileSystemPluginStorage(new FurionOptions(), environment);
        _deleteError = deleteError;
        _discardError = discardError;
    }

    /// <inheritdoc />
    public string GetInstallPath(string pluginId) => _inner.GetInstallPath(pluginId);

    /// <inheritdoc />
    public string GetPendingUpgradePath(string pluginId) => _inner.GetPendingUpgradePath(pluginId);

    /// <inheritdoc />
    public Task StageAsync(string pluginId, Stream package, CancellationToken cancellationToken) => _inner.StageAsync(pluginId, package, cancellationToken);

    /// <inheritdoc />
    public Task DeleteAsync(string pluginId, CancellationToken cancellationToken)
    {
        if (_deleteError is not null)
        {
            throw _deleteError;
        }

        throw new InvalidOperationException("Deletion failed.");
    }

    /// <inheritdoc />
    public string? Backup(string pluginId) => _inner.Backup(pluginId);

    /// <inheritdoc />
    public void RestoreBackup(string pluginId, string? backupId) => _inner.RestoreBackup(pluginId, backupId);

    /// <inheritdoc />
    public void DiscardBackup(string? backupId)
    {
        if (_discardError is not null)
        {
            throw _discardError;
        }

        _inner.DiscardBackup(backupId);
    }

    /// <inheritdoc />
    public void HoldInstalledForPendingUpgrade(string pluginId) => _inner.HoldInstalledForPendingUpgrade(pluginId);

    /// <inheritdoc />
    public string? ApplyPendingUpgrade(string pluginId) => _inner.ApplyPendingUpgrade(pluginId);

    /// <inheritdoc />
    public void DiscardPendingUpgrade(string pluginId) => _inner.DiscardPendingUpgrade(pluginId);

    /// <inheritdoc />
    public bool PendingUpgradeExists(string pluginId) => _inner.PendingUpgradeExists(pluginId);
}
