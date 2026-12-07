// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.ApplicationModels;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Mvc.Razor;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging.Console;
using Microsoft.Extensions.Options;

namespace Furion.Plugins.Scope;

/// <summary>
/// 判定宿主面服务登记在登记期是拒绝还是放行
/// </summary>
/// <remarks>
/// 宿主面服务只在宿主根容器生效，插件注册进自有容器不会生效。
/// 命中硬拒绝清单时登记失败，错误码取 <see cref="FurionDefaults.HostPipelineServiceForbiddenCode"/>。
/// 命中告警清单的登记放行并归因到插件。
/// </remarks>
internal static class FurionHostSurfaceBoundary
{
    /// <summary>
    /// 告警清单项缩进
    /// </summary>
    private const string ListIndent = "        ";

    /// <summary>
    /// 宿主生命周期、服务器与启动期控制面类型
    /// </summary>
    internal static readonly FrozenSet<Type> ControlSurfaceServiceTypes = FrozenSet.ToFrozenSet(
    [
        typeof(IHostLifetime),
        typeof(IHostedService),
        typeof(IHostBuilder),
        typeof(HostBuilderContext),
        typeof(IServer),
        typeof(IWebHostBuilder),
        typeof(IStartupFilter),
        typeof(IApplicationBuilderFactory),
        typeof(IHttpContextFactory),
        typeof(IMiddlewareFactory)
    ]);

    /// <summary>
    /// 登记期硬拒绝的宿主面管线服务类型
    /// </summary>
    internal static readonly Type[] RejectedServiceTypes =
    [
        typeof(IApplicationModelProvider),
        typeof(IActionDescriptorProvider),
        typeof(IActionSelector),
        typeof(IControllerActivator),
        typeof(IControllerActivatorProvider),
        typeof(IControllerFactory),
        typeof(IControllerFactoryProvider),
        typeof(IFilterProvider),
        typeof(IPageRouteModelProvider),
        typeof(IPageApplicationModelProvider),
        typeof(IPageApplicationModelPartsProvider),
        typeof(IAuthenticationService),
        typeof(IAuthenticationSchemeProvider),
        typeof(IAuthenticationHandlerProvider),
        typeof(ICorsService),
        typeof(ICorsPolicyProvider),
        typeof(HealthCheckService),
        typeof(IStartupFilter)
    ];

    /// <summary>
    /// 放行但告警的宿主面独占选项类型
    /// </summary>
    internal static readonly Type[] HostSurfaceOptionTypes =
    [
        typeof(AntiforgeryOptions),
        typeof(AuthenticationOptions),
        typeof(AuthorizationOptions),
        typeof(ApiBehaviorOptions),
        typeof(JsonOptions),
        typeof(MvcOptions),
        typeof(MvcViewOptions),
        typeof(RazorViewEngineOptions),
        typeof(RazorPagesOptions),
        typeof(RateLimiterOptions),
        typeof(RouteHandlerOptions),
        typeof(RouteOptions),
        typeof(HealthCheckServiceOptions),
        typeof(HostOptions),
        typeof(ConsoleFormatterOptions),
        typeof(ConsoleLoggerOptions),
        typeof(JsonConsoleFormatterOptions),
        typeof(SimpleConsoleFormatterOptions),
        typeof(LoggerFactoryOptions),
        typeof(LoggerFilterOptions)
    ];

    /// <summary>
    /// 放行但告警的宿主面服务类型
    /// </summary>
    private static readonly Type[] s_ignoredRegistrationServiceTypes =
    [
        typeof(ApplicationPartManager),
        typeof(ILoggerProvider),
        typeof(IActionDescriptorChangeProvider)
    ];

    /// <summary>
    /// 宿主面选项的配置包装类型
    /// </summary>
    private static readonly Type[] s_optionConfigurationWrappers =
    [
        typeof(IConfigureOptions<>),
        typeof(IPostConfigureOptions<>),
        typeof(IValidateOptions<>),
        typeof(IOptionsChangeTokenSource<>)
    ];

    /// <summary>
    /// 判断服务类型是否在登记期硬拒绝
    /// </summary>
    /// <param name="serviceType">服务类型</param>
    /// <returns>命中硬拒绝清单时为真</returns>
    internal static bool IsRejectedRuntime(Type serviceType) => Array.IndexOf(RejectedServiceTypes, serviceType) >= 0;

    /// <summary>
    /// 判断服务类型是否放行但告警
    /// </summary>
    /// <param name="serviceType">服务类型</param>
    /// <returns>命中告警清单或选项配置包装时为真</returns>
    internal static bool IsIgnoredServiceType(Type serviceType)
    {
        if (Array.IndexOf(s_ignoredRegistrationServiceTypes, serviceType) >= 0)
        {
            return true;
        }

        if (!serviceType.IsGenericType || Array.IndexOf(s_optionConfigurationWrappers, serviceType.GetGenericTypeDefinition()) < 0)
        {
            return false;
        }

        return Array.IndexOf(HostSurfaceOptionTypes, serviceType.GetGenericArguments()[0]) >= 0;
    }

