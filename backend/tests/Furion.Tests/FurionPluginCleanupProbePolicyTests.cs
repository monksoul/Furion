// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;

namespace Furion.Tests;

/// <summary>
/// 待清理失败后的回收探测策略测试
/// </summary>
/// <remarks>
/// 连续失败先在前两次触发探测，之后每四次重试再探测一次。
/// 长期占用不会每个周期都停顿。
/// </remarks>
public sealed class FurionPluginCleanupProbePolicyTests
{
    /// <summary>
    /// 验证只有失败次数为 1、2 或 4 的倍数时触发探测
    /// </summary>
    /// <param name="attempts">累计失败次数</param>
    /// <param name="expected">是否应触发探测</param>
    [Test]
    [Arguments(0, false)]
    [Arguments(1, true)]
    [Arguments(2, true)]
    [Arguments(3, false)]
    [Arguments(4, true)]
    [Arguments(5, false)]
    [Arguments(8, true)]
    [Arguments(100, true)]
    public async Task ShouldProbe_IsBoundedAndPeriodic(int attempts, bool expected)
    {
        await Assert.That(FurionPluginCleanupProbePolicy.ShouldProbe(attempts)).IsEqualTo(expected);
    }
}
