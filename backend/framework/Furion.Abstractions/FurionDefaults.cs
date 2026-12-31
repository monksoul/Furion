// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion;

/// <summary>
/// 框架内置的默认值常量
/// </summary>
/// <remarks>
/// 集中定义默认配置节名、默认上限、默认限时与错误码。
/// 改这些默认值会影响所有未显式配置的宿主。
/// </remarks>
public static partial class FurionDefaults
{
    /// <summary>
    /// 大脑自身的插件标识
    /// </summary>
    public const string BrainId = "furion";

    /// <summary>
    /// 插件包大小默认上限，100 MiB
    /// </summary>
    /// <remarks>
    /// 宿主与客户端上传护栏共用同一语义值，客户端护栏不随宿主配置变化。
    /// </remarks>
    internal static readonly long DefaultMaxPackageSizeBytes = 100L * 1024 * 1024;

    /// <summary>
    /// 插件 HTTP 调用默认基地址
    /// </summary>
    public const string DefaultEndpointClientBaseUrl = "http://localhost";

    /// <summary>
    /// 官方插件标识前缀
    /// </summary>
    /// <remarks>
    /// 官方插件命名空间，只有随宿主分发或配置里的受信签名作者能占用。
    /// 市场、接口与宿主直装一律拒绝。
    /// </remarks>
    public const string OfficialIdPrefix = "furion-";

    /// <summary>
    /// 默认 HTTP 路由前缀
    /// </summary>
    /// <remarks>
    /// 可被 <see cref="FurionOptions.RoutePrefix" /> 覆盖。
    /// </remarks>
    public const string RoutePrefix = "/furion";

    /// <summary>
    /// 固定进程插件路由段
    /// </summary>
    /// <remarks>
    /// <c>mountAt</c> 为 <c>fixed</c> 的进程插件在统一前缀下多一个保留段。
    /// 默认 /furion/-/{插件标识}，随 <see cref="RoutePrefix" /> 一起移动。
    /// </remarks>
    internal const string FixedProcessMountSegment = "-";

    /// <summary>
    /// 约定 HTTP API 前缀
    /// </summary>
    /// <remarks>
    /// 这个前缀下的请求直接返回接口数据，不回退前端页面。
    /// </remarks>
    public const string ApiRoutePrefix = "/api";

    /// <summary>
    /// 统一认证入口在大脑路由前缀下独占的路由段
    /// </summary>
    /// <remarks>
    /// 登录、当前用户、令牌刷新与第三方登录端点都挂在这个段下，路径形如 /furion/auth/me。
    /// </remarks>
    internal const string AuthenticationRouteSegment = "auth";

    /// <summary>
    /// 拼接认证端点路径
    /// </summary>
    /// <param name="routePrefix">宿主路由前缀，例如 /furion</param>
    /// <param name="suffix">认证段之后的部分，例如 /me，默认空表示认证段本身</param>
    /// <returns>形如 /furion/auth/me 的路径</returns>
    internal static string AuthenticationPath(string routePrefix, string suffix = "")
        => routePrefix + "/" + AuthenticationRouteSegment + suffix;

    /// <summary>
    /// 大脑在路由前缀下独占的路由段
    /// </summary>
    /// <remarks>
    /// 普通插件公开前缀默认 /furion/{插件标识}。
    /// 插件标识与这些段同名时与大脑自有端点冲突，装包期即拒绝。
    /// </remarks>
    internal static readonly string[] ReservedRouteSegments = [AuthenticationRouteSegment, FixedProcessMountSegment];

    /// <summary>
    /// 插件端点区分同名动作的路由值名
    /// </summary>
    /// <remarks>
    /// 值为 <c>Furion.Plugin.Id</c>，由大脑在控制器动作、Razor 页面登记与链接生成时写入。
    /// 插件作者不写它。
    /// </remarks>
    internal const string PluginRouteValueName = "Furion.Plugin.Id";

    /// <summary>
    /// 插件端点默认授权策略名
    /// </summary>
    /// <remarks>
    /// 端点需显式声明 <c>[Authorize]</c> 或 <c>[FurionPermission]</c> 才挂本策略。
    /// 控制器与最小 API 端点的默认极性由宿主后备策略决定，未设后备策略时匿名可达。
    /// 清单声明式端点未声明 <c>anonymous</c> 时一律要求登录并挂本策略，与宿主后备策略无关。
    /// </remarks>
    public const string FurionPolicyName = "Furion";

