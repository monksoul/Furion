// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 插件安装选项的默认值与复制语义测试
/// </summary>
/// <remarks>
/// 选项是不可变记录，调用方用 <c>with</c> 复制局部开关。
/// </remarks>
public sealed class FurionInstallOptionsTests
{
    /// <summary>
    /// 验证默认值符合安装即生效的约定
    /// </summary>
    [Test]
    public async Task Defaults_InstallAndActivateDependencies()
    {
        var options = new FurionInstallOptions();

        await Assert.That(options.AutoInstallDependencies).IsTrue();
        await Assert.That(options.AutoEnableDependencies).IsTrue();
        await Assert.That(options.ReplaceExisting).IsTrue();
        await Assert.That(options.ActivateAfterInstall).IsTrue();
        await Assert.That(options.AllowDowngrade).IsFalse();
        await Assert.That(options.AllowSystem).IsFalse();
        await Assert.That(options.AllowUnsigned).IsFalse();
        await Assert.That(options.OverrideReservedIdentity).IsFalse();
        await Assert.That(options.AuditOperator).IsNull();
    }

    /// <summary>
    /// 验证 <c>with</c> 复制只改指定开关且保留其余值
    /// </summary>
    [Test]
    public async Task With_CopiesOnlyRequestedSwitch()
    {
        var original = new FurionInstallOptions { AllowUnsigned = true, AuditOperator = "admin" };

        var copy = original with { ActivateAfterInstall = false };

        await Assert.That(copy.AllowUnsigned).IsTrue();
        await Assert.That(copy.ActivateAfterInstall).IsFalse();
        await Assert.That(copy.AuditOperator).IsEqualTo("admin");
        await Assert.That(original.ActivateAfterInstall).IsTrue();
    }
}
