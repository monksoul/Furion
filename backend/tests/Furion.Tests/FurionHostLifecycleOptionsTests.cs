// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 宿主生命周期选项测试
/// </summary>
public sealed class FurionHostLifecycleOptionsTests
{
    /// <summary>
    /// 验证默认等待预算
    /// </summary>
    [Test]
    public async Task Defaults_ArePluginScaleFriendly()
    {
        var options = new FurionHostLifecycleOptions();

        await Assert.That(options.LaunchTimeout).IsEqualTo(TimeSpan.FromSeconds(30));
        await Assert.That(options.PreparedTimeout).IsEqualTo(TimeSpan.FromSeconds(120));
        await Assert.That(options.ReadinessTimeout).IsEqualTo(TimeSpan.FromSeconds(180));
        await Assert.That(options.ShutdownWaitTimeout).IsEqualTo(TimeSpan.FromSeconds(120));
    }

    /// <summary>
    /// 验证从 <c>Furion:HostLifecycle</c> 配置节绑定
    /// </summary>
    [Test]
    public async Task Configuration_BindsFromHostLifecycleSection()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Furion:HostLifecycle:LaunchTimeout"] = "00:00:05",
                ["Furion:HostLifecycle:PreparedTimeout"] = "00:00:10",
                ["Furion:HostLifecycle:ReadinessTimeout"] = "00:00:15",
                ["Furion:HostLifecycle:ShutdownWaitTimeout"] = "00:00:20"
            })
            .Build();
        var options = new FurionOptions();

        configuration.GetSection("Furion").Bind(options);

        await Assert.That(options.HostLifecycle.LaunchTimeout).IsEqualTo(TimeSpan.FromSeconds(5));
        await Assert.That(options.HostLifecycle.PreparedTimeout).IsEqualTo(TimeSpan.FromSeconds(10));
        await Assert.That(options.HostLifecycle.ReadinessTimeout).IsEqualTo(TimeSpan.FromSeconds(15));
        await Assert.That(options.HostLifecycle.ShutdownWaitTimeout).IsEqualTo(TimeSpan.FromSeconds(20));
    }

    /// <summary>
    /// 验证非正数等待预算被拒绝
    /// </summary>
    /// <param name="propertyName">属性名</param>
    [Test]
    [Arguments(nameof(FurionHostLifecycleOptions.LaunchTimeout))]
    [Arguments(nameof(FurionHostLifecycleOptions.PreparedTimeout))]
    [Arguments(nameof(FurionHostLifecycleOptions.ReadinessTimeout))]
    [Arguments(nameof(FurionHostLifecycleOptions.ShutdownWaitTimeout))]
    public async Task Validate_RejectsNonPositiveTimeout(string propertyName)
    {
        var options = new FurionHostLifecycleOptions();
        options.GetType().GetProperty(propertyName)!.SetValue(options, TimeSpan.Zero);

        var exception = (await Assert.That(() => options.Validate()).ThrowsExactly<ArgumentOutOfRangeException>())!;

        await Assert.That(exception.ParamName).IsEqualTo(propertyName);
    }

    /// <summary>
    /// 验证快照与源选项相互独立
    /// </summary>
    [Test]
    public async Task Snapshot_IsIndependentFromSource()
    {
        var options = new FurionHostLifecycleOptions { ReadinessTimeout = TimeSpan.FromSeconds(7) };

        var snapshot = options.Snapshot();
        options.ReadinessTimeout = TimeSpan.FromSeconds(9);

        await Assert.That(snapshot.ReadinessTimeout).IsEqualTo(TimeSpan.FromSeconds(7));
        await Assert.That(options.ReadinessTimeout).IsEqualTo(TimeSpan.FromSeconds(9));
    }

    /// <summary>
    /// 验证超过上限的等待预算被拒绝
    /// </summary>
    [Test]
    public async Task Validate_RejectsTimeoutAboveMaximum()
    {
        var options = new FurionHostLifecycleOptions { ReadinessTimeout = TimeSpan.FromMinutes(11) };

        var exception = (await Assert.That(() => options.Validate()).ThrowsExactly<ArgumentOutOfRangeException>())!;

        await Assert.That(exception.ParamName).IsEqualTo(nameof(FurionHostLifecycleOptions.ReadinessTimeout));
    }

    /// <summary>
    /// 验证校验通过后配置冻结，写入被拒绝
    /// </summary>
    [Test]
    public async Task HostLifecycle_AfterValidation_RejectsMutation()
    {
        var options = new FurionHostLifecycleOptions();
        options.Validate();

        await Assert.That(() => options.LaunchTimeout = TimeSpan.FromSeconds(1)).ThrowsExactly<InvalidOperationException>();
        await Assert.That(() => options.PreparedTimeout = TimeSpan.FromSeconds(1)).ThrowsExactly<InvalidOperationException>();
        await Assert.That(() => options.ReadinessTimeout = TimeSpan.FromSeconds(1)).ThrowsExactly<InvalidOperationException>();
        await Assert.That(() => options.ShutdownWaitTimeout = TimeSpan.FromSeconds(1)).ThrowsExactly<InvalidOperationException>();
    }
}
