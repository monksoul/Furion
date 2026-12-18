// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;

namespace Furion.Plugins.Registry;

/// <summary>
/// 插件操作非法异常
/// </summary>
/// <remarks>
/// 插件操作不被允许时抛出，错误码区分具体原因。
/// </remarks>
public sealed class FurionPluginOperationException : FurionException
{
    /// <summary>
    /// 初始化操作异常
    /// </summary>
    /// <param name="code">稳定错误码</param>
    /// <param name="message">异常消息</param>
    private FurionPluginOperationException(string code, string message) : base(code, message)
    {
    }

    /// <summary>
    /// 初始化带内部异常的操作异常
    /// </summary>
    /// <param name="code">稳定错误码</param>
    /// <param name="message">异常消息</param>
    /// <param name="innerException">插件代码抛出的原始异常</param>
    private FurionPluginOperationException(string code, string message, Exception innerException) : base(code, message, innerException)
    {
    }

    /// <summary>
    /// 初始化带结构化细节的操作异常
    /// </summary>
    /// <param name="code">稳定错误码</param>
    /// <param name="message">异常消息</param>
    /// <param name="details">结构化细节</param>
    private FurionPluginOperationException(string code, string message, object details) : base(code, message, null, null, details)
    {
    }

    /// <summary>
    /// 变更门控重入
    /// </summary>
    /// <returns>操作异常</returns>
    public static FurionPluginOperationException AdministrationReentrant() => new(FurionDefaults.PluginAdministrationReentrantCode, "The plugin registry change gate is already held by the current activation flow, or the call was made from plugin code. Plugin loading belongs to the host startup pipeline; a plugin must not drive the plugin administration surface from its own lifecycle callback.");

    /// <summary>
    /// 尝试卸载大脑自身
    /// </summary>
    /// <returns>操作异常</returns>
    public static FurionPluginOperationException BrainNotRemovable() => new(FurionDefaults.PluginFurionNotRemovableCode, "The brain itself cannot be uninstalled.");

    /// <summary>
    /// 尝试占用大脑保留标识
    /// </summary>
    /// <returns>操作异常</returns>
    public static FurionPluginOperationException IdReserved() => new(FurionDefaults.PluginIdReservedCode, $"Plugin id '{FurionDefaults.BrainId}' is reserved for the brain.");

    /// <summary>
    /// 尝试由未受信来源占用官方保留命名空间前缀
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <returns>操作异常</returns>
    public static FurionPluginOperationException IdReservedPrefix(string pluginId) => new(FurionDefaults.PluginIdReservedCode, $"Plugin id '{pluginId}' uses the reserved official namespace prefix '{FurionDefaults.OfficialIdPrefix}'; only packages shipped with the host or signed by a config-trusted author may use it. Third parties must choose another id.", new FurionReservedIdentityDenial(pluginId, FurionReservedIdentityDenial.ReservedPrefix));

    /// <summary>
    /// 尝试由未受信来源占用特权挂载槽位
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="mount">挂载槽位</param>
    /// <returns>操作异常</returns>
    public static FurionPluginOperationException IdReservedMountSlot(string pluginId, FurionPluginMountSlot mount) => new(FurionDefaults.PluginIdReservedCode, $"Plugin id '{pluginId}' declares the privileged mount slot '{mount.ToString().ToLowerInvariant()}'; it can only be installed through the bundled host channel or signed by a config-trusted author.", new FurionReservedIdentityDenial(pluginId, FurionReservedIdentityDenial.ReservedMountSlot));

    /// <summary>
    /// 插件模块把宿主面管线服务注册进自有容器
    /// </summary>
    /// <remarks>
    /// 宿主面管线服务只在宿主根容器生效。
    /// 控制器请用 <see cref="FurionControllerAttribute" /> 加属性过滤器。
    /// 端点与中间件请用 <see cref="IFurionModulePipeline" />。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <param name="serviceType">被拒绝的服务类型</param>
    /// <returns>操作异常</returns>
    public static FurionPluginOperationException HostPipelineServiceForbidden(string pluginId, Type serviceType) => new(FurionDefaults.HostPipelineServiceForbiddenCode, $"Plugin '{pluginId}' attempted to register host pipeline service '{FurionTypeNames.Format(serviceType)}'. Host pipeline services (MVC, Razor, routing, authentication, authorization, health checks and CORS) are owned by the host root container and cannot be contributed by a plugin. Declare controllers with [FurionController] plus property filters, register endpoints and middleware through IFurionModulePipeline, and keep every other service in the plugin's own service collection.");

