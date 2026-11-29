// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Tests.ProviderContract;

namespace Furion.Tests.ProviderPlugin;

/// <summary>
/// 共享契约的提供方实现
/// </summary>
public sealed class ProviderPing : IProviderPing
{
    /// <inheritdoc />
    public string Ping() => "pong-from-provider";
}
