// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.PlatformModules;

namespace Furion.Modules;

/// <summary>
/// 宿主管道锚点
/// </summary>
/// <remarks>
/// 只用于排序，不注册服务、不挂中间件、不承载业务状态。
/// 宿主模块可在 <see cref="FurionModuleAttribute.After"/> 或 <see cref="FurionModuleAttribute.Before"/> 中引用。
/// </remarks>
public static class FurionPipelineAnchors
{
    /// <summary>
    /// 路由中间件之前
    /// </summary>
    [FurionModule(After = [typeof(FurionCoreServicesModule)], Before = [typeof(FurionRoutingModule)])]
    public sealed class BeforeRouting : IFurionModule;

    /// <summary>
    /// 路由中间件之后
    /// </summary>
    [FurionModule(After = [typeof(FurionRoutingModule)], Before = [typeof(FurionCorsModule), typeof(FurionPluginCallModule), typeof(FurionPluginFrontendModule)])]
    public sealed class AfterRouting : IFurionModule;

    /// <summary>
    /// 认证中间件之前
    /// </summary>
    [FurionModule(After = [typeof(FurionCorsModule), typeof(FurionRateLimiterModule), typeof(FurionPluginCallModule), typeof(FurionPluginFrontendModule)], Before = [typeof(FurionAuthenticationModule)])]
    public sealed class BeforeAuthentication : IFurionModule;

    /// <summary>
    /// 认证中间件之后
    /// </summary>
    [FurionModule(After = [typeof(FurionAuthenticationModule)], Before = [typeof(FurionAuthenticationGateModule), typeof(FurionRequestSignatureModule)])]
    public sealed class AfterAuthentication : IFurionModule;

    /// <summary>
    /// 授权中间件之前
    /// </summary>
    [FurionModule(After = [typeof(FurionAuthenticationModule)], Before = [typeof(FurionAuthenticationGateModule)])]
    public sealed class BeforeAuthorization : IFurionModule;

    /// <summary>
    /// 授权中间件之后
    /// </summary>
    [FurionModule(After = [typeof(FurionAuthenticationGateModule), typeof(FurionRequestSignatureModule)], Before = [typeof(FurionPluginServiceScopeModule)])]
    public sealed class AfterAuthorization : IFurionModule;

    /// <summary>
    /// 插件服务作用域之前
    /// </summary>
    [FurionModule(After = [typeof(FurionAuthenticationGateModule)], Before = [typeof(FurionPluginServiceScopeModule)])]
    public sealed class BeforePluginScope : IFurionModule;

    /// <summary>
    /// 插件服务作用域之后
    /// </summary>
    [FurionModule(After = [typeof(FurionPluginServiceScopeModule)], Before = [typeof(FurionStartupConfigureModule)])]
    public sealed class AfterPluginScope : IFurionModule;

    /// <summary>
    /// 端点映射之后
    /// </summary>
    [FurionModule(After = [typeof(FurionEndpointDataSourcesModule)])]
    public sealed class AfterEndpoints : IFurionModule;
}
