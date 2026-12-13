// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.Mvc.Views;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;

namespace Furion.Plugins.Residue;

/// <summary>
/// 检查 MVC 应用部件与动作描述符是否还持有插件
/// </summary>
/// <param name="services">宿主服务提供器</param>
internal sealed class FurionApplicationPartResidueProbe(IServiceProvider services) : IFurionPluginResidueProbe
{
    /// <inheritdoc />
    public string Source => FurionPluginResidueSources.ApplicationParts;

    /// <inheritdoc />
    public FurionPluginResidueLeak? Inspect(string pluginId, WeakReference<AssemblyLoadContext>? unloadedContext)
    {
        if (unloadedContext is null || !unloadedContext.TryGetTarget(out var context))
        {
            return null;
        }

        var retained = 0;
        if (services.GetService<ApplicationPartManager>() is { } manager)
        {
            foreach (var part in manager.ApplicationParts)
            {
                if (PartAssembly(part) is { } assembly && BelongsTo(assembly, context))
                {
                    retained++;
                }
            }
        }

        if (services.GetService<IActionDescriptorCollectionProvider>() is { } descriptors)
        {
            foreach (var descriptor in descriptors.ActionDescriptors.Items)
            {
                if (descriptor is ControllerActionDescriptor controller
                    && BelongsTo(controller.ControllerTypeInfo.Assembly, context))
                {
                    retained++;
                }
            }
        }

        return retained > 0
            ? new FurionPluginResidueLeak(
                Source,
                "Remove the plugin application parts and action descriptors before unloading; restart the host if they remain.",
                retained)
            : null;
    }

    /// <summary>
    /// 读取应用部件来源程序集
    /// </summary>
    /// <param name="part">应用部件</param>
    /// <returns>来源程序集，没有时为空</returns>
    private static Assembly? PartAssembly(ApplicationPart part) => part switch
    {
        AssemblyPart assemblyPart => assemblyPart.Assembly,
        FurionPluginCompiledRazorPart pluginPart => pluginPart.SourceAssembly,
        CompiledRazorAssemblyPart razorPart => razorPart.Assembly,
        _ => null
    };

    /// <summary>
    /// 判断程序集是否属于目标装载上下文
    /// </summary>
    /// <param name="assembly">要检查的程序集</param>
    /// <param name="context">目标装载上下文</param>
    /// <returns>属于目标上下文时返回真</returns>
    private static bool BelongsTo(Assembly assembly, AssemblyLoadContext context)
        => ReferenceEquals(AssemblyLoadContext.GetLoadContext(assembly), context);
}
