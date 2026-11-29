// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Web.Authentication;

/// <summary>
/// 令牌签发归属解析
/// </summary>
/// <remarks>
/// 认证方式没有声明签发插件时，使用认证方式自己的插件。
/// </remarks>
internal static class FurionTokenAuthority
{
    /// <summary>
    /// 解析令牌签发插件
    /// </summary>
    /// <param name="providerServices">认证方式插件容器</param>
    /// <param name="provider">认证方式插件标识</param>
    /// <returns>签发与撤销令牌的插件标识</returns>
    /// <exception cref="ArgumentNullException">插件容器或认证方式插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">认证方式插件标识为空或只含空白时抛出</exception>
    public static string Resolve(IServiceProvider providerServices, string provider)
    {
        ArgumentNullException.ThrowIfNull(providerServices);
        ArgumentException.ThrowIfNullOrWhiteSpace(provider);

        var scheme = providerServices.GetService<IFurionAuthenticationScheme>();
        return string.IsNullOrWhiteSpace(scheme?.TokenAuthorityPluginId) ? provider : scheme.TokenAuthorityPluginId;
    }
}
