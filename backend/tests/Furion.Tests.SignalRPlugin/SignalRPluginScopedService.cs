// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests.SignalRPlugin;

/// <summary>
/// 按请求作用域服务的实现类型
/// </summary>
/// <remarks>
/// Marker 固定返回 signalr-plugin。
/// InstanceId 每次创建都不同。
/// </remarks>
public sealed class SignalRPluginScopedService : ISignalRPluginScopedService
{
    /// <inheritdoc />
    public string Marker => "signalr-plugin";

    /// <inheritdoc />
    public string InstanceId { get; } = Guid.NewGuid().ToString("N");
}
