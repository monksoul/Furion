// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 缓冲日志采集过滤测试
/// </summary>
/// <remarks>
/// 采集按最低级别与类别前缀白名单过滤。
/// 释放时等待上限 1 秒。
/// </remarks>
public sealed class FurionLogCaptureFilterTests
{
    /// <summary>
    /// 验证低于最低级别与不在白名单类别的日志不进入缓冲
    /// </summary>
    [Test]
    public async Task Capture_FiltersByMinimumLevelAndCategoryPrefix()
    {
        var buffer = new FurionLogBuffer();
        var provider = new FurionBufferLoggerProvider(buffer, minimumLevel: LogLevel.Warning, categoryPrefixes: ["Furion"]);
        var furionLogger = provider.CreateLogger("Furion.Tests.Capture");
        var otherLogger = provider.CreateLogger("Microsoft.AspNetCore.Hosting");

        furionLogger.LogInformation("information-should-be-filtered");
        furionLogger.LogWarning("warning-must-be-captured");
        otherLogger.LogWarning("other-category-must-be-filtered");
        provider.Dispose();

        var records = buffer.Query(null, null, null, 1, 10).Items;

        await Assert.That(records.Any(static record => record.Message == "warning-must-be-captured")).IsTrue();
        await Assert.That(records.Any(static record => record.Message == "information-should-be-filtered")).IsFalse();
        await Assert.That(records.Any(static record => record.Message == "other-category-must-be-filtered")).IsFalse();
    }

    /// <summary>
    /// 验证未配置过滤时保持采集全部日志
    /// </summary>
    [Test]
    public async Task Capture_WithoutFilter_KeepsAllCategories()
    {
        var buffer = new FurionLogBuffer();
        var provider = new FurionBufferLoggerProvider(buffer);
        var logger = provider.CreateLogger("Anything.Category");

        logger.LogInformation("kept-without-filter");
        provider.Dispose();

        var records = buffer.Query(null, null, null, 1, 10).Items;
        await Assert.That(records.Any(static record => record.Message == "kept-without-filter")).IsTrue();
    }

    /// <summary>
    /// 验证日志采集默认不过滤级别与类别
    /// </summary>
    [Test]
    public async Task ObservabilityDefaults_DoNotFilterLogCapture()
    {
        var options = new FurionOptions();

        await Assert.That(options.Observability.LogCaptureEnabled).IsTrue();
        await Assert.That(options.Observability.LogCaptureMinimumLevel).IsEqualTo(LogLevel.Trace);
        await Assert.That(options.Observability.LogCaptureCategoryPrefixes).IsEmpty();
    }

    /// <summary>
    /// 验证观测选项校验拒绝非法过滤配置
    /// </summary>
    [Test]
    public async Task ObservabilityOptions_RejectInvalidCaptureFilters()
    {
        var noneLevel = new FurionOptions();
        noneLevel.Observability.LogCaptureMinimumLevel = LogLevel.None;
        var blankPrefix = new FurionOptions();
        blankPrefix.Observability.LogCaptureCategoryPrefixes = ["Furion", " "];

        await Assert.That(() => noneLevel.Validate()).ThrowsExactly<ArgumentOutOfRangeException>();
        await Assert.That(() => blankPrefix.Validate()).ThrowsExactly<ArgumentException>();
    }
}
