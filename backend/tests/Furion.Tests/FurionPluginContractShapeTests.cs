// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;

namespace Furion.Tests;

/// <summary>
/// 插件管理契约形状与流所有权的测试
/// </summary>
/// <remarks>
/// 装载持久化记录是每个实现都必须承担的义务，不允许借默认实现静默跳过。
/// 调用方传入的插件包流归调用方所有，安装路径不得替调用方释放。
/// </remarks>
public sealed class FurionPluginContractShapeTests
{
    /// <summary>
    /// 装载持久化记录的成员必须是抽象接口成员
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task InitializeAsync_IsAbstract(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        var method = typeof(IFurionPluginLifecycleOperations).GetMethod("InitializeAsync");

        await Assert.That(method).IsNotNull();
        await Assert.That(method!.IsAbstract).IsTrue()
            .Because("Every administration implementation must load persisted records explicitly; a default no-op hides missing loading.");
        await Assert.That(method.GetParameters().Length).IsEqualTo(1);
    }

    /// <summary>
    /// 安装不释放调用方传入的插件包流
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Install_DoesNotDisposeCallerStream(CancellationToken cancellationToken)
    {
        using var context = new RegistryTestContext();
        using var package = TestHelpers.PackageWithManifest(TestHelpers.Manifest("stream-probe"));
        var lengthBefore = package.Length;

        await context.Registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = false }, cancellationToken);

        await Assert.That(package.CanRead).IsTrue().Because("The caller owns the package stream and must be able to read it after install.");
        await Assert.That(package.Length).IsEqualTo(lengthBefore);
        package.Position = 0;
        await Assert.That(package.ReadByte()).IsGreaterThanOrEqualTo(0);
    }
}
