// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Storage;

/// <summary>
/// 插件升级备份探测
/// </summary>
/// <remarks>
/// 只回答备份目录是否还在，不删除文件。
/// 备份目录被占用时仍在磁盘上，<see cref="HasBackup" /> 返回真。
/// </remarks>
internal interface IFurionPluginBackupProbe
{
    /// <summary>
    /// 判断插件是否留有升级备份目录
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <returns>存在备份目录返回真</returns>
    /// <exception cref="ArgumentNullException">插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    bool HasBackup(string pluginId);
}