    /// <summary>
    /// 没有显式允许就安装低版本包
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="installedVersion">已经安装的版本</param>
    /// <returns>操作异常</returns>
    public static FurionPluginOperationException DowngradeDenied(string pluginId, string installedVersion) => new(FurionDefaults.PluginDowngradeDeniedCode, $"Plugin '{pluginId}' downgrade is denied. Installed version is {installedVersion}. Set AllowDowngrade to permit the operation.");

    /// <summary>
    /// 尝试卸载或禁用系统级插件而没有显式确认
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <returns>操作异常</returns>
    public static FurionPluginOperationException SystemProtected(string pluginId) => new(FurionDefaults.PluginSystemProtectedCode, $"Plugin '{pluginId}' is a system plugin. Set AllowSystem to confirm the operation.");

    /// <summary>
    /// 变更门控等待超时
    /// </summary>
    /// <param name="timeout">等待上限</param>
    /// <returns>操作异常</returns>
    public static FurionPluginOperationException ChangeGateBusy(TimeSpan timeout) => new(FurionDefaults.PluginChangeGateBusyCode, $"The plugin registry change gate was not acquired within {timeout.TotalSeconds:0.##}s; another management operation is still running or the registry is paused.");

    /// <summary>
    /// 重载未启用插件
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <returns>操作异常</returns>
    public static FurionPluginOperationException ReloadNotEnabled(string pluginId) => new(FurionDefaults.PluginReloadNotEnabledCode, $"Plugin '{pluginId}' is not enabled; only an enabled plugin can be reloaded.");

    /// <summary>
    /// 重载存在待重启项的插件
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <returns>操作异常</returns>
    public static FurionPluginOperationException ReloadPendingRestart(string pluginId) => new(FurionDefaults.PluginReloadPendingRestartCode, $"Plugin '{pluginId}' has a pending restart entry. Restart the host before reloading it.");

    /// <summary>
    /// 启用存在待重启项的插件
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="reason">待重启原因</param>
    /// <returns>操作异常</returns>
    public static FurionPluginOperationException EnablePendingRestart(string pluginId, string reason) => new(FurionDefaults.PluginEnablePendingRestartCode, $"Plugin '{pluginId}' has a pending restart entry ({reason}); restart the host before enabling it.");

    /// <summary>
    /// 激活完成后尝试注册运行时服务
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <returns>操作异常</returns>
    public static FurionPluginOperationException RuntimeRegistrationClosed(string pluginId) => new(FurionDefaults.PluginRuntimeRegistrationClosedCode, $"Plugin '{pluginId}' attempted runtime service registration after activation completed; restart the host to register again.");

    /// <summary>
    /// 跨插件解析非单例动态契约
    /// </summary>
    /// <remarks>
    /// 动态契约只有单例成立，取的是提供方实例，不复制。
    /// 作用域与瞬态属于提供方容器的本地生存期。
    /// 要按消费方各拿一份请改用 <see cref="Furion.DependencyInjection.FurionPerConsumerServiceExtensions.AddPerConsumer{TService}" />。
    /// </remarks>
    /// <param name="consumerPluginId">消费方插件标识</param>
    /// <param name="serviceType">服务类型</param>
    /// <param name="lifetime">提供方登记的生存期</param>
    /// <returns>操作异常</returns>
    public static FurionPluginOperationException CrossPluginLifetimeUnsupported(string consumerPluginId, Type serviceType, ServiceLifetime lifetime) => new(FurionDefaults.PluginCrossPluginLifetimeUnsupportedCode, $"Plugin '{consumerPluginId}' cannot resolve dynamic service '{serviceType}' from another plugin because its registered lifetime is {lifetime}; cross-plugin dynamic contracts must be registered as Singleton. Use AddPerConsumer for per-consumer instances or expose a Singleton facade.");

    /// <summary>
    /// 跨插件动态契约由多个插件提供
    /// </summary>
    /// <remarks>
    /// 同一契约只认一个提供方。
    /// 需要全部提供方实例时走聚合解析。
    /// </remarks>
    /// <param name="serviceType">服务类型</param>
    /// <param name="providerPluginIds">提供方插件标识清单</param>
    /// <returns>操作异常</returns>
    public static FurionPluginOperationException CrossPluginAmbiguous(Type serviceType, string[] providerPluginIds) => new(FurionDefaults.PluginCrossPluginAmbiguousCode, $"Dynamic service '{FurionTypeNames.Format(serviceType)}' is provided by multiple plugins ({string.Join(", ", providerPluginIds)}); resolve it through an explicit shared contract or a per-consumer registration. The aggregate resolution still returns every provider instance.");

