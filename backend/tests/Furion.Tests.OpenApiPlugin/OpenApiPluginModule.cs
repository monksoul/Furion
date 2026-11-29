// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Modules;
using Furion.Plugins.Scope;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;

namespace Furion.Tests.OpenApiPlugin;

/// <summary>
/// OpenApi 测试插件的模块
/// </summary>
/// <remarks>
/// 装配 Swagger 文档生成与 SwaggerUI，再映射三个探测端点。
/// 接口面是一组已登记的 API 描述，默认只含本插件贡献的接口。
/// 配置 ApiSurface 为 application 时暴露整个应用的接口。
/// application 面 Swagger 文档纳入宿主与全部已启用插件的 XML 注释，否则只纳入当前插件的 XML 注释。
/// </remarks>
internal sealed class OpenApiPluginModule : IFurionModule
{
    /// <inheritdoc />
    public void ConfigureBuilder(FurionModuleBuilderContext context)
    {
        var applicationSurface = string.Equals(
            context.PluginEnvironment?.Configuration["ApiSurface"],
            "application",
            StringComparison.OrdinalIgnoreCase);

        if (applicationSurface)
        {
            context.Services.AddSingleton<IApiDescriptionGroupCollectionProvider>(static provider => provider.GetRequiredService<IFurionApiSurface>().Application);
        }

        context.Services.AddSingleton<OpenApiProbeService>();
        context.Services.AddSwaggerGen(options =>
        {
            options.SwaggerDoc("v1", new OpenApiInfo { Title = "Furion plugin API", Version = "v1" });
            options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
            {
                Name = "Authorization",
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT",
                In = ParameterLocation.Header,
                Description = "Enter the token only; the Authorize dialog adds the Bearer prefix.",
            });
            options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
            {
                [new OpenApiSecuritySchemeReference("Bearer", document)] = [],
            });

            if (applicationSurface)
            {
                options.IncludeXmlComments(context.PluginDocumentation!.CreateApplicationDocumentSnapshot, includeControllerXmlComments: true);
            }
            else
            {
                options.IncludeXmlComments(context.PluginDocumentation!.CreateOwnDocumentSnapshot, includeControllerXmlComments: true);
            }
        });
    }

    /// <inheritdoc />
    public void ConfigureApp(FurionModuleAppContext context)
    {
        context.App.MapGet("/openapi-pipeline", (HttpContext http) => "path=" + http.Request.Path + ";pathBase=" + http.Request.PathBase);
        context.App.MapGet("/openapi-surface", (IFurionApiSurface surface) => Count(surface.Own) + "|" + Count(surface.Application) + "|declared=" + HasDeclared(surface.Application));
        context.App.MapGet("/openapi-probe-explicit", ([FromServices] OpenApiProbeService service) => service.Value);
        context.App.MapSwagger();
        context.App.MapSwaggerUI();
    }

    /// <summary>
    /// 统计接口描述条数
    /// </summary>
    /// <param name="provider">接口描述提供器</param>
    /// <returns>条数</returns>
    private static int Count(IApiDescriptionGroupCollectionProvider provider)
        => provider.ApiDescriptionGroups.Items.Sum(static group => group.Items.Count);

    /// <summary>
    /// 判断接口面是否含声明式端点
    /// </summary>
    /// <param name="provider">接口描述提供器</param>
    /// <returns>含声明式端点时为真</returns>
    private static bool HasDeclared(IApiDescriptionGroupCollectionProvider provider)
        => provider.ApiDescriptionGroups.Items.SelectMany(static group => group.Items)
            .Any(static description => description.RelativePath?.Contains("declared", StringComparison.Ordinal) == true);
}
