// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.Extensions.Options;

namespace Furion.Tests;

/// <summary>
/// 选项契约一致性测试
/// </summary>
/// <remarks>
/// 分组选项在校验、冻结、快照与原生校验器桥接上的行为必须一致。
/// </remarks>
public sealed class FurionOptionsContractConsistencyTests
{
    /// <summary>
    /// 验证事件采样率拒绝非数字
    /// </summary>
    [Test]
    public async Task EventOptions_Validate_RejectsNaN_SampleRate()
    {
        var options = new FurionEventOptions { CaptureSampleRate = double.NaN };

        var exception = (await Assert.That(() => options.Validate()).ThrowsExactly<ArgumentOutOfRangeException>())!;

        await Assert.That(exception.ParamName).IsEqualTo(nameof(FurionEventOptions.CaptureSampleRate));
    }

    /// <summary>
    /// 验证已冻结的观测选项仍能创建独立快照
    /// </summary>
    [Test]
    public async Task ObservabilityOptions_Snapshot_AfterValidation_StaysFrozenAndDoesNotThrow()
    {
        var options = new FurionObservabilityOptions { LogCaptureCategoryPrefixes = ["Furion"] };
        options.Validate();

        var snapshot = options.Snapshot();

        await Assert.That(snapshot.LogCaptureCategoryPrefixes[0]).IsEqualTo("Furion");
        await Assert.That(() => snapshot.EventBufferMaxSize = 5).ThrowsExactly<NotSupportedException>()
            .Because("a snapshot of validated options must stay frozen");
    }

    /// <summary>
    /// 验证观测选项快照不共享类别前缀数组
    /// </summary>
    [Test]
    public async Task ObservabilityOptions_Snapshot_DoesNotShareCategoryPrefixes()
    {
        var options = new FurionObservabilityOptions { LogCaptureCategoryPrefixes = ["Furion"] };

        var snapshot = options.Snapshot();
        options.LogCaptureCategoryPrefixes[0] = "Mutated";

        await Assert.That(snapshot.LogCaptureCategoryPrefixes[0]).IsEqualTo("Furion")
            .Because("a snapshot must own its arrays instead of sharing the source instance");
    }

    /// <summary>
    /// 验证生命周期选项冻结后与其余分组使用同一异常类型
    /// </summary>
    [Test]
    public async Task HostLifecycleOptions_AfterValidation_ThrowsNotSupported()
    {
        var options = new FurionHostLifecycleOptions();
        options.Validate();

        await Assert.That(() => options.LaunchTimeout = TimeSpan.FromSeconds(1)).ThrowsExactly<NotSupportedException>()
            .Because("every frozen option group must reject writes with the same exception type");
    }

    /// <summary>
    /// 验证原生校验器对冻结选项生效
    /// </summary>
    [Test]
    public async Task FrozenOptions_WithNativeValidator_FailsFirstRead()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IValidateOptions<FurionOptions>>(new RejectingOptionsValidator());
        await using var provider = services.BuildServiceProvider();
        var frozen = new FurionFrozenOptions<FurionOptions>(new FurionOptions(), provider);

        var exception = (await Assert.That(() => frozen.Value).ThrowsExactly<OptionsValidationException>())!;

        await Assert.That(exception.Failures).Contains("host validator must run against the frozen value.");
    }

    /// <summary>
    /// 验证信任策略枚举从 0 开始并保留未设置值
    /// </summary>
    [Test]
    public async Task PackageTrustPolicy_EnumStartsWithZeroValue()
    {
        var values = Enum.GetValues<FurionPackageTrustPolicy>().Cast<int>().ToArray();

        await Assert.That(values.Min()).IsEqualTo(0)
            .Because("every public option enum must reserve 0 for the unset state so binding cannot produce an undefined value");
        await Assert.That(Enum.GetName(typeof(FurionPackageTrustPolicy), 0)).IsEqualTo("Unknown");
    }

    /// <summary>
    /// 始终拒绝的选项校验器
    /// </summary>
    private sealed class RejectingOptionsValidator : IValidateOptions<FurionOptions>
    {
        /// <inheritdoc />
        public ValidateOptionsResult Validate(string? name, FurionOptions options) =>
            ValidateOptionsResult.Fail("host validator must run against the frozen value.");
    }
}