    /// <summary>
    /// 按客户端 IP 固定窗口限流的策略名
    /// </summary>
    /// <remarks>
    /// 默认每分钟最多 10 次，超限返回 429。
    /// 仅宿主内部端点声明 <c>EnableRateLimiting</c> 特性并引用本常量时启用。
    /// </remarks>
    internal const string IpRateLimitPolicy = "furion-ip-fixed";

    /// <summary>
    /// 刷新令牌端点 IP 固定窗口限流策略名
    /// </summary>
    /// <remarks>
    /// 默认每分钟最多 60 次，超限返回 429。
    /// 刷新令牌端点独立计额，不占用登录额度。
    /// </remarks>
    internal const string RefreshRateLimitPolicy = "furion-refresh";

    /// <summary>
    /// 插件预编译视图的应用相对路径根
    /// </summary>
    /// <remarks>
    /// 插件视图放在 /Plugins/{插件标识}/Views/ 下，与宿主视图隔离。
    /// </remarks>
    internal const string PluginViewRoot = "/Plugins";

    /// <summary>
    /// 插件 HTTP 命名客户端
    /// </summary>
    public const string PluginEndpointClientName = "furion-http";

    /// <summary>
    /// 插件包源 HTTP 命名客户端
    /// </summary>
    internal const string PluginFeedHttpClientName = "furion-feed";

    /// <summary>
    /// 插件清单文件名
    /// </summary>
    /// <remarks>
    /// 位于插件包根目录。
    /// </remarks>
    public const string ManifestFileName = "furion-plugin.json";

    /// <summary>
    /// 清单多语言覆盖文件名前缀
    /// </summary>
    /// <remarks>
    /// 覆盖文件名是本前缀加文化名再加 .json，与基清单放在同一目录。
    /// </remarks>
    public static readonly string ManifestLocalizationPrefix = Path.GetFileNameWithoutExtension(ManifestFileName) + ".";

    /// <summary>
    /// 插件包文件扩展名
    /// </summary>
    /// <remarks>
    /// 官方分发后缀，包容器为标准 zip，与扩展名无关。
    /// </remarks>
    public const string PluginPackageExtension = ".fpkg";

    /// <summary>
    /// 插件包 MIME 类型
    /// </summary>
    /// <remarks>
    /// 仅市场与下载层使用，大脑不依赖 MIME 验包。
    /// </remarks>
    public const string PluginPackageMimeType = "application/vnd.furion.plugin+zip";

    /// <summary>
    /// 清单 <c>extensions</c> 最大条目数
    /// </summary>
    public static readonly int MaxManifestExtensionEntries = 32;

    /// <summary>
    /// 清单单个 <c>extension</c> 值的 UTF-8 字节上限
    /// </summary>
    public static readonly int MaxManifestExtensionValueBytes = 8 * 1024;

    /// <summary>
    /// 清单 <c>extensions</c> 整体 UTF-8 字节上限
    /// </summary>
    public static readonly int MaxManifestExtensionsTotalBytes = 32 * 1024;

    /// <summary>
    /// 清单 <c>administrationContracts</c> 最大条目数
    /// </summary>
    public static readonly int MaxManifestAdministrationContracts = 64;

    /// <summary>
    /// 清单 <c>tags</c> 最大条目数
    /// </summary>
    public static readonly int MaxManifestTags = 32;

    /// <summary>
    /// 清单单个 <c>tags</c> 元素的字符数上限
    /// </summary>
    public static readonly int MaxManifestTagLength = 64;

    /// <summary>
    /// 外部登录防伪绑定 Cookie 名
    /// </summary>
    /// <remarks>
    /// 挑战开始时写入浏览器，回调时核对并删除。
    /// </remarks>
    internal const string ExternalLoginBindingCookieName = "furion-oauth-binding";

    /// <summary>
    /// 进程型插件通道令牌请求头名
    /// </summary>
    /// <remarks>
    /// 事件桥、停止钩子与反向代理三条通道都带这个请求头。
    /// 子进程据此鉴别请求来自宿主，拒绝同机其他进程冒充。
    /// 健康探针不发送令牌，只发随机挑战由子进程用令牌计算回执。
    /// </remarks>
    public const string PluginChannelTokenHeader = "X-Furion-Plugin-Token";

