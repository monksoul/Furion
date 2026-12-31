// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using System.Buffers.Text;
using System.Security.Claims;

namespace Furion.Web.Authentication;

/// <summary>
/// 身份域解析与守门查找
/// </summary>
/// <remarks>
/// 域标识取令牌签发方，值为身份域权威插件的标识。
/// 令牌没有签发方时按宿主域处理。
/// </remarks>
internal static class FurionAuthenticationRealms
{
    /// <summary>
    /// 读取令牌未验签的签发方
    /// </summary>
    /// <param name="token">令牌串</param>
    /// <returns>签发方，不是 JWT 或没有签发方时为空</returns>
    internal static string? ReadIssuer(string token)
    {
        var parts = token.Split('.');
        if (parts.Length != 3 || parts[1].Length == 0)
        {
            return null;
        }

        try
        {
            var payload = Base64Url.DecodeFromChars(parts[1]);
            using var document = JsonDocument.Parse(payload);
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("iss", out var issuer)
                || issuer.ValueKind != JsonValueKind.String)
            {
                return null;
            }

            var value = issuer.GetString();
            return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        }
        catch (Exception exception) when (exception is FormatException or JsonException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>
    /// 读取配置的宿主域标识
    /// </summary>
    /// <param name="services">服务提供器，空时取默认值</param>
    /// <returns>宿主域权威插件标识</returns>
    internal static string ResolveHostRealm(IServiceProvider? services)
    {
        var options = ResolveHostServices(services)?.GetService(typeof(FurionOptions)) as FurionOptions;
        return options?.Security.HostRealmPluginId ?? FurionDefaults.DefaultHostRealmPluginId;
    }

    /// <summary>
    /// 读取宿主服务提供器
    /// </summary>
    /// <param name="services">请求服务提供器，可为空</param>
    /// <returns>宿主服务提供器，无法拆包时为空</returns>
    internal static IServiceProvider? ResolveHostServices(IServiceProvider? services) => services switch
    {
        FurionRequestServiceProvider provider => provider.HostServices,
        FurionPluginServiceScope { HostRequestServices: FurionRequestServiceProvider provider } => provider.HostServices,
        _ => services
    };

    /// <summary>
    /// 读取认证守门的提供方清单
    /// </summary>
    /// <param name="services">请求服务提供器，可为空</param>
    /// <returns>守门提供方插件标识清单，未登记时为空</returns>
    internal static string[]? ResolveGateOwners(IServiceProvider? services) =>
        ResolveHostServices(services)?.GetService(typeof(FurionDynamicServiceRegistry)) is FurionDynamicServiceRegistry registry
            ? registry.GetOwners(typeof(IFurionAuthenticationGate))
            : null;

    /// <summary>
    /// 过滤宿主域的认证方式
    /// </summary>
    /// <remarks>
    /// 令牌签发域等于宿主域的保留。
    /// 默认宿主域没有直接提供方且只有一个守门提供方时回退到该提供方。
    /// </remarks>
    /// <param name="entries">已登记认证方式</param>
    /// <param name="hostRealm">宿主域标识</param>
    /// <param name="gateOwners">守门提供方清单，空表示未登记</param>
    /// <returns>宿主域认证方式清单</returns>
    internal static IReadOnlyList<FurionAuthenticationProviderRegistration> FilterHostProviders(
        IReadOnlyList<FurionAuthenticationProviderRegistration> entries,
        string hostRealm,
        IReadOnlyList<string>? gateOwners)
    {
        var selected = entries
            .Where(entry => string.Equals(entry.TokenAuthorityPluginId, hostRealm, StringComparison.Ordinal))
            .ToArray();
        if (selected.Length > 0
            || !string.Equals(hostRealm, FurionDefaults.DefaultHostRealmPluginId, StringComparison.Ordinal)
            || gateOwners is not { Count: 1 })
        {
            return selected;
        }

        var fallbackOwner = gateOwners[0];
        return [.. entries.Where(entry => string.Equals(entry.PluginId, fallbackOwner, StringComparison.Ordinal))];
    }

    /// <summary>
    /// 读取主体所属域
    /// </summary>
    /// <param name="principal">已认证主体</param>
    /// <param name="hostRealm">宿主域标识</param>
    /// <returns>域标识，缺失时按宿主域处理</returns>
    internal static string ResolveRealm(ClaimsPrincipal? principal, string hostRealm)
    {
        var realm = principal?.FindFirst(FurionDefaults.RealmClaimType)?.Value;
        return string.IsNullOrWhiteSpace(realm) ? hostRealm : realm;
    }

    /// <summary>
    /// 给已认证主体写入域声明
    /// </summary>
    /// <param name="principal">守门返回的主体</param>
    /// <param name="realm">域标识</param>
    /// <returns>带域声明的主体</returns>
    /// <exception cref="ArgumentNullException">主体为空时抛出</exception>
    internal static ClaimsPrincipal BindRealm(ClaimsPrincipal principal, string realm)
    {
        ArgumentNullException.ThrowIfNull(principal);
        var source = principal.Identity as ClaimsIdentity;
        var identity = new ClaimsIdentity(
            principal.Claims.Where(static claim => claim.Type != FurionDefaults.RealmClaimType),
            source?.AuthenticationType ?? "furion",
            source?.NameClaimType ?? ClaimTypes.Name,
            source?.RoleClaimType ?? ClaimTypes.Role);
        identity.AddClaim(new Claim(FurionDefaults.RealmClaimType, realm));
        return new ClaimsPrincipal(identity);
    }

    /// <summary>
    /// 解析端点接受的域
    /// </summary>
    /// <remarks>
    /// 没有声明时只接受宿主域。
    /// </remarks>
    /// <param name="metadata">端点元数据</param>
    /// <param name="pluginId">端点归属插件标识，空表示宿主端点</param>
    /// <param name="hostRealm">宿主域标识</param>
    /// <returns>接受的域标识集合</returns>
    internal static IReadOnlySet<string> ResolveAccepted(IEnumerable<object> metadata, string? pluginId, string hostRealm)
    {
        var declaration = metadata.OfType<FurionRealmAttribute>().LastOrDefault();
        if (declaration is null)
        {
            return new HashSet<string>([hostRealm], StringComparer.Ordinal);
        }

        var accepted = new HashSet<string>(StringComparer.Ordinal);
        foreach (var realm in declaration.Realms)
        {
            if (string.Equals(realm, FurionRealmAttribute.Any, StringComparison.Ordinal))
            {
                return s_anyRealmSet;
            }

            if (string.Equals(realm, FurionRealmAttribute.Host, StringComparison.Ordinal))
            {
                accepted.Add(hostRealm);
            }
            else if (string.Equals(realm, FurionRealmAttribute.Self, StringComparison.Ordinal))
            {
                accepted.Add(string.IsNullOrWhiteSpace(pluginId) ? hostRealm : pluginId);
            }
            else
            {
                accepted.Add(realm);
            }
        }

        return accepted.Count == 0 ? new HashSet<string>([hostRealm], StringComparer.Ordinal) : accepted;
    }

    /// <summary>
    /// 判断域是否被端点接受
    /// </summary>
    /// <param name="accepted">接受的域集合</param>
    /// <param name="realm">令牌所属域</param>
    /// <returns>接受时返回真</returns>
    internal static bool Accepts(IReadOnlySet<string> accepted, string realm) =>
        accepted.Contains(FurionRealmAttribute.Any) || accepted.Contains(realm);

    /// <summary>
    /// 任意域标记集合
    /// </summary>
    private static readonly HashSet<string> s_anyRealmSet = new([FurionRealmAttribute.Any], StringComparer.Ordinal);

    /// <summary>
    /// 解析指定域的认证守门与归属插件
    /// </summary>
    /// <remarks>
    /// 按域标识取对应插件作用域的守门实例。
    /// 宿主域可回退宿主容器，默认宿主域还可回退唯一登记的守门。
    /// </remarks>
    /// <param name="http">HTTP 上下文</param>
    /// <param name="realm">域标识</param>
    /// <param name="hostRealm">宿主域标识</param>
    /// <returns>守门与归属插件，无法解析时为空</returns>
    internal static FurionAuthenticationGateBinding? ResolveGate(HttpContext? http, string realm, string hostRealm)
    {
        if (http is null)
        {
            return null;
        }

        var requestServices = http.RequestServices switch
        {
            FurionRequestServiceProvider provider => provider,
            FurionPluginServiceScope { HostRequestServices: FurionRequestServiceProvider provider } => provider,
            _ => null
        };
        if (requestServices is not null)
        {
            var scoped = requestServices.ResolvePluginService(realm, typeof(IFurionAuthenticationGate)) as IFurionAuthenticationGate;
            if (scoped is not null)
            {
                return new FurionAuthenticationGateBinding(scoped, realm);
            }

            if (!string.Equals(realm, hostRealm, StringComparison.Ordinal))
            {
                return null;
            }

            var registry = requestServices.HostServices.GetService(typeof(FurionDynamicServiceRegistry)) as FurionDynamicServiceRegistry;
            if (string.Equals(hostRealm, FurionDefaults.DefaultHostRealmPluginId, StringComparison.Ordinal)
                && registry?.GetOwners(typeof(IFurionAuthenticationGate)) is { Length: 1 } owners
                && !string.Equals(owners[0], realm, StringComparison.Ordinal))
            {
                var fallback = requestServices.ResolvePluginService(owners[0], typeof(IFurionAuthenticationGate)) as IFurionAuthenticationGate;
                return fallback is null ? null : new FurionAuthenticationGateBinding(fallback, owners[0]);
            }

            var hostGate = requestServices.HostServices.GetService(typeof(IFurionAuthenticationGate)) as IFurionAuthenticationGate;
            return hostGate is null ? null : new FurionAuthenticationGateBinding(hostGate, FurionDefaults.BrainId);
        }

        try
        {
            var gate = http.RequestServices.GetService(typeof(IFurionAuthenticationGate)) as IFurionAuthenticationGate;
            return gate is null ? null : new FurionAuthenticationGateBinding(gate, FurionDefaults.BrainId);
        }
        catch (FurionPluginOperationException)
        {
            return null;
        }
    }
}

/// <summary>
/// 认证守门解析结果
/// </summary>
/// <param name="Gate">认证守门实例</param>
/// <param name="PluginId">守门归属插件标识</param>
internal sealed record FurionAuthenticationGateBinding(IFurionAuthenticationGate Gate, string PluginId);
