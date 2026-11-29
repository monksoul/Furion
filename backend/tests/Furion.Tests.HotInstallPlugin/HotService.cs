// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests.HotInstallPlugin;

/// <summary>
/// 构建期注册的标记服务
/// </summary>
/// <remarks>
/// 服务没有状态，Id 始终返回同一个固定文本。
/// 用来确认插件构建期注册的服务能解析到。
/// </remarks>
public sealed class HotService
{
    /// <summary>
    /// 服务固定编号
    /// </summary>
    public string Id => "hot-service";
}