    /// <summary>
    /// 插件动作引用的授权策略在宿主侧不可达
    /// </summary>
    /// <remarks>
    /// 插件容器里注册的授权策略对宿主授权中间件不可见。
    /// 宿主在启动阶段校验并失败。
    /// </remarks>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="controllerName">控制器名</param>
    /// <param name="actionName">动作名</param>
    /// <param name="policy">宿主侧不可达的策略名</param>
    /// <returns>操作异常</returns>
    public static FurionPluginOperationException ControllerAuthorizationPolicyMissing(string pluginId, string controllerName, string actionName, string policy) => new(FurionDefaults.PluginControllerAuthorizationPolicyMissingCode, $"Plugin '{pluginId}' controller action '{controllerName}.{actionName}' requires authorization policy '{policy}', but the host has no such policy. Register it on the host or use a permission short code.");

    /// <summary>
    /// 包完整性校验失败
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="file">校验不通过的文件名</param>
    /// <returns>操作异常</returns>
    public static FurionPluginOperationException IntegrityViolated(string pluginId, string file) => new(FurionDefaults.PluginIntegrityViolatedCode, $"Plugin '{pluginId}' file '{file}' failed package integrity verification.");

    /// <summary>
    /// 严格信任策略下安装未签名包
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <returns>操作异常</returns>
    public static FurionPluginOperationException TrustUnsigned(string pluginId) => new(FurionDefaults.PluginTrustUnsignedCode, $"Plugin '{pluginId}' is unsigned and the package trust policy is Strict. Sign the package with a trusted author key or set PackageTrustPolicy to Warn.");

    /// <summary>
    /// 严格信任策略下安装不受信作者签名的包
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="fingerprint">作者公钥指纹</param>
    /// <param name="signer">签名者署名</param>
    /// <returns>操作异常</returns>
    public static FurionPluginOperationException TrustUntrusted(string pluginId, string fingerprint, string signer) => new(FurionDefaults.PluginTrustUntrustedCode, $"Plugin '{pluginId}' is signed by an untrusted author. Fingerprint: {fingerprint}. Signer: {signer}. Approve the fingerprint via the administration surface to trust this author.", new FurionPackageTrustDenial(pluginId, fingerprint, signer));

    /// <summary>
    /// 受管装载程序集失败
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="fileName">程序集文件名</param>
    /// <returns>操作异常</returns>
    public static FurionPluginOperationException AssemblyLoadFailed(string pluginId, string fileName) => new(FurionDefaults.PluginAssemblyLoadFailedCode, $"Plugin '{pluginId}' failed to load assembly '{fileName}'.");

    /// <summary>
    /// 付费插件缺少宿主绑定许可
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <returns>操作异常</returns>
    public static FurionPluginOperationException LicenseMissing(string pluginId) => new(FurionDefaults.PluginLicenseMissingCode, $"Plugin '{pluginId}' is a paid plugin and requires a host-bound license issued by the official marketplace.");

    /// <summary>
    /// 付费插件许可无效
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="reason">许可无效的原因</param>
    /// <returns>操作异常</returns>
    public static FurionPluginOperationException LicenseInvalid(string pluginId, string reason) => new(FurionDefaults.PluginLicenseInvalidCode, $"Plugin '{pluginId}' license is invalid: {reason}");

    /// <summary>
    /// 根前端地址已被占用
    /// </summary>
    /// <param name="pluginId">占用地址的插件标识</param>
    /// <returns>操作异常</returns>
    public static FurionPluginOperationException RootMountOccupied(string pluginId) => new(FurionDefaults.PluginRootMountOccupiedCode, $"The root address is occupied by root frontend plugin '{pluginId}'. Uninstall or disable it first.");

    /// <summary>
    /// 管理控制台地址已被占用
    /// </summary>
    /// <param name="pluginId">占用地址的插件标识</param>
    /// <returns>操作异常</returns>
    public static FurionPluginOperationException AdminMountOccupied(string pluginId) => new(FurionDefaults.PluginAdminMountOccupiedCode, $"The admin console address is occupied by admin frontend plugin '{pluginId}'. Uninstall or disable it first.");

    /// <summary>
    /// 插件生命周期超过看门狗限时
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="phase">生命周期阶段</param>
    /// <param name="timeout">限时上限</param>
    /// <returns>操作异常</returns>
    public static FurionPluginOperationException WatchdogTimeout(string pluginId, string phase, TimeSpan timeout) => new(FurionDefaults.WatchdogTimeoutCode, $"Plugin '{pluginId}' {phase} exceeded the {timeout.TotalSeconds:0.##}s watchdog timeout and was abandoned.");

