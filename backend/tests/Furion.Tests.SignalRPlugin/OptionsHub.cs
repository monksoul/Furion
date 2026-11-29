// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Options;
using System.Globalization;

namespace Furion.Tests.SignalRPlugin;

/// <summary>
/// 暴露插件可见 hub 选项的 SignalR 探针 hub
/// </summary>
/// <remarks>
/// 按调用解析插件容器内的全局 hub 选项，供宿主原生配置兼容用例逐项断言。
/// </remarks>
/// <param name="options">插件容器内的全局 hub 选项</param>
public sealed class OptionsHub(IOptions<HubOptions> options) : Hub
{
    /// <summary>
    /// 返回插件可见的关键全局 hub 选项
    /// </summary>
    /// <returns>接收消息上限、详细错误开关与保活间隔毫秒，以竖线分隔</returns>
    public string Config()
    {
        var value = options.Value;
        return string.Join('|', new[]
        {
            value.MaximumReceiveMessageSize?.ToString(CultureInfo.InvariantCulture) ?? "null",
            value.EnableDetailedErrors?.ToString() ?? "null",
            value.KeepAliveInterval?.TotalMilliseconds.ToString(CultureInfo.InvariantCulture) ?? "null"
        });
    }
}
