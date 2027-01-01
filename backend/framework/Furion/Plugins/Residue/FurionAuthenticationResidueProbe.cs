// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.Caching;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using System.Collections;

namespace Furion.Plugins.Residue;

/// <summary>
/// 检查宿主认证面是否还持有插件
/// </summary>
/// <param name="services">宿主服务提供器</param>
internal sealed class FurionAuthenticationResidueProbe(IServiceProvider services) : IFurionPluginResidueProbe, IFurionPluginResidueProbeWithOutcome
{
    /// <inheritdoc />
    public string Source => FurionPluginResidueSources.Authentication;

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
            var retained = 0;
            if (services.GetService<IAuthenticationSchemeProvider>() is { } schemes)
            {
                foreach (var scheme in schemes.GetAllSchemesAsync().GetAwaiter().GetResult())
                {
                    if (FurionCacheReflection.OwnedByContext(scheme.HandlerType, context))
                    {
                        retained++;
                    }
                }
            }

            if (services.GetService<IOptions<AuthorizationOptions>>()?.Value is { } authorization)
            {
                var policyMapField = typeof(AuthorizationOptions).GetField("_policyMap", BindingFlags.Instance | BindingFlags.NonPublic);
                if (policyMapField is null)
                {
                    return FurionPluginResidueProbeOutcome.Incomplete("AuthorizationOptions._policyMap could not be resolved");
                }

                if (policyMapField.GetValue(authorization) is not IDictionary policies)
                {
                    return FurionPluginResidueProbeOutcome.Incomplete("AuthorizationOptions._policyMap could not be enumerated");
                }

                foreach (DictionaryEntry entry in policies)
                {
                    if (entry.Value is AuthorizationPolicy policy
                        && policy.Requirements.Any(requirement => FurionCacheReflection.OwnedByContext(requirement.GetType(), context)))
                    {
                        retained++;
                    }
                }
            }

            return retained > 0
                ? FurionPluginResidueProbeOutcome.FromLeak(new FurionPluginResidueLeak(
                    Source,
                    "Remove the plugin authentication scheme or authorization policy; restart the host if they remain.",
                    retained))
                : FurionPluginResidueProbeOutcome.Clean;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return FurionPluginResidueProbeOutcome.Incomplete(
                $"The authentication surface scan failed with {exception.GetType().Name}");
        }
    }
}