    /// <summary>
    /// 进程型插件健康挑战请求头名
    /// </summary>
    /// <remarks>
    /// 健康探针每次发送新的随机挑战，子进程用通道令牌计算 HMAC-SHA256 回执。
    /// 占位进程看得到挑战但看不到令牌，答不出回执。
    /// </remarks>
    public const string PluginChannelChallengeHeader = "X-Furion-Plugin-Challenge";

    /// <summary>
    /// 进程型插件健康挑战回执请求头名
    /// </summary>
    public const string PluginChannelChallengeResponseHeader = "X-Furion-Plugin-Challenge-Response";

    /// <summary>
    /// 进程型插件健康挑战请求头名环境变量名
    /// </summary>
    public const string PluginChannelChallengeHeaderVariable = "FURION_PLUGIN_CHALLENGE_HEADER";

    /// <summary>
    /// 进程型插件健康挑战回执请求头名环境变量名
    /// </summary>
    public const string PluginChannelChallengeResponseHeaderVariable = "FURION_PLUGIN_CHALLENGE_RESPONSE_HEADER";

    /// <summary>
    /// 进程型插件通道令牌环境变量名
    /// </summary>
    public const string PluginChannelTokenVariable = "FURION_PLUGIN_TOKEN";

    /// <summary>
    /// 进程型插件通道令牌请求头名环境变量名
    /// </summary>
    /// <remarks>
    /// 宿主把请求头名一并交给子进程，子进程无需硬编码协议常量也无需引用契约程序集。
    /// </remarks>
    public const string PluginChannelTokenHeaderVariable = "FURION_PLUGIN_TOKEN_HEADER";

    /// <summary>
    /// 禁用后待重启
    /// </summary>
    public const string PendingRestartReasonDisable = "disable";

    /// <summary>
    /// 热卸载当场未回收，待重启彻底清理
    /// </summary>
    /// <remarks>
    /// 插件路由已下线，宿主重启后清理。
    /// </remarks>
    public const string PendingRestartReasonUnload = "unload";

    /// <summary>
    /// 升级后待重启应用新副本
    /// </summary>
    /// <remarks>
    /// 旧版继续运行，宿主重启后自动应用新副本，无需用户重新发起升级。
    /// </remarks>
    public const string PendingRestartReasonUpgrade = "upgrade";

    /// <summary>
    /// 共享契约程序集版本已变，待重启装载新契约
    /// </summary>
    /// <remarks>
    /// 契约程序集不能热替换，宿主重启时重新装载磁盘上的新版本。
    /// </remarks>
    public const string PendingRestartReasonContract = "contract";

    /// <summary>
    /// 开发模式插件目录环境变量名
    /// </summary>
    /// <remarks>
    /// 值为多个目录路径，用平台路径分隔符隔开。
    /// 只在开发环境或附加调试器时生效，生产环境忽略。
    /// </remarks>
    public const string DeveloperPathsVariable = "FURION_DEVELOPER_PLUGINS";

    /// <summary>
    /// 自重启新实例等待端口释放的环境变量名
    /// </summary>
    /// <remarks>
    /// 受管自重启拉起的新实例携带本变量，值即等待毫秒数。
    /// </remarks>
    public const string RestartWaitVariable = "FURION_SELF_RESTART_WAIT_MS";

    /// <summary>
    /// 大脑宿主配置节名
    /// </summary>
    /// <remarks>
    /// 宿主配置总线下的大脑专属节，<c>AddFurion</c> 从本节绑定 <see cref="FurionOptions" />。
    /// </remarks>
    public const string ConfigurationSectionName = "Furion";

    /// <summary>
    /// 宿主日志配置节名
    /// </summary>
    /// <remarks>
    /// 模块上下文共享日志按本节读取宿主日志配置。
    /// </remarks>
    public const string LoggingConfigurationSectionName = "Logging";

    /// <summary>
    /// 插件宿主配置节前缀
    /// </summary>
    /// <remarks>
    /// 插件专属节路径是前缀拼接插件标识，宿主按节覆盖插件选项。
    /// </remarks>
    public const string PluginsConfigurationSectionPrefix = "Furion:Plugins:";

