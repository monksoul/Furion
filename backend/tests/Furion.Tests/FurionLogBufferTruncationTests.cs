// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 日志缓冲截断上限契约测试
/// </summary>
/// <remarks>
/// 截断上限由 <see cref="FurionDefaults"/> 公开常量定义，缓冲实现与契约注释共用同一来源。
/// </remarks>
public sealed class FurionLogBufferTruncationTests
{
    /// <summary>
    /// 验证缓冲截断上限与公开契约常量一致且按上限截断
    /// </summary>
    [Test]
    public async Task TruncationLimits_MatchContractConstants()
    {
        var messageField = typeof(FurionDefaults).GetField("LogMessageMaxChars", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
        var exceptionField = typeof(FurionDefaults).GetField("LogExceptionMaxChars", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
        await Assert.That(messageField).IsNotNull();
        await Assert.That(exceptionField).IsNotNull();
        var messageLimit = (int)messageField!.GetValue(null)!;
        var exceptionLimit = (int)exceptionField!.GetValue(null)!;

        await Assert.That(FurionLogBuffer.MaxMessageChars).IsEqualTo(messageLimit);
        await Assert.That(FurionLogBuffer.MaxExceptionChars).IsEqualTo(exceptionLimit);

        var buffer = new FurionLogBuffer(4);
        buffer.Append(new FurionLogRecord(
            Guid.NewGuid(),
            DateTimeOffset.UnixEpoch,
            LogLevel.Information,
            new string('m', messageLimit + 10),
            "furion.tests",
            new string('e', exceptionLimit + 10)));

        var record = buffer.Query(null, null, null, 1, 10).Items[0];
        await Assert.That(record.Message.Length).IsEqualTo(messageLimit);
        await Assert.That(record.ExceptionText!.Length).IsEqualTo(exceptionLimit);
    }
}
