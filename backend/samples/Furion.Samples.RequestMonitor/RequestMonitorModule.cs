// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Modules;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Furion.Samples.RequestMonitor;

/// <summary>
/// 请求观测插件模块
/// </summary>
/// <remarks>
/// 服务期登记观测存储，应用期挂观测与清空端点。
/// 端点默认挂在 <c>/furion/sample-request-monitor</c> 之下。
/// </remarks>
public sealed class RequestMonitorModule : IFurionModule
{
    /// <inheritdoc />
    public void ConfigureBuilder(FurionModuleBuilderContext context)
    {
        context.Services.AddSingleton<RequestTrafficStore>();
    }

    /// <inheritdoc />
    public void ConfigureApp(FurionModuleAppContext context)
    {
        context.App.MapGet("requests", static (RequestTrafficStore store, int? limit) =>
            Results.Ok(store.Recent(limit ?? 50)));

        context.App.MapGet("stats", static (RequestTrafficStore store, int? limit) =>
            Results.Ok(store.Snapshot(limit ?? 20)));

        context.App.MapDelete("requests", static (RequestTrafficStore store) =>
        {
            store.Clear();
            return Results.NoContent();
        });
    }
}
