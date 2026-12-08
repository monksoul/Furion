// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion;

/// <summary>
/// 大脑配置选项
/// </summary>
/// <remarks>
/// 插件目录、超时、限流与观测面的默认取值。
/// 配置节 <c>Furion</c>，具体分组见各分组属性。
/// </remarks>
public sealed class FurionOptions
{
    /// <summary>
    /// 统一路由前缀，默认 /furion
    /// </summary>
    /// <remarks>
    /// 普通插件挂在路由前缀/{插件标识} 下，管理槽挂在路由前缀下。
    /// 不接受主机根 /，根槽只能由清单声明 <c>mountAt</c> 为 <c>root</c> 且宿主放行。
    /// 末尾斜杠会被去掉。
    /// </remarks>
    /// <exception cref="ArgumentException">前缀为空、为主机根、含非法字符或占用 /api 时抛出</exception>
    /// <exception cref="NotSupportedException">选项已冻结后赋值时抛出</exception>
    public string RoutePrefix
    {
        get;
        set
        {
            ThrowIfFrozen();
            field = NormalizeRoutePrefix(value);
        }
    } = FurionDefaults.RoutePrefix;

    /// <summary>
    /// 插件宿主分组选项
    /// </summary>
    /// <remarks>
    /// 目录、包信任、开发来源、生命周期与健康检查的配置面。
    /// 配置节 <c>Furion:PluginHost</c>。
    /// </remarks>
    /// <exception cref="NotSupportedException">选项已冻结后赋值时抛出</exception>
    /// <exception cref="ArgumentNullException">分组选项为空时抛出</exception>
    public FurionPluginHostOptions PluginHost
    {
        get => _pluginHost;
        set
        {
            ThrowIfFrozen();
            ArgumentNullException.ThrowIfNull(value, nameof(PluginHost));
            _pluginHost = value;
        }
    }

    /// <summary>
    /// 插件宿主分组选项的存储字段
    /// </summary>
    private FurionPluginHostOptions _pluginHost = new();

    /// <summary>
    /// 缓存驱逐选项
    /// </summary>
    /// <remarks>
    /// 插件卸载时清理宿主静态缓存的配置面。
    /// 含总开关、逐条关闭的规则与第三方静态缓存清扫目标。
    /// 配置节 <c>Furion:CacheEviction</c>。
    /// </remarks>
    /// <exception cref="ArgumentNullException">赋值为空时抛出</exception>
    /// <exception cref="NotSupportedException">选项已冻结后赋值时抛出</exception>
    public FurionCacheEvictionOptions CacheEviction
    {
        get => _cacheEviction;
        set
        {
            ThrowIfFrozen();
            ArgumentNullException.ThrowIfNull(value);
            _cacheEviction = value;
        }
    }

    /// <summary>
    /// 缓存驱逐选项的存储字段
    /// </summary>
    private FurionCacheEvictionOptions _cacheEviction = new();

    /// <summary>
    /// 请求安全分组选项
    /// </summary>
    /// <remarks>
    /// 请求签名与限流的配置面。
    /// 配置节 <c>Furion:RequestSecurity</c>。
    /// </remarks>
    /// <exception cref="NotSupportedException">选项已冻结后赋值时抛出</exception>
    /// <exception cref="ArgumentNullException">分组选项为空时抛出</exception>
    public FurionRequestSecurityOptions RequestSecurity
    {
        get => _requestSecurity;
        set
        {
            ThrowIfFrozen();
            ArgumentNullException.ThrowIfNull(value, nameof(RequestSecurity));
            _requestSecurity = value;
        }
    }

    /// <summary>
    /// 请求安全分组选项的存储字段
    /// </summary>
    private FurionRequestSecurityOptions _requestSecurity = new();

    /// <summary>
    /// 插件互调分组选项
    /// </summary>
    /// <remarks>
    /// 端点客户端、调用限时与调用深度的配置面。
    /// 配置节 <c>Furion:PluginCall</c>。
    /// </remarks>
    /// <exception cref="NotSupportedException">选项已冻结后赋值时抛出</exception>
    /// <exception cref="ArgumentNullException">分组选项为空时抛出</exception>
    public FurionPluginCallOptions PluginCall
    {
        get => _pluginCall;
        set
        {
            ThrowIfFrozen();
            ArgumentNullException.ThrowIfNull(value, nameof(PluginCall));
            _pluginCall = value;
        }
    }