    /// <summary>
    /// 插件服务或能力激活抛出异常
    /// </summary>
    /// <remarks>
    /// 原始异常放在 <see cref="Exception.InnerException" /> 里。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <param name="phase">激活阶段</param>
    /// <param name="subject">被激活的服务或能力名称</param>
    /// <param name="innerException">插件代码抛出的原始异常</param>
    /// <returns>操作异常</returns>
    public static FurionPluginOperationException ActivationFailed(string pluginId, string phase, string subject, Exception innerException) => new(FurionDefaults.PluginActivationFailedCode, $"Plugin '{pluginId}' {phase} failed to activate '{subject}': {innerException.Message}", innerException);

    /// <summary>
    /// 插件根地址落点不可用
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="home">清单声明的落点</param>
    /// <param name="reason">失败说明</param>
    /// <returns>操作异常</returns>
    public static FurionPluginOperationException HomeUnresolved(string pluginId, string home, string reason) =>
        new(FurionDefaults.PluginActivationFailedCode,
            $"Plugin '{pluginId}' declares home '{home}' that cannot be used: {reason}. Fix the 'home' value in furion-plugin.json or add the target endpoint, then enable the plugin again.");

    /// <summary>
    /// 插件根地址来源冲突
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="reason">冲突说明</param>
    /// <returns>操作异常</returns>
    public static FurionPluginOperationException RootConflict(string pluginId, string reason) =>
        new(FurionDefaults.PluginActivationFailedCode,
            $"Plugin '{pluginId}' has more than one owner for its root address: {reason}. Keep exactly one of them or declare 'home' in furion-plugin.json to choose one.");

    /// <summary>
    /// 隔离态插件再次激活
    /// </summary>
    /// <remarks>
    /// 看门狗超时放弃的插件保留装载上下文到宿主重启。
    /// 隔离期再次激活会从同一目录装出第二份程序集。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <returns>操作异常</returns>
    public static FurionPluginOperationException ActivationQuarantined(string pluginId) => new(FurionDefaults.PluginActivationQuarantinedCode, $"Plugin '{pluginId}' was abandoned by the startup watchdog and stays quarantined until the host restarts; activating it again would load a second copy of its assemblies.");

    /// <summary>
    /// 进程型插件清单声明了被禁止的环境变量
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="variable">被拒绝的环境变量名</param>
    /// <returns>操作异常</returns>
    public static FurionPluginOperationException ProcessEnvironmentForbidden(string pluginId, string variable) => new(FurionDefaults.PluginProcessEnvironmentForbiddenCode, $"Plugin '{pluginId}' declares the forbidden environment variable '{variable}'. Instrumentation, native-loader, runtime-path and toolchain environment variables cannot be set from a plugin manifest.");

    /// <summary>
    /// 同一插件标识的进程已在运行
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <returns>操作异常</returns>
    public static FurionPluginOperationException ProcessAlreadyRunning(string pluginId) => new(FurionDefaults.PluginProcessAlreadyRunningCode, $"Plugin '{pluginId}' already has a running external process; stop it before starting another one.");

    /// <summary>
    /// 进程型插件启动失败
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="detail">失败细节</param>
    /// <returns>操作异常</returns>
    public static FurionPluginOperationException ProcessStartFailed(string pluginId, string detail) => new(FurionDefaults.PluginProcessStartFailedCode, $"Plugin '{pluginId}' external process failed to start: {detail}");

    /// <summary>
    /// 进程型插件健康就绪超时
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="timeoutSeconds">等待的上限秒数</param>
    /// <returns>操作异常</returns>
    public static FurionPluginOperationException ProcessUnhealthy(string pluginId, int timeoutSeconds) => new(FurionDefaults.PluginProcessUnhealthyCode, $"Plugin '{pluginId}' external process did not become healthy within {timeoutSeconds}s and was terminated.");

    /// <summary>
    /// 进程型插件意外退出
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="exitCode">退出码</param>
    /// <returns>操作异常</returns>
    public static FurionPluginOperationException ProcessUnexpectedExit(string pluginId, int exitCode) => new(FurionDefaults.PluginProcessUnexpectedExitCode, $"Plugin '{pluginId}' external process exited unexpectedly with code {exitCode}.");

    /// <summary>
    /// 运行时卸载、启用或禁用开发来源直载的插件
    /// </summary>
    /// <remarks>
    /// 开发模式插件随进程一起存活，运行时不能装卸。
    /// 要从 <see cref="FurionPluginHostOptions.DeveloperPaths" /> 移除后重启宿主。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <returns>操作异常</returns>
    public static FurionPluginOperationException DeveloperSourceNotManageable(string pluginId) => new(FurionDefaults.PluginDeveloperSourceNotManageableCode, $"Plugin '{pluginId}' is loaded directly from a developer source directory and follows the process lifecycle; it cannot be installed, uninstalled, enabled or disabled at runtime. Remove it from DeveloperPaths/{FurionDefaults.DeveloperPathsVariable} and restart the host.");
}
