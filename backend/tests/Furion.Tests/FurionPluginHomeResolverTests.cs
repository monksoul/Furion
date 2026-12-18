// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Endpoints;

namespace Furion.Tests;

/// <summary>
/// 插件根地址落点解析的测试
/// </summary>
/// <remarks>
/// 含父级穿越段的落点不通过校验。
/// </remarks>
public sealed class FurionPluginHomeResolverTests
{
    /// <summary>
    /// 验证父级穿越落点被拒绝
    /// </summary>
    /// <param name="body">去掉首尾斜杠的落点</param>
    [Test]
    [Arguments("../secret")]
    [Arguments("a/../../secret")]
    [Arguments("./secret")]
    [Arguments("a/../b")]
    public async Task ParentTraversal_IsRejected(string body)
    {
        await Assert.That(FurionPluginHomeResolver.IsPlainTarget(body)).IsFalse()
            .Because("a home target must never leave the plugin directory.");
    }

    /// <summary>
    /// 验证普通落点被接受
    /// </summary>
    /// <param name="body">去掉首尾斜杠的落点</param>
    [Test]
    [Arguments("monitor")]
    [Arguments("v1.0/dashboard")]
    [Arguments("orders/42")]
    public async Task PlainTarget_IsAccepted(string body)
    {
        await Assert.That(FurionPluginHomeResolver.IsPlainTarget(body)).IsTrue();
    }
}
