// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Mvc;
using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Sandbox.Models;
using Microsoft.AspNetCore.Authorization;
using Furion.Web.Authentication;
using Microsoft.AspNetCore.Mvc;
using System.Reflection;

namespace Furion.Sandbox.Controllers;

/// <summary>
/// 管理控制台引导载荷控制器
/// </summary>
/// <remarks>
/// 管理控制台壳用本端点发现带前端的普通插件及其资源前缀。
/// 载荷只对持有 <c>plugins.view</c> 的管理用户开放。
/// 载荷不含令牌、密钥、宿主内部路径与插件端点清单，管理面自己也不在插件清单里。
/// </remarks>
/// <param name="pluginQuery">插件只读查询面</param>
/// <param name="options">大脑配置，取统一路由前缀</param>
[FurionController]
[Route("frontend")]
[Authorize(Policy = FurionDefaults.FurionPolicyName)]
[FurionPermission(FurionSandboxPermissions.ViewPlugins, "View plugins")]
public sealed class FrontendController(IFurionPluginQuery pluginQuery, FurionOptions options)
{
    /// <summary>
    /// 读取引导载荷
    /// </summary>
    /// <remarks>
    /// 只返回已启用、挂在普通插件槽且声明了前端的插件。
    /// 插件按标识排序。
    /// </remarks>
    /// <returns>引导载荷</returns>
    [HttpGet]
    public IActionResult Get()
    {
        var plugins = pluginQuery.Running
            .Where(static record => record.State is FurionPluginState.Enabled
                && record.Manifest.MountAt is FurionPluginMountSlot.Plugin
                && record.Manifest.Frontend is not null)
            .OrderBy(static record => record.PluginId, StringComparer.Ordinal)
            .Select(ToPlugin)
            .ToArray();

        var version = typeof(FurionDefaults).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? typeof(FurionDefaults).Assembly.GetName().Version?.ToString()
            ?? "0.0.0";
        return new OkObjectResult(new FurionSandboxFrontendBootstrap(options.RoutePrefix, version, plugins));
    }

    /// <summary>
    /// 把插件记录转换为前端注册
    /// </summary>
    /// <param name="record">插件记录</param>
    /// <returns>前端注册</returns>
    private FurionSandboxFrontendPlugin ToPlugin(FurionPluginRecord record)
    {
        var assetsBase = pluginQuery.GetFrontendPrefix(record.PluginId);

        return new FurionSandboxFrontendPlugin(
            record.PluginId,
            record.Manifest.Version,
            record.Manifest.Name,
            record.Manifest.Description,
            assetsBase,
            record.Manifest.Frontend!);
    }
}
