// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.SignalR;

namespace Furion.Tests.HotInstallPlugin;

/// <summary>
/// 热安装演示 hub
/// </summary>
/// <remarks>
/// 客户端连上后调用 <c>Ping</c> 拿到固定标记。
/// 地址由大脑按插件前缀拼接，hub 里不写前缀。
/// </remarks>
public sealed class HotHub : Hub
{
    /// <summary>
    /// 返回固定标记
    /// </summary>
    /// <returns>固定标记</returns>
    public string Ping() => "hub-pong";
}