    /// <summary>
    /// 插件互调分组选项的存储字段
    /// </summary>
    private FurionPluginCallOptions _pluginCall = new();

    /// <summary>
    /// 观测分组选项
    /// </summary>
    /// <remarks>
    /// 事件与日志缓冲、日志采集与启动横幅的配置面。
    /// 配置节 <c>Furion:Observability</c>。
    /// </remarks>
    /// <exception cref="NotSupportedException">选项已冻结后赋值时抛出</exception>
    /// <exception cref="ArgumentNullException">分组选项为空时抛出</exception>
    public FurionObservabilityOptions Observability
    {
        get => _observability;
        set
        {
            ThrowIfFrozen();
            ArgumentNullException.ThrowIfNull(value, nameof(Observability));
            _observability = value;
        }
    }

    /// <summary>
    /// 观测分组选项的存储字段
    /// </summary>
    private FurionObservabilityOptions _observability = new();

    /// <summary>
    /// Furion 控制器选项
    /// </summary>
    /// <remarks>
    /// 谓词映射表、默认谓词与路由模板的配置面。
    /// </remarks>
    /// <exception cref="NotSupportedException">选项已冻结后赋值时抛出</exception>
    /// <exception cref="ArgumentNullException">分组选项为空时抛出</exception>
    public FurionControllerOptions Controllers
    {
        get => _controllers;
        set
        {
            ThrowIfFrozen();
            ArgumentNullException.ThrowIfNull(value, nameof(Controllers));
            _controllers = value;
        }
    }

    /// <summary>
    /// Furion 控制器选项的存储字段
    /// </summary>
    private FurionControllerOptions _controllers = new();

    /// <summary>
    /// 模块选项
    /// </summary>
    /// <remarks>
    /// 模块发现与装配顺序的配置面，含额外扫描程序集与顺序日志开关。
    /// 配置节 <c>Furion:Modules</c>。
    /// </remarks>
    /// <exception cref="NotSupportedException">选项已冻结后赋值时抛出</exception>
    /// <exception cref="ArgumentNullException">分组选项为空时抛出</exception>
    public FurionModuleOptions Modules
    {
        get => _modules;
        set
        {
            ThrowIfFrozen();
            ArgumentNullException.ThrowIfNull(value, nameof(Modules));
            _modules = value;
        }
    }

    /// <summary>
    /// 模块选项的存储字段
    /// </summary>
    private FurionModuleOptions _modules = new();

    /// <summary>
    /// 安全选项
    /// </summary>
    /// <remarks>
    /// 控制插件端点与 hub 是否默认要求登录。
    /// 配置节 <c>Furion:Security</c>。
    /// </remarks>
    /// <exception cref="NotSupportedException">选项已冻结后赋值时抛出</exception>
    /// <exception cref="ArgumentNullException">分组选项为空时抛出</exception>
    public FurionSecurityOptions Security
    {
        get => _security;
        set
        {
            ThrowIfFrozen();
            ArgumentNullException.ThrowIfNull(value, nameof(Security));
            _security = value;
        }
    }

    /// <summary>
    /// 安全选项的存储字段
    /// </summary>
    private FurionSecurityOptions _security = new();

    /// <summary>
    /// 宿主生命周期选项
    /// </summary>
    /// <remarks>
    /// 受管重启的启动、准备、就绪信号与旧实例退出等待预算。
    /// 配置节 <c>Furion:HostLifecycle</c>。
    /// </remarks>
    /// <exception cref="NotSupportedException">选项已冻结后赋值时抛出</exception>
    /// <exception cref="ArgumentNullException">分组选项为空时抛出</exception>
    public FurionHostLifecycleOptions HostLifecycle
    {
        get => _hostLifecycle;
        set
        {
            ThrowIfFrozen();
            ArgumentNullException.ThrowIfNull(value, nameof(HostLifecycle));
            _hostLifecycle = value;
        }
    }

    /// <summary>
    /// 宿主生命周期选项的存储字段
    /// </summary>
    private FurionHostLifecycleOptions _hostLifecycle = new();

