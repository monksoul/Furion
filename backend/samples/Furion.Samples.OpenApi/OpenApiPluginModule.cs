// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Modules;
using Furion.Plugins.Scope;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;

namespace Furion.Samples.OpenApi;

/// <summary>
/// 接口文档插件模块
/// </summary>
internal sealed class OpenApiPluginModule : IFurionModule
{
    /// <inheritdoc />
    public void ConfigureBuilder(FurionModuleBuilderContext context)
    {
        context.Services.AddSingleton<IApiDescriptionGroupCollectionProvider>(static provider => provider.GetRequiredService<IFurionApiSurface>().Application);

        context.Services.AddSwaggerGen(options =>
        {
            options.SwaggerDoc("v1", new OpenApiInfo
            {
                Title = "Furion application API",
                Version = "v1",
                Description = "Hosted by the OpenAPI plugin. It documents the whole application surface.",
            });

            options.AddSecurityDefinition(FurionDefaults.BearerPrefix.Trim(), new OpenApiSecurityScheme
            {
                Name = "Authorization",
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT",
                In = ParameterLocation.Header,
                Description = "Enter the token only; the Authorize dialog adds the Bearer prefix. Get the token from POST /furion/auth/{provider}/login.",
            });
            options.AddSecurityRequirement(document => new OpenApiSecurityRequirement
            {
                [new OpenApiSecuritySchemeReference(FurionDefaults.BearerPrefix.Trim(), document)] = [],
            });

            options.IncludeXmlComments(context.PluginDocumentation!.CreateApplicationDocumentSnapshot, includeControllerXmlComments: true);
        });
    }

    /// <inheritdoc />
    public void ConfigureApp(FurionModuleAppContext context)
    {
        context.App.MapSwagger();
        context.App.MapSwaggerUI();
    }
}
