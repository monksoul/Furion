// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.Caching;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.AspNetCore.Mvc.Controllers;

namespace Furion.Plugins.Residue;

/// <summary>
/// 检查接口描述缓存是否还持有插件
/// </summary>
/// <param name="services">宿主服务提供器</param>
internal sealed class FurionApiDescriptionResidueProbe(IServiceProvider services) : IFurionPluginResidueProbe, IFurionPluginResidueProbeWithOutcome
{
    /// <inheritdoc />
    public string Source => FurionPluginResidueSources.ApiDescriptions;

    /// <inheritdoc />
    public FurionPluginResidueLeak? Inspect(string pluginId, WeakReference<AssemblyLoadContext>? unloadedContext)
        => InspectOutcome(pluginId, unloadedContext).Leak;

    /// <inheritdoc />
    public FurionPluginResidueProbeOutcome InspectOutcome(string pluginId, WeakReference<AssemblyLoadContext>? unloadedContext)
    {
        if (unloadedContext is null || !unloadedContext.TryGetTarget(out var context))
        {
            return FurionPluginResidueProbeOutcome.Clean;
        }

        try
        {
            if (services.GetService<IApiDescriptionGroupCollectionProvider>() is not { } provider)
            {
                return FurionPluginResidueProbeOutcome.Clean;
            }

            if (!FurionApiDescriptionCache.TryRead(provider, out var groups, out var missingTarget))
            {
                return FurionPluginResidueProbeOutcome.Incomplete(
                    $"{missingTarget ?? FurionCacheAnchorTargets.ApiDescriptionGroupCollectionProvider} could not be resolved");
            }

            var retained = 0;
            foreach (var group in groups)
            {
                foreach (var description in group.Items)
                {
                    if (HoldsContext(description, context))
                    {
                        retained++;
                    }
                }
            }

            return retained > 0
                ? FurionPluginResidueProbeOutcome.FromLeak(new FurionPluginResidueLeak(
                    Source,
                    "Remove cached API descriptions that still reference the unloaded plugin; restart the host if they remain.",
                    retained))
                : FurionPluginResidueProbeOutcome.Clean;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return FurionPluginResidueProbeOutcome.Incomplete(
                $"The API description cache scan failed with {exception.GetType().Name}");
        }
    }

    /// <summary>
    /// 判断接口描述是否持有目标装载上下文
    /// </summary>
    /// <param name="description">接口描述</param>
    /// <param name="context">目标装载上下文</param>
    /// <returns>持有目标上下文时返回真</returns>
    private static bool HoldsContext(ApiDescription description, AssemblyLoadContext context)
    {
        if (description.ActionDescriptor is ControllerActionDescriptor controller)
        {
            if (HoldsType(controller.ControllerTypeInfo.AsType(), context) || HoldsMethod(controller.MethodInfo, context))
            {
                return true;
            }
        }

        foreach (var parameter in description.ParameterDescriptions)
        {
            if (HoldsType(parameter.Type, context)
                || HoldsType(parameter.ModelMetadata?.ContainerType, context)
                || HoldsType(parameter.ModelMetadata?.ModelType, context))
            {
                return true;
            }
        }

        foreach (var response in description.SupportedResponseTypes)
        {
            if (HoldsType(response.Type, context))
            {
                return true;
            }
        }

        foreach (var metadata in description.ActionDescriptor.EndpointMetadata)
        {
            if (metadata switch
            {
                Type type when HoldsType(type, context) => true,
                MethodInfo method when HoldsMethod(method, context) => true,
                ParameterInfo parameter when HoldsType(parameter.ParameterType, context) => true,
                PropertyInfo property when HoldsType(property.PropertyType, context) => true,
                FieldInfo field when HoldsType(field.FieldType, context) => true,
                _ => false
            })
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 判断类型是否属于目标装载上下文
    /// </summary>
    /// <param name="type">待检查类型，可为空</param>
    /// <param name="context">目标装载上下文</param>
    /// <returns>属于目标上下文时返回真</returns>
    private static bool HoldsType(Type? type, AssemblyLoadContext context)
        => type is not null && FurionCacheReflection.OwnedByContext(type, context);

    /// <summary>
    /// 判断方法及其类型是否属于目标上下文
    /// </summary>
    /// <param name="method">待检查方法，可为空</param>
    /// <param name="context">目标装载上下文</param>
    /// <returns>属于目标上下文时返回真</returns>
    private static bool HoldsMethod(MethodInfo? method, AssemblyLoadContext context)
    {
        if (method is null)
        {
            return false;
        }

        if (HoldsType(method.DeclaringType, context) || HoldsType(method.ReturnType, context))
        {
            return true;
        }

        foreach (var parameter in method.GetParameters())
        {
            if (HoldsType(parameter.ParameterType, context))
            {
                return true;
            }
        }

        return false;
    }
}
