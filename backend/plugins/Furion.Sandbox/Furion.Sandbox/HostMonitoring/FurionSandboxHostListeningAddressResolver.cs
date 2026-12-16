// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;

namespace Furion.Sandbox.HostMonitoring;

/// <summary>
/// 宿主监听地址解析器
/// </summary>
/// <remarks>
/// 读取 urls 配置、ASPNETCORE_URLS 与 Kestrel 端点配置。
/// 都未配置时回退到当前请求的协议与主机。
/// </remarks>
internal static class FurionSandboxHostListeningAddressResolver
{
    /// <summary>
    /// 解析监听地址
    /// </summary>
    /// <param name="configuration">宿主配置</param>
    /// <param name="context">当前 HTTP 上下文，可为空</param>
    /// <returns>监听地址列表</returns>
    /// <exception cref="ArgumentNullException">宿主配置为空时抛出</exception>
    internal static IReadOnlyList<string> Resolve(IConfiguration configuration, HttpContext? context)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var addresses = new List<string>();
        AddSeparated(addresses, configuration["urls"]);
        AddSeparated(addresses, configuration["ASPNETCORE_URLS"]);
        foreach (var endpoint in configuration.GetSection("Kestrel:Endpoints").GetChildren())
        {
            var url = endpoint["Url"];
            if (!string.IsNullOrWhiteSpace(url))
            {
                addresses.Add(url.Trim());
            }
        }

        if (addresses.Count == 0 && context?.Request is { } request && request.Host.HasValue)
        {
            addresses.Add(request.Scheme + "://" + request.Host.Value);
        }

        return addresses
            .Where(static address => address.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    /// <summary>
    /// 拆分分号分隔的地址列表
    /// </summary>
    /// <param name="addresses">目标地址列表</param>
    /// <param name="value">分号分隔的地址文本</param>
    private static void AddSeparated(List<string> addresses, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        foreach (var item in value.Split(';'))
        {
            var trimmed = item.Trim();
            if (trimmed.Length > 0)
            {
                addresses.Add(trimmed);
            }
        }
    }
}
