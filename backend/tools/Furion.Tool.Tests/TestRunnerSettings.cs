// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tool.Tests;

/// <summary>
/// 测试运行器设置
/// </summary>
/// <remarks>
/// 本工程关闭会话级 HTML 报告，测试结果只由控制台报告器输出。
/// </remarks>
public sealed class TestRunnerSettings
{
    /// <summary>
    /// 应用测试会话设置
    /// </summary>
    /// <param name="context">测试发现上下文</param>
    /// <returns>配置任务</returns>
    [Before(TestDiscovery)]
    public static Task Configure(BeforeTestDiscoveryContext context)
    {
        context.Settings.Reporting.HtmlReportEnabled = false;
        return Task.CompletedTask;
    }
}