    /// <summary>
    /// 判断服务登记是否放行但告警
    /// </summary>
    /// <param name="descriptor">服务登记</param>
    /// <param name="pluginAssembly">插件入口程序集，默认空</param>
    /// <returns>需要归因告警时为真</returns>
    /// <exception cref="ArgumentNullException">服务登记为空时抛出</exception>
    internal static bool IsIgnoredRegistration(ServiceDescriptor descriptor, Assembly? pluginAssembly = null)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        return IsIgnoredServiceType(descriptor.ServiceType) && !IsLibraryOwnedOptionSetup(descriptor, pluginAssembly);
    }

    /// <summary>
    /// 判断宿主面选项配置是否来自插件程序集之外
    /// </summary>
    /// <param name="descriptor">服务登记</param>
    /// <param name="pluginAssembly">插件入口程序集</param>
    /// <returns>实现不在插件程序集时为真</returns>
    private static bool IsLibraryOwnedOptionSetup(ServiceDescriptor descriptor, Assembly? pluginAssembly)
    {
        var serviceType = descriptor.ServiceType;
        if (!serviceType.IsGenericType || Array.IndexOf(s_optionConfigurationWrappers, serviceType.GetGenericTypeDefinition()) < 0)
        {
            return false;
        }

        var implementationAssembly = ResolveOptionConfigurationAssembly(descriptor);
        if (implementationAssembly is null)
        {
            return false;
        }

        return pluginAssembly is null
            ? IsAspNetCoreAssembly(implementationAssembly)
            : implementationAssembly != pluginAssembly;
    }

    /// <summary>
    /// 读取宿主面选项配置的实现程序集
    /// </summary>
    /// <param name="descriptor">服务登记</param>
    /// <returns>实现程序集，无法判定时为空</returns>
    private static Assembly? ResolveOptionConfigurationAssembly(ServiceDescriptor descriptor)
    {
        if (descriptor.ImplementationType is { } implementationType)
        {
            return implementationType.Assembly;
        }

        if (descriptor.ImplementationFactory is { } factory)
        {
            return factory.Method.DeclaringType?.Assembly;
        }

        if (descriptor.ImplementationInstance is not { } instance)
        {
            return null;
        }

        var instanceType = instance.GetType();
        if (instanceType.IsGenericType
            && instanceType.GetGenericTypeDefinition() == typeof(ConfigureNamedOptions<>)
            && instanceType.GetProperty("Action")?.GetValue(instance) is Delegate action)
        {
            return action.Method.DeclaringType?.Assembly;
        }

        return instanceType.Assembly;
    }

    /// <summary>
    /// 判断 ASP.NET Core 程序集
    /// </summary>
    /// <param name="assembly">程序集</param>
    /// <returns>属于 ASP.NET Core 框架时为真</returns>
    private static bool IsAspNetCoreAssembly(Assembly assembly) =>
        assembly.GetName().Name?.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal) == true;

    /// <summary>
    /// 收集放行但告警的服务类型短名
    /// </summary>
    /// <remarks>
    /// 起始下标之前的登记不参与归因。
    /// </remarks>
    /// <param name="services">插件服务集合</param>
    /// <param name="startIndex">插件模块登记起始下标</param>
    /// <param name="limit">返回条数上限</param>
    /// <param name="pluginAssembly">插件入口程序集，默认空</param>
    /// <returns>不会生效的服务类型短名，按登记顺序去重</returns>
    /// <exception cref="ArgumentNullException">服务集合为空时抛出</exception>
    internal static IReadOnlyList<string> CollectIgnoredRegistrations(IServiceCollection services, int startIndex, int limit, Assembly? pluginAssembly = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        var names = new List<string>();
        var seen = new HashSet<Type>();
        for (var index = Math.Max(startIndex, 0); index < services.Count && names.Count < limit; index++)
        {
            var descriptor = services[index];
            var serviceType = descriptor.ServiceType;
            if (!IsIgnoredRegistration(descriptor, pluginAssembly) || !seen.Add(serviceType))
            {
                continue;
            }

            names.Add(FurionTypeNames.Format(serviceType));
        }

        return names;
    }

    /// <summary>
    /// 渲染不会生效的宿主面登记逐项清单
    /// </summary>
    /// <remarks>
    /// 每项独占一行并相对结论行缩进。
    /// 已列出数小于总数时，末行给出未列出的条数。
    /// </remarks>
    /// <param name="serviceTypeNames">已列出的服务类型短名</param>
    /// <param name="totalCount">命中的服务类型总数</param>
    /// <returns>逐项缩进的多行清单</returns>
    /// <exception cref="ArgumentNullException">服务类型名为空时抛出</exception>
    internal static string FormatIgnoredRegistrationList(IReadOnlyList<string> serviceTypeNames, int totalCount)
    {
        ArgumentNullException.ThrowIfNull(serviceTypeNames);
        var builder = new StringBuilder();
        foreach (var serviceTypeName in serviceTypeNames)
        {
            builder.Append(ListIndent).Append(serviceTypeName).Append('\n');
        }

        var unlisted = totalCount - serviceTypeNames.Count;
        if (unlisted > 0)
        {
            builder.Append(ListIndent).Append("... ").Append(unlisted).Append(" more not listed.").Append('\n');
        }

        return builder.ToString().TrimEnd('\n');
    }
}
