// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Runtime;

/// <summary>
/// 启动通知提供者
/// </summary>
/// <remarks>
/// 插件实现本接口并注册到自己容器。
/// 插件激活时宿主拉取一次，每个插件最多保留 4 行。
/// 返回的行由宿主加插件归属，在启动横幅展示。
/// </remarks>
public interface IFurionStartupNoticeProvider
{
    /// <summary>
    /// 取本次启动需要展示的通知行
    /// </summary>
    /// <returns>通知行，空集合表示没有通知</returns>
    IEnumerable<string> GetStartupNotices();
}
