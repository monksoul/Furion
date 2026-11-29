// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.Plugins.Storage;
using Microsoft.AspNetCore.Hosting.Server;

namespace Furion.Tests;

/// <summary>
/// 宿主面边界的唯一来源测试
/// </summary>
/// <remarks>
/// 宿主独占类型只允许在 <see cref="FurionHostSurfaceBoundary"/> 定义一次。
/// 类型表用 <see cref="Type"/> 而不是字符串，重命名或移动命名空间时编译期即失败。
/// </remarks>
public sealed class FurionHostSurfaceBoundaryTests
{
    /// <summary>
    /// 宿主独占类型来自唯一表且作用域引用同一份类型表
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task HostOnlyTypes_ComeFromSingleTable(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        var boundary = typeof(FurionHostSurfaceBoundary);
        var controlTypes = (IEnumerable<Type>)boundary
            .GetField("ControlSurfaceServiceTypes", BindingFlags.NonPublic | BindingFlags.Static)!
            .GetValue(null)!;
        var rejectedTypes = (Type[])boundary
            .GetField("RejectedServiceTypes", BindingFlags.NonPublic | BindingFlags.Static)!
            .GetValue(null)!;

        var scopeField = typeof(FurionPluginServiceScope)
            .GetField("s_blockedHostControlServices", BindingFlags.NonPublic | BindingFlags.Static)!;
        var scopeTypes = (IEnumerable<Type>)scopeField.GetValue(null)!;
        await Assert.That(scopeTypes).IsEquivalentTo(controlTypes.ToArray());

        var registrySentinels = typeof(FurionDynamicServiceRegistry)
            .GetProperty("HostPipelineServiceSentinels", BindingFlags.NonPublic | BindingFlags.Static)!
            .GetValue(null) as IReadOnlyList<Type>;
        await Assert.That(registrySentinels).IsEquivalentTo(rejectedTypes);

        await Assert.That(controlTypes).IsNotEmpty();
        await Assert.That(controlTypes).Contains(typeof(IHostedService));
        await Assert.That(controlTypes).Contains(typeof(IServer));
    }

    /// <summary>
    /// 插件管理面封锁表包含关键契约
    /// </summary>
    [Test]
    public async Task AdministrationSurface_ContainsCriticalContracts()
    {
        var field = typeof(FurionPluginServiceScope)
            .GetField("s_blockedPluginAdministrationServices", BindingFlags.NonPublic | BindingFlags.Static)!;
        var types = (IEnumerable<Type>)field.GetValue(null)!;

        await Assert.That(types).Contains(typeof(IFurionPluginAdministration));
        await Assert.That(types).Contains(typeof(IFurionLogBuffer));
        await Assert.That(types).Contains(typeof(IFurionHostLifecycle));
        await Assert.That(types).Contains(typeof(IFurionPluginStore));
    }
}
