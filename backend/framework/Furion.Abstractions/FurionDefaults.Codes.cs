// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion;

/// <summary>
/// 框架内置的默认值常量
/// </summary>
/// <remarks>
/// 本分部定义错误码与固定码常量。
/// </remarks>
public static partial class FurionDefaults
{
    /// <summary>
    /// 插件身份归属拒绝错误码
    /// </summary>
    /// <remarks>
    /// 插件点名解析别的插件身份时按这个码拒绝。
    /// </remarks>
    public const string PluginIdentityAttributionDeniedCode = "plugin.identity_attribution_denied";

    /// <summary>
    /// 插件未处理异常的错误码
    /// </summary>
    /// <remarks>
    /// 插件请求在响应开始写出前抛出未处理异常时按这个码回写。
    /// </remarks>
    public const string PluginUnhandledExceptionCode = "plugin.unhandled_exception";

    /// <summary>
    /// 插件看门狗超时错误码
    /// </summary>
    public const string WatchdogTimeoutCode = "plugin.watchdog_timeout";

    /// <summary>
    /// 插件激活失败错误码
    /// </summary>
    /// <remarks>
    /// 激活路径抛出非契约异常时用本码归因。
    /// </remarks>
    public const string PluginActivationFailedCode = "plugin.activation_failed";

    /// <summary>
    /// 隔离态插件再次激活被拒错误码
    /// </summary>
    /// <remarks>
    /// 看门狗超时放弃的插件在宿主重启前保持隔离，再次激活按本码拒绝。
    /// </remarks>
    public const string PluginActivationQuarantinedCode = "plugin.activation_quarantined";

    /// <summary>
    /// 插件重载失败错误码
    /// </summary>
    /// <remarks>
    /// 重载新版本装载或启动失败时用本码归因。
    /// </remarks>
    public const string PluginReloadFailedCode = "plugin.reload_failed";

    /// <summary>
    /// 插件卸载残留错误码
    /// </summary>
    /// <remarks>
    /// 卸载后仍有装载上下文未回收时用本码归因。
    /// </remarks>
    public const string PluginUnloadResidueCode = "plugin.unload_residue";

    /// <summary>
    /// 待清理任务放弃错误码
    /// </summary>
    /// <remarks>
    /// 待清理台账重试次数耗尽、转为人工处理时用本码归因。
    /// </remarks>
    public const string PluginCleanupAbandonedCode = "plugin.cleanup_abandoned";

    /// <summary>
    /// 插件登记宿主面服务不会生效的告警码
    /// </summary>
    /// <remarks>
    /// 宿主面服务指只在宿主根容器生效的服务。
    /// 本码不抛异常，只写入事件与日志归因。
    /// </remarks>
    public const string PluginHostSurfaceRegistrationIgnoredCode = "plugin.host_surface_registration_ignored";

    /// <summary>
    /// 保留身份被强制放行错误码
    /// </summary>
    /// <remarks>
    /// 安装参数显式覆盖保留标识检查时用本码归因。
    /// </remarks>
    public const string PluginReservedIdentityOverriddenCode = "plugin.reserved_identity_overridden";

    /// <summary>
    /// 看门狗放弃观察错误码
    /// </summary>
    /// <remarks>
    /// 放弃观察的调用最终结束时用本码归因。
    /// </remarks>
    public const string WatchdogAbandonedCode = "plugin.watchdog_abandoned";

    /// <summary>
    /// 插件注册宿主面管线服务错误码
    /// </summary>
    /// <remarks>
    /// 插件模块把 MVC、路由、认证等宿主面服务注册进自有容器时用本码归因。
    /// </remarks>
    public const string HostPipelineServiceForbiddenCode = "plugin.host_pipeline_service_forbidden";

    /// <summary>
    /// 严格信任策略下没有任何受信作者时的告警码
    /// </summary>
    /// <remarks>
    /// 信任策略为 <c>Strict</c>、未装配受信库且宿主非开发模式时，市场与上传来源的新装包被拒。
    /// 随宿主分发通道的包按通道信任安装，不受自锁影响。
    /// 本码不抛异常，只写入日志归因。
    /// </remarks>
    public const string PluginTrustSelfLockCode = "plugin.trust_self_lock";

    /// <summary>
    /// 进程型插件意外退出错误码
    /// </summary>
    /// <remarks>
    /// 外部进程退出时用本码归因。
    /// </remarks>
    public const string PluginProcessUnexpectedExitCode = "plugin.process_unexpected_exit";

    /// <summary>
    /// 大脑自身不可卸载错误码
    /// </summary>
    public const string PluginFurionNotRemovableCode = "plugin.furion_not_removable";

