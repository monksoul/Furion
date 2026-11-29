// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests.HotInstallPlugin;

/// <summary>
/// 清单声明端点用到的静态处理器
/// </summary>
/// <remarks>
/// 处理器方法直接以插件注册的服务为参数，不写 <c>[FromServices]</c>。
/// 用来确认清单声明端点也能自然注入插件服务。
/// </remarks>
public static class HotHandlers
{
    /// <summary>
    /// 返回构建期注册服务的固定编号
    /// </summary>
    /// <param name="service">插件构建期注册的标记服务</param>
    /// <returns>服务的固定编号</returns>
    /// <exception cref="ArgumentNullException">参数为空时抛出</exception>
    public static string Describe(HotService service)
    {
        ArgumentNullException.ThrowIfNull(service);
        return service.Id;
    }
}
