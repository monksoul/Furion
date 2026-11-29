// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;

namespace Furion.Plugins.Development;

/// <summary>
/// 开发插件激活所需的注册中心视图
/// </summary>
internal interface IFurionDeveloperPluginRegistryView
{
    /// <summary>
    /// 判断插件标识是否已被占用
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <returns>已占用返回真</returns>
    bool ContainsKnownPlugin(string pluginId);

    /// <summary>
    /// 登记开发插件记录
    /// </summary>
    /// <param name="record">开发插件记录</param>
    void AddDeveloperPlugin(FurionPluginRecord record);

    /// <summary>
    /// 刷新前端挂载缓存
    /// </summary>
    void RefreshMountCaches();
}