    /// <summary>
    /// 插件标识被保留错误码
    /// </summary>
    public const string PluginIdReservedCode = "plugin.id_reserved";

    /// <summary>
    /// 声明式端点静态文件缺失错误码
    /// </summary>
    public const string PluginStaticContentNotFoundCode = "plugin.static_content_not_found";

    /// <summary>
    /// 声明式端点参数绑定失败错误码
    /// </summary>
    public const string PluginEndpointInvalidRequestCode = "plugin.endpoint.invalid_request";

    /// <summary>
    /// 插件降级被拒错误码
    /// </summary>
    public const string PluginDowngradeDeniedCode = "plugin.downgrade_denied";

    /// <summary>
    /// 系统插件受保护错误码
    /// </summary>
    public const string PluginSystemProtectedCode = "plugin.system_protected";

    /// <summary>
    /// 插件未启用时不能重载错误码
    /// </summary>
    public const string PluginReloadNotEnabledCode = "plugin.reload_not_enabled";

    /// <summary>
    /// 插件存在待重启项时不能重载错误码
    /// </summary>
    public const string PluginReloadPendingRestartCode = "plugin.reload_pending_restart";

    /// <summary>
    /// 插件存在待重启项时不能启用错误码
    /// </summary>
    public const string PluginEnablePendingRestartCode = "plugin.enable_pending_restart";

    /// <summary>
    /// 插件管理变更门控重入错误码
    /// </summary>
    public const string PluginAdministrationReentrantCode = "plugin.administration_reentrant";

    /// <summary>
    /// 共享契约程序集缺失错误码
    /// </summary>
    public const string PluginContractMissingCode = "plugin.contract_missing";

    /// <summary>
    /// 共享契约程序集已变更错误码
    /// </summary>
    public const string PluginContractIncompatibleCode = "plugin.contract_incompatible";

    /// <summary>
    /// 插件记录存储不可读错误码
    /// </summary>
    public const string PluginStoreUnreadableCode = "plugin.store_unreadable";

    /// <summary>
    /// 宿主启动时安全拒绝错误码
    /// </summary>
    public const string BrainStartupRefusedCode = "brain.startup_refused_unsafe_defaults";

    /// <summary>
    /// 插件变更门控等待超时错误码
    /// </summary>
    public const string PluginChangeGateBusyCode = "plugin.change_gate_busy";

    /// <summary>
    /// 激活后运行期注册已关闭错误码
    /// </summary>
    public const string PluginRuntimeRegistrationClosedCode = "plugin.runtime_registration_closed";

    /// <summary>
    /// 插件控制器授权策略缺失错误码
    /// </summary>
    /// <remarks>
    /// 插件动作引用的授权策略在宿主侧不可达时按本码归因。
    /// </remarks>
    public const string PluginControllerAuthorizationPolicyMissingCode = "plugin.controller.authorization_policy_missing";

    /// <summary>
    /// 跨插件动态契约多提供方错误码
    /// </summary>
    /// <remarks>
    /// 同一动态契约由多个插件提供且不是框架标记类型时按本码归因。
    /// </remarks>
    public const string PluginCrossPluginAmbiguousCode = "plugin.cross_plugin_ambiguous";

    /// <summary>
    /// 跨插件动态契约生存期不受支持错误码
    /// </summary>
    public const string PluginCrossPluginLifetimeUnsupportedCode = "plugin.cross_plugin_lifetime_unsupported";

    /// <summary>
    /// 包完整性校验失败错误码
    /// </summary>
    public const string PluginIntegrityViolatedCode = "plugin.integrity_violated";

    /// <summary>
    /// 严格信任策略下安装未签名包错误码
    /// </summary>
    public const string PluginTrustUnsignedCode = "plugin.trust_unsigned";

    /// <summary>
    /// 严格信任策略下安装不受信作者签名包错误码
    /// </summary>
    public const string PluginTrustUntrustedCode = "plugin.trust_untrusted";

    /// <summary>
    /// 插件程序集装载失败错误码
    /// </summary>
    public const string PluginAssemblyLoadFailedCode = "plugin.assembly_load_failed";

    /// <summary>
    /// 付费插件缺少宿主绑定许可错误码
    /// </summary>
    public const string PluginLicenseMissingCode = "plugin.license_missing";

    /// <summary>
    /// 付费插件许可无效错误码
    /// </summary>
    public const string PluginLicenseInvalidCode = "plugin.license_invalid";

    /// <summary>
    /// 根前端地址被占用错误码
    /// </summary>
    public const string PluginRootMountOccupiedCode = "plugin.root_mount_occupied";