    /// <summary>
    /// 前端脚本注入配置节
    /// </summary>
    /// <remarks>
    /// 配置节内每个子项是一条脚本注入项，写到运行时配置后立即生效。
    /// </remarks>
    public const string FrontendScriptsConfigurationSection = "Furion:Frontend:Scripts";

    /// <summary>
    /// 前端脚本注入项最大条数
    /// </summary>
    internal static readonly int MaxFrontendScripts = 32;

    /// <summary>
    /// 单条前端脚本标题最大字符数
    /// </summary>
    internal static readonly int MaxFrontendScriptTitleLength = 128;

    /// <summary>
    /// 单条前端脚本内容最大字符数
    /// </summary>
    internal static readonly int MaxFrontendScriptContentLength = 16 * 1024;

    /// <summary>
    /// 前端脚本内容合计最大字符数
    /// </summary>
    internal static readonly int MaxFrontendScriptsTotalLength = 64 * 1024;

    /// <summary>
    /// 日志消息最大字符数
    /// </summary>
    /// <remarks>
    /// 日志缓冲写入时超过该长度的消息会被截断，读写双方以本常量为准。
    /// </remarks>
    internal static readonly int LogMessageMaxChars = 2 * 1024;

    /// <summary>
    /// 日志异常文本最大字符数
    /// </summary>
    /// <remarks>
    /// 日志缓冲写入时超过该长度的异常文本会被截断，读写双方以本常量为准。
    /// </remarks>
    internal static readonly int LogExceptionMaxChars = 4 * 1024;

    /// <summary>
    /// 运行时配置键最大长度
    /// </summary>
    /// <remarks>
    /// 配置键全路径长度上限，超限按非法键拒绝，错误码 <c>configuration.invalid_key</c>。
    /// </remarks>
    internal static readonly int MaxConfigurationKeyLength = 512;

    /// <summary>
    /// 插件配置 JSON 文档最大字符数
    /// </summary>
    /// <remarks>
    /// 整份文档的字符数上限，超限按非法请求拒绝，错误码 <c>configuration.invalid_request</c>。
    /// </remarks>
    public static readonly int MaxPluginConfigurationDocumentLength = 64 * 1024;

    /// <summary>
    /// 插件配置 JSON 文档最大嵌套层数
    /// </summary>
    /// <remarks>
    /// 对象与数组合计的嵌套层数上限，超限按非法请求拒绝，错误码 <c>configuration.invalid_request</c>。
    /// </remarks>
    internal static readonly int MaxPluginConfigurationDepth = 32;

    /// <summary>
    /// 插件启动限时默认值
    /// </summary>
    /// <remarks>
    /// 对应 <see cref="FurionPluginHostOptions.StartupTimeout" />，未配置时按本值。
    /// </remarks>
    internal static readonly TimeSpan PluginStartupTimeout = TimeSpan.FromSeconds(30);

    /// <summary>
    /// 插件停止限时默认值
    /// </summary>
    /// <remarks>
    /// <see cref="FurionPluginHostOptions.ShutdownTimeout" /> 与受管资源释放限时的共用默认。
    /// </remarks>
    internal static readonly TimeSpan PluginShutdownTimeout = TimeSpan.FromSeconds(15);

    /// <summary>
    /// 请求级插件作用域释放限时默认值
    /// </summary>
    /// <remarks>
    /// 请求收尾只做尽力释放，单个请求的作用域释放按本值限时，不拖住响应结束。
    /// </remarks>
    internal static readonly TimeSpan PluginRequestDisposeTimeout = TimeSpan.FromSeconds(2);

    /// <summary>
    /// 插件端点调用限时默认值
    /// </summary>
    /// <remarks>
    /// 对应 <see cref="FurionPluginCallOptions.InvocationTimeout" />，未配置时按本值。
    /// </remarks>
    internal static readonly TimeSpan PluginInvocationTimeout = TimeSpan.FromSeconds(30);

    /// <summary>
    /// 等待同插件生命周期闸门的额外余量
    /// </summary>
    /// <remarks>
    /// 与插件停止限时相加作为等待上限，同插件的激活或停用串行等待不会无界。
    /// </remarks>
    internal static readonly TimeSpan DeactivationGateWaitMargin = TimeSpan.FromSeconds(30);
}
