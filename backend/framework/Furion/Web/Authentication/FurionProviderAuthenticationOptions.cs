// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.Authentication;

namespace Furion.Web.Authentication;

/// <summary>
/// 插件认证方式原生方案的配置项
/// </summary>
/// <remarks>
/// 没有额外配置项，全部沿用基类 <see cref="AuthenticationSchemeOptions" /> 的默认值。
/// </remarks>
internal sealed class FurionProviderAuthenticationOptions : AuthenticationSchemeOptions;
