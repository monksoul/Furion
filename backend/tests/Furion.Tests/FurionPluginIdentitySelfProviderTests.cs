// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 只认本插件标识的身份提供器的测试
/// </summary>
/// <remarks>
/// 越权请求身份时审计记发起方插件标识，被请求标识写在明细里。
/// </remarks>
public sealed class FurionPluginIdentitySelfProviderTests
{
    /// <summary>
    /// 验证越权审计记发起方而不是被请求方
    /// </summary>
    [Test]
    public async Task Denied_AuditsCallerNotTarget()
    {
        var logger = new CapturingLogger();
        var provider = new FurionPluginIdentitySelfProvider("sweep-target", new UnusedIdentityProvider(), logger);

        var exception = (await Assert.That(() => provider.Get("other-plugin")).ThrowsExactly<FurionPluginIdentityAttributionException>())!;
        await Assert.That(exception.Message).Contains("Plugin 'sweep-target' requested the identity of plugin 'other-plugin'");

        await Assert.That(logger.Messages.Count).IsEqualTo(1);
        var message = logger.Messages[0];
        await Assert.That(message).Contains("plugin=sweep-target");
        await Assert.That(message).Contains("requested identity=other-plugin");
        await Assert.That(message).DoesNotContain("plugin=other-plugin");
    }

    /// <summary>
    /// 记录格式化后日志文本的日志记录器
    /// </summary>
    private sealed class CapturingLogger : ILogger
    {
        /// <summary>
        /// 已记录的日志文本
        /// </summary>
        public List<string> Messages { get; } = [];

        /// <inheritdoc />
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        /// <inheritdoc />
        public bool IsEnabled(LogLevel logLevel) => true;

        /// <inheritdoc />
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Messages.Add(formatter(state, exception));
    }

    /// <summary>
    /// 不应被调用的身份提供器
    /// </summary>
    private sealed class UnusedIdentityProvider : IFurionPluginIdentityProvider
    {
        /// <inheritdoc />
        public IFurionPluginIdentity Get(string pluginId)
            => throw new NotSupportedException("The denied path must not resolve the host identity provider.");
    }
}
