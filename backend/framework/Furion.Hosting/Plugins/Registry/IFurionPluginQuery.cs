// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Registry;

/// <summary>
/// 插件只读查询面
/// </summary>
/// <remarks>
/// 仅宿主与管理控制台槽位插件可用，槽位由清单的 <c>mountAt</c> 取 <c>admin</c> 指定。
/// 普通插件不能读别的插件的管理台账。
/// 生命周期操作见 <see cref="IFurionPluginLifecycleOperations"/>，完整管理面见 <see cref="IFurionPluginAdministration"/>。
/// </remarks>
public interface IFurionPluginQuery
{
    /// <summary>
    /// 全部已安装插件
    /// </summary>
    /// <remarks>
    /// 不含开发模式直载的插件。
    /// </remarks>
    IReadOnlyList<FurionPluginRecord> Installed { get; }

    /// <summary>
    /// 当前运行面插件记录
    /// </summary>
    /// <remarks>
    /// 默认返回已安装记录，开发模式直载记录由大脑注册中心补入，仅供展示。
    /// 安装卸载等管理操作请用 <see cref="Installed"/>。
    /// </remarks>
    IReadOnlyList<FurionPluginRecord> Running => Installed;

    /// <summary>
    /// 判断插件是否已安装
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <returns>已安装返回真，否则返回假</returns>
    /// <exception cref="ArgumentException">插件标识为空时抛出</exception>
    bool IsInstalled(string pluginId);

    /// <summary>
    /// 判断插件是否已激活
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <returns>已激活返回真，否则返回假</returns>
    /// <exception cref="ArgumentException">插件标识为空时抛出</exception>
    bool IsActive(string pluginId);

    /// <summary>
    /// 查找插件记录
    /// </summary>
    /// <remarks>
    /// 优先返回已安装记录，其次开发模式记录。
    /// 管理操作请用 <see cref="Installed"/>。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <returns>插件记录，没有这个插件时为空</returns>
    /// <exception cref="ArgumentException">插件标识为空时抛出</exception>
    FurionPluginRecord? Find(string pluginId);

    /// <summary>
    /// 取插件对外公开路径前缀
    /// </summary>
    /// <remarks>
    /// 前缀由挂载槽位与插件标识决定，以斜杠开头。
    /// 根前端槽返回单个斜杠，管理槽返回管理前缀，普通插件返回带插件标识的前缀。
    /// 前端静态资源前缀使用 <see cref="GetFrontendPrefix"/>，本方法不包含 <c>frontend.basePath</c>。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <returns>以斜杠开头的公开前缀</returns>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    /// <exception cref="FurionPluginNotFoundException">插件不存在时抛出</exception>
    string GetPublicPrefix(string pluginId);

    /// <summary>
    /// 取插件前端静态资源前缀
    /// </summary>
    /// <remarks>
    /// 普通插件的前缀包含清单 <c>frontend.basePath</c>，以斜杠开头。
    /// 根前端槽返回单个斜杠，管理槽返回管理前缀。
    /// 后端路由不应使用本方法，后端公开前缀使用 <see cref="GetPublicPrefix"/>。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <returns>以斜杠开头的前端静态资源前缀</returns>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    /// <exception cref="FurionPluginNotFoundException">插件不存在时抛出</exception>
    string GetFrontendPrefix(string pluginId);

    /// <summary>
    /// 查找全部反向依赖者
    /// </summary>
    /// <remarks>
    /// 反向依赖者指依赖了这个插件的其他插件。
    /// </remarks>
    /// <param name="pluginId">被依赖的插件标识</param>
    /// <returns>依赖这个插件的插件标识清单</returns>
    /// <exception cref="ArgumentException">插件标识为空时抛出</exception>
    IReadOnlyList<string> FindDependents(string pluginId);

    /// <summary>
    /// 待宿主重启后生效的插件操作
    /// </summary>
    /// <remarks>
    /// 卸载与契约变更条目一直可见直到重启。
    /// 禁用条目只在插件仍为禁用时可见。
    /// 升级条目在存在安装记录时可见。
    /// </remarks>
    IReadOnlyList<FurionPendingRestartInformation> PendingRestarts { get; }

    /// <summary>
    /// 待物理清理的插件标识
    /// </summary>
    /// <remarks>
    /// 这些插件目录由启动清扫与周期清扫删除。
    /// </remarks>
    IReadOnlyList<string> PendingCleanup { get; }

    /// <summary>
    /// 已放弃的残留清理条目
    /// </summary>
    /// <remarks>
    /// 残留指卸载后没有删干净的插件目录或文件。
    /// 列出连续删除失败达到上限后不再重试的残留，等待人工处理。
    /// </remarks>
    IReadOnlyList<FurionPluginCleanupDeadLetter> AbandonedCleanups { get; }
}
