// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Web.Frontend;

/// <summary>
/// 前端脚本提供者
/// </summary>
/// <remarks>
/// 宿主与插件均可实现并注册到自己的容器。
/// 宿主在配置重载或插件启停时读取并缓存结果，插件停用或卸载时移除贡献。
/// 实现必须快速返回，不得做阻塞等待或长耗时 I/O。
/// </remarks>
public interface IFurionFrontendScriptProvider
{
    /// <summary>
    /// 取要注入的脚本清单
    /// </summary>
    /// <returns>脚本清单，空集合表示不注入</returns>
    IReadOnlyList<FurionFrontendScript> GetScripts();
}
