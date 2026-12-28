// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 运行时配置键与日志文本清洗的测试
/// </summary>
/// <remarks>
/// 控制字符不得进入配置键与节路径。
/// 键或节路径非法时按 configuration.invalid_key 拒绝。
/// 写进日志的键、节与操作者一律去掉控制字符。
/// </remarks>
public sealed class FurionConfigurationKeySanitizationTests
{
    /// <summary>
    /// 验证键含控制字符时按 invalid_key 拒绝
    /// </summary>
    [Test]
    public async Task Set_ControlCharacterKey_ThrowsInvalidKey()
    {
        var provider = new FurionConfigurationProvider();

        var exception = (await Assert.That(() => provider.Set("Furion:Plugins:demo:Bad\nKey", "value", null))
            .ThrowsExactly<FurionConfigurationException>())!;

        await Assert.That(exception.Code).IsEqualTo("configuration.invalid_key");
        await Assert.That(exception.Message).DoesNotContain("\n");
        await Assert.That(provider.TryGet("Furion:Plugins:demo:Bad", out _)).IsFalse();
    }

    /// <summary>
    /// 验证节路径含控制字符按 invalid_key 拒绝且文本已清洗
    /// </summary>
    [Test]
    public async Task ReplaceSection_ControlCharacterSection_ThrowsSanitizedInvalidKey()
    {
        var provider = new FurionConfigurationProvider();

        var exception = (await Assert.That(() =>
                provider.ReplaceSection("Furion:Plugins:demo\nForged", new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)))
            .ThrowsExactly<FurionConfigurationException>())!;

        await Assert.That(exception.Code).IsEqualTo("configuration.invalid_key");
        await Assert.That(exception.Message).DoesNotContain("\n");
    }

    /// <summary>
    /// 验证节内相对键含控制字符按 invalid_key 拒绝
    /// </summary>
    [Test]
    public async Task ReplaceSection_ControlCharacterRelativeKey_ThrowsInvalidKey()
    {
        var provider = new FurionConfigurationProvider();

        var exception = (await Assert.That(() =>
                provider.ReplaceSection("Furion:Plugins:demo", new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
                {
                    ["Bad\nKey"] = "value"
                }))
            .ThrowsExactly<FurionConfigurationException>())!;

        await Assert.That(exception.Code).IsEqualTo("configuration.invalid_key");
        await Assert.That(provider.TryGet("Furion:Plugins:demo:Bad\nKey", out _)).IsFalse();
    }

    /// <summary>
    /// 验证检视含控制字符的节路径按 invalid_key 拒绝且文本已清洗
    /// </summary>
    [Test]
    public async Task Inspect_ControlCharacterSection_ThrowsSanitizedInvalidKey()
    {
        var builder = new ConfigurationBuilder();
        builder.AddFurionConfiguration();
        var administration = new FurionConfigurationAdministration(builder.Build());

        var exception = (await Assert.That(() => (Task)administration.InspectAsync("Furion:Plugins:demo\nForged"))
            .ThrowsExactly<FurionConfigurationException>())!;

        await Assert.That(exception.Code).IsEqualTo("configuration.invalid_key");
        await Assert.That(exception.Message).DoesNotContain("\n");
    }

    /// <summary>
    /// 验证只含空白的节路径按 invalid_key 拒绝
    /// </summary>
    [Test]
    public async Task Inspect_WhitespaceSection_ThrowsInvalidKey()
    {
        var builder = new ConfigurationBuilder();
        builder.AddFurionConfiguration();
        var administration = new FurionConfigurationAdministration(builder.Build());

        var exception = (await Assert.That(() => (Task)administration.InspectAsync("   "))
            .ThrowsExactly<FurionConfigurationException>())!;

        await Assert.That(exception.Code).IsEqualTo(FurionConfigurationException.InvalidKeyCode);
    }

    /// <summary>
    /// 验证写进审计日志的键、节与操作者不含换行
    /// </summary>
    [Test]
    public async Task SetAndReplace_ControlCharacterActor_LogLinesAreSanitized()
    {
        var logger = new RecordingLogger();
        var provider = new FurionConfigurationProvider();
        provider.UseLogger(logger);

        _ = provider.Set("Furion:Plugins:demo:Name", "value", "evil\nforged");
        _ = provider.ReplaceSection("Furion:Plugins:demo",
            new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase) { ["Mode"] = "fast" }, "evil\nforged");

        await Assert.That(logger.Lines).IsNotEmpty();
        foreach (var line in logger.Lines)
        {
            await Assert.That(line).DoesNotContain("\n")
                .Because("a configuration audit log line must not be forgeable with control characters");
        }

        await Assert.That(logger.Lines.Any(static line => line.Contains("evilforged", StringComparison.Ordinal))).IsTrue();
    }

    /// <summary>
    /// 收集日志文本的测试记录器
    /// </summary>
    private sealed class RecordingLogger : ILogger
    {
        /// <summary>
        /// 已记录的日志文本
        /// </summary>
        public List<string> Lines { get; } = [];

        /// <inheritdoc />
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        /// <inheritdoc />
        public bool IsEnabled(LogLevel logLevel) => true;

        /// <inheritdoc />
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Lines.Add(formatter(state, exception));
    }
}
