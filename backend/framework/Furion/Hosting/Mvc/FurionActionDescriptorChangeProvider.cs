// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.Mvc.Infrastructure;

namespace Furion.Hosting.Mvc;

/// <summary>
/// 通知 MVC 重建操作描述的变更提供器
/// </summary>
/// <remarks>
/// 应用部件变化后触发变更，MVC 收到后重建操作描述。
/// 释放后变更触发被忽略，取到的令牌永不触发。
/// </remarks>
internal sealed class FurionActionDescriptorChangeProvider : IActionDescriptorChangeProvider, IDisposable
{
    /// <summary>
    /// 变更令牌源
    /// </summary>
    private readonly FurionRefreshableChangeToken _tokens = new();

    /// <inheritdoc />
    public IChangeToken GetChangeToken() => _tokens.GetChangeToken();

    /// <summary>
    /// 触发 MVC 重建操作描述
    /// </summary>
    public void Notify() => _tokens.Notify();

    /// <inheritdoc />
    public void Dispose() => _tokens.Dispose();
}