    /// <summary>
    /// 创建供插件模块读取的独立快照
    /// </summary>
    /// <remarks>
    /// 快照与宿主当前选项不共享列表与嵌套选项。
    /// 嵌套的控制器与模块选项已冻结，再改会抛 <see cref="NotSupportedException" />。
    /// 仅供大脑在装配插件模块时使用。
    /// </remarks>
    /// <returns>与宿主选项值相同但可安全交给插件模块的快照</returns>
    internal FurionOptions Snapshot()
    {
        var clone = (FurionOptions)MemberwiseClone();
        clone._pluginHost = PluginHost.Snapshot();
        clone._cacheEviction = CacheEviction.Snapshot();
        clone._hostLifecycle = HostLifecycle.Snapshot();
        clone._requestSecurity = RequestSecurity.Snapshot();
        clone._pluginCall = PluginCall.Snapshot();
        clone._observability = Observability.Snapshot();
        clone._security = Security.Snapshot();
        if (Controllers is not null)
        {
            clone._controllers = new FurionControllerOptions();
            clone.Controllers.ReplaceWith(Controllers);
        }

        if (Modules is not null)
        {
            clone._modules = new FurionModuleOptions();
            clone.Modules.ReplaceWith(Modules);
        }

        return clone;
    }

    /// <summary>
    /// 是否已冻结
    /// </summary>
    private bool _frozen;

    /// <summary>
    /// 已冻结时拒绝替换顶层分组
    /// </summary>
    /// <exception cref="NotSupportedException">配置已冻结时抛出</exception>
    private void ThrowIfFrozen()
    {
        if (_frozen)
        {
            throw new NotSupportedException("The Furion options are frozen after validation; changes require a host restart.");
        }
    }

    /// <summary>
    /// 校验配置是否合法
    /// </summary>
    /// <exception cref="ArgumentException">路由前缀非法或任一分组选项的取值非法时抛出</exception>
    /// <exception cref="ArgumentOutOfRangeException">任一分组选项的取值超出允许范围时抛出</exception>
    internal void Validate()
    {
        _ = NormalizeRoutePrefix(RoutePrefix);

        PluginHost.Validate();
        CacheEviction.Validate();
        CacheEviction.Freeze();
        HostLifecycle.Validate();
        RequestSecurity.Validate();
        PluginCall.Validate();
        Observability.Validate();
        Security.Validate();
        Controllers.Validate();
        Modules.Validate();
        _frozen = true;
    }

    /// <summary>
    /// 规范化并校验统一路由前缀
    /// </summary>
    /// <param name="value">原始前缀</param>
    /// <returns>规范化后的前缀</returns>
    /// <exception cref="ArgumentException">前缀为空、为主机根、含非法字符或占用 /api 时抛出</exception>
    private static string NormalizeRoutePrefix(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException("RoutePrefix must not be empty.", nameof(RoutePrefix));
        }

        var prefix = value.Trim();
        if (!prefix.StartsWith('/'))
        {
            prefix = "/" + prefix;
        }

        prefix = prefix.TrimEnd('/');
        if (prefix.Length <= 1)
        {
            throw new ArgumentException("RoutePrefix must not be the host root '/'. Use manifest mountAt root for a root plugin.", nameof(RoutePrefix));
        }

        if (prefix.Contains("//", StringComparison.Ordinal)
            || prefix.Any(char.IsWhiteSpace)
            || prefix.Contains('?')
            || prefix.Contains('#')
            || prefix[1..].Split('/').Any(static segment => segment is "." or ".."
                || segment.Contains('\\')
                || segment.Contains(':')
                || segment.Any(char.IsControl)))
        {
            throw new ArgumentException("RoutePrefix must be a clean path without whitespace, control characters, dot segments, a backslash, a colon, query or fragment.", nameof(RoutePrefix));
        }

        if (prefix.Equals(FurionDefaults.ApiRoutePrefix, StringComparison.OrdinalIgnoreCase)
            || prefix.StartsWith(FurionDefaults.ApiRoutePrefix + "/", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("RoutePrefix must not occupy the reserved API prefix.", nameof(RoutePrefix));
        }

        return prefix;
    }
}
