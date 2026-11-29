// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Web.Authentication;

/// <summary>
/// 认证方式签发令牌的调用授权读取面
/// </summary>
/// <remarks>
/// 认证方式被调用期间可以签发令牌，普通插件调用时没有授权，签发被拒绝。
/// 授权按请求作用域提供，随请求结束失效，跨请求不可见。
/// 实现由大脑提供，插件只能读不能开。
/// </remarks>
public interface IFurionAuthenticationGrantAccessor
{
    /// <summary>
    /// 当前请求是否处于认证方式调用链内
    /// </summary>
    bool IsActive { get; }
}