    /// <summary>
    /// 管理控制台地址被占用错误码
    /// </summary>
    public const string PluginAdminMountOccupiedCode = "plugin.admin_mount_occupied";

    /// <summary>
    /// 同一插件进程已在运行时再次启动错误码
    /// </summary>
    public const string PluginProcessAlreadyRunningCode = "plugin.process_already_running";

    /// <summary>
    /// 进程型插件清单含禁止的环境变量错误码
    /// </summary>
    public const string PluginProcessEnvironmentForbiddenCode = "plugin.process_environment_forbidden";

    /// <summary>
    /// 进程启动失败错误码
    /// </summary>
    public const string PluginProcessStartFailedCode = "plugin.process_start_failed";

    /// <summary>
    /// 进程型插件健康就绪超时错误码
    /// </summary>
    public const string PluginProcessUnhealthyCode = "plugin.process_unhealthy";

    /// <summary>
    /// 进程型插件反向代理转发失败错误码
    /// </summary>
    public const string PluginProcessProxyFailedCode = "plugin.process_proxy_failed";

    /// <summary>
    /// 进程型插件反向代理等待响应头超时错误码
    /// </summary>
    public const string PluginProcessProxyTimeoutCode = "plugin.process_proxy_timeout";

    /// <summary>
    /// 反向代理不支持 WebSocket 升级错误码
    /// </summary>
    public const string PluginProcessProxyWebSocketUnsupportedCode = "plugin.process_proxy_websocket_unsupported";

    /// <summary>
    /// 开发来源插件运行期不可装卸错误码
    /// </summary>
    public const string PluginDeveloperSourceNotManageableCode = "plugin.developer_source_not_manageable";

    /// <summary>
    /// 自动发现声明装配失败错误码
    /// </summary>
    public const string DiscoveryDeclarationFailedCode = "discovery.declaration_failed";

    /// <summary>
    /// 租户解析不可用错误码
    /// </summary>
    /// <remarks>
    /// 租户解析器挂死或抛出非域异常时失败关闭，绝不静默降级到无租户。
    /// </remarks>
    public const string TenantUnavailableCode = "tenant.unavailable";

    /// <summary>
    /// 原生控制器路由冲突错误码
    /// </summary>
    /// <remarks>
    /// 同一程序集内两个控制器经类名尾缀剥离落到同一路由段时直接失败。
    /// </remarks>
    public const string ControllerRouteConflictCode = "route.controller_conflict";

    /// <summary>
    /// 插件运行期端点路由前缀冲突错误码
    /// </summary>
    /// <remarks>
    /// 运行期映射端点的 <c>pattern</c> 已自带插件路由前缀时直接失败。
    /// </remarks>
    public const string PluginRoutePrefixConflictCode = "route.prefix_conflict";

    /// <summary>
    /// 插件运行期端点映射冲突错误码
    /// </summary>
    /// <remarks>
    /// 同一插件以同一 HTTP 方法重复映射同一完整路径时直接失败。
    /// </remarks>
    public const string PluginRouteMappingConflictCode = "route.mapping_conflict";

    /// <summary>
    /// 受管重启已有进行中的错误码
    /// </summary>
    public const string HostRestartInProgressCode = "host.restart_in_progress";

    /// <summary>
    /// 受管重启交接已提交但就绪未确认的错误码
    /// </summary>
    public const string HostRestartHandoverCommittedCode = "host.restart_handover_committed";

    /// <summary>
    /// 受管重启未交接失败的错误码
    /// </summary>
    public const string HostRestartFailedCode = "host.restart_failed";

    /// <summary>
    /// 插件包源配置非法错误码
    /// </summary>
    public const string PluginFeedInvalidSourceCode = "plugin.feed.invalid_source";

    /// <summary>
    /// 插件包源不存在错误码
    /// </summary>
    public const string PluginFeedSourceNotFoundCode = "plugin.feed.source_not_found";

    /// <summary>
    /// 插件包源不可达错误码
    /// </summary>
    public const string PluginFeedUnreachableCode = "plugin.feed.unreachable";

    /// <summary>
    /// 插件包源协议内容非法错误码
    /// </summary>
    public const string PluginFeedProtocolInvalidCode = "plugin.feed.protocol_invalid";

    /// <summary>
    /// 插件包源中没有指定包或版本错误码
    /// </summary>
    public const string PluginFeedPackageNotFoundCode = "plugin.feed.package_not_found";

    /// <summary>
    /// 插件包源返回的包内容不合法错误码
    /// </summary>
    public const string PluginFeedPackageInvalidCode = "plugin.feed.package_invalid";
}
