// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Modules;
using Microsoft.AspNetCore.Builder;

namespace Furion.Samples.BlazorPlugin2;

/// <summary>
/// 第二个 Blazor WebAssembly 样例插件模块
/// </summary>
public sealed class Blazor2Module : IFurionModule
{
    /// <inheritdoc />
    public void ConfigureBuilder(FurionModuleBuilderContext context)
    {
    }

    /// <inheritdoc />
    public void ConfigureApp(FurionModuleAppContext context)
    {
        context.App.MapGet("/blazor-data", static () => new BlazorPlugin2DataResponse("hello-from-blazor-plugin-2"));
    }
}

/// <summary>
/// 第二个 Blazor 样例插件响应
/// </summary>
/// <param name="Message">响应消息</param>
public sealed record BlazorPlugin2DataResponse(string Message);
