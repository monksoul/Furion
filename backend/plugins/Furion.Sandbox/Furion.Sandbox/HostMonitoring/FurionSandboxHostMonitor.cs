// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Sandbox.Models;

namespace Furion.Sandbox.HostMonitoring;

/// <summary>
/// 宿主监控读取面实现
/// </summary>
/// <param name="inspector">系统信息组装器</param>
internal sealed class FurionSandboxHostMonitor(FurionSandboxHostSystemInspector inspector) : IFurionSandboxHostMonitor
{
    /// <inheritdoc />
    public FurionSandboxHostMonitorRow CreateSnapshot() => inspector.CreateSnapshot();
}
