// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity.Security;
using Microsoft.Extensions.Logging.Abstractions;

namespace Furion.Identity.Tests;

/// <summary>
/// 身份审计失败不影响业务结论的测试
/// </summary>
/// <remarks>
/// 审计存储故障只记警告，调用方继续返回登录或吊销结果。
/// </remarks>
public sealed class FurionIdentityAuditTests
{
    /// <summary>
    /// 验证审计写入抛错时被吞掉
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task TryRecordAsync_StoreThrows_DoesNotThrow(CancellationToken cancellationToken)
    {
        var entry = new FurionAuthAuditEntry(
            DateTimeOffset.UnixEpoch,
            "local",
            "furion",
            1,
            null,
            FurionAuthAuditOutcome.Succeeded,
            null);

        var exception = await FurionExceptionCapture.CaptureAsync(() =>
            FurionIdentityAudit.TryRecordAsync(new ThrowingAuditStore(), entry, NullLogger.Instance, cancellationToken));

        await Assert.That(exception).IsNull();
    }

    /// <summary>
    /// 写入审计总是失败的存储
    /// </summary>
    private sealed class ThrowingAuditStore : IFurionAuthAuditStore
    {
        /// <inheritdoc />
        public Task RecordAsync(FurionAuthAuditEntry entry, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("The test audit store rejects every write.");

        /// <inheritdoc />
        public Task<IReadOnlyList<FurionAuthAuditEntry>> GetRecentAsync(int take, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<FurionAuthAuditEntry>>([]);
    }
}
