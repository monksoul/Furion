// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Feeds;

/// <summary>
/// 插件包源管理面
/// </summary>
/// <remarks>
/// 仅宿主与管理控制台槽位插件可用。
/// 源可以是协议索引地址，也可以是存放 <c>.fpkg</c> 的本地目录。
/// </remarks>
public interface IFurionPluginFeedAdministration
{
    /// <summary>
    /// 全部插件包源
    /// </summary>
    IReadOnlyList<FurionPluginFeedSource> Sources { get; }

    /// <summary>
    /// 添加一个源
    /// </summary>
    /// <param name="name">显示名称</param>
    /// <param name="location">索引地址或本地目录</param>
    /// <param name="enabled">是否参与搜索，默认真</param>
    /// <returns>添加后的源</returns>
    /// <exception cref="ArgumentNullException">名称为空时抛出</exception>
    /// <exception cref="FurionPluginFeedException">名称或位置不合法、位置重复或数量超限时抛出</exception>
    FurionPluginFeedSource AddSource(string name, string location, bool enabled = true);

    /// <summary>
    /// 更新一个源
    /// </summary>
    /// <param name="id">源标识</param>
    /// <param name="name">显示名称</param>
    /// <param name="location">索引地址或本地目录</param>
    /// <param name="enabled">是否参与搜索</param>
    /// <returns>更新后的源</returns>
    /// <exception cref="ArgumentNullException">名称为空时抛出</exception>
    /// <exception cref="FurionPluginFeedException">源不存在、名称或位置不合法或位置重复时抛出</exception>
    FurionPluginFeedSource UpdateSource(string id, string name, string location, bool enabled);

    /// <summary>
    /// 移除一个源
    /// </summary>
    /// <param name="id">源标识</param>
    /// <exception cref="FurionPluginFeedException">源不存在时抛出</exception>
    void RemoveSource(string id);

    /// <summary>
    /// 搜索已启用的源
    /// </summary>
    /// <remarks>
    /// 指定源时只搜索该源，源停用时返回空。
    /// 单个源失败只记日志并跳过，不阻断其他源。
    /// </remarks>
    /// <param name="query">搜索词，空时返回全部</param>
    /// <param name="sourceId">限定源标识，默认空</param>
    /// <param name="includePrerelease">是否包含预发布版本，默认真</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>按插件标识排序的包清单</returns>
    /// <exception cref="FurionPluginFeedException">指定源不存在或搜索失败时抛出</exception>
    Task<IReadOnlyList<FurionPluginFeedPackage>> SearchAsync(
        string? query,
        string? sourceId = null,
        bool includePrerelease = true,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 打开指定版本的插件包
    /// </summary>
    /// <param name="sourceId">源标识</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="version">版本号</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>可读取的插件包流，调用方负责释放</returns>
    /// <exception cref="ArgumentNullException">插件标识或版本为 null 时抛出</exception>
    /// <exception cref="ArgumentException">插件标识或版本为空或只含空白时抛出</exception>
    /// <exception cref="FurionPluginFeedException">源或版本不存在、下载失败或包内容不符时抛出</exception>
    Task<Stream> OpenPackageAsync(
        string sourceId,
        string pluginId,
        string version,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// 读取指定版本的插件图标
    /// </summary>
    /// <param name="sourceId">源标识</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="version">版本号</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>图标，未声明或不可读时为空</returns>
    /// <exception cref="ArgumentNullException">插件标识或版本为 null 时抛出</exception>
    /// <exception cref="ArgumentException">插件标识或版本为空或只含空白时抛出</exception>
    /// <exception cref="FurionPluginFeedException">源或版本不存在、源停用、源不可达或协议错误时抛出</exception>
    Task<FurionPluginFeedIcon?> OpenIconAsync(
        string sourceId,
        string pluginId,
        string version,
        CancellationToken cancellationToken = default);
}
