// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Registry;

/// <summary>
/// 插件目录
/// </summary>
/// <remarks>
/// 登记插件包从哪里取。
/// 没有注册实现时缺失的依赖无法安装。
/// </remarks>
public interface IFurionPluginCatalog
{
    /// <summary>
    /// 打开插件包
    /// </summary>
    /// <remarks>
    /// 返回的流由调用方释放，可读即可，不要求可寻址。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>插件包流，目录里找不到这个插件时为空</returns>
    Task<Stream?> OpenPackageAsync(string pluginId, CancellationToken cancellationToken = default);
}
