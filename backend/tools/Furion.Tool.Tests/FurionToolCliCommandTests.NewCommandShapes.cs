// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Reflection;

namespace Furion.Tool.Tests;

/// <summary>
/// furion new 形状与视图参数组合校验测试
/// </summary>
/// <remarks>
/// 前端形状不渲染服务端视图，显式传视图参数必须在解析阶段按用法错误拒绝。
/// </remarks>
public sealed partial class FurionToolCliCommandTests
{
    /// <summary>
    /// 验证前端形状搭配 Razor 视图时按用法错误拒绝
    /// </summary>
    [Test]
    public async Task New_FrontendShapeWithViews_ExitsTwo()
    {
        var (accepted, error) = InvokeNewParse(["Acme.Frontend", "--shape", "frontend", "--views", "Razor"]);

        await Assert.That(accepted).IsFalse()
            .Because("the frontend shape has no server views, so --views Razor must not be silently ignored");
        await Assert.That(error).Contains("does not render server views");
    }

    /// <summary>
    /// 验证根前端形状搭配 --razor 简写同样被拒绝
    /// </summary>
    [Test]
    public async Task New_RootFrontendShapeWithRazorShortcut_IsRejected()
    {
        var (accepted, error) = InvokeNewParse(["Acme.RootFrontend", "--shape", "root-frontend", "--razor"]);

        await Assert.That(accepted).IsFalse();
        await Assert.That(error).Contains("does not render server views");
    }

    /// <summary>
    /// 验证 in-process 形状仍接受 Razor 视图
    /// </summary>
    [Test]
    public async Task New_InProcessShapeWithRazor_IsAcceptedByParser()
    {
        var (accepted, error) = InvokeNewParse(["Acme.InProcess", "--shape", "in-process", "--views", "Razor"]);

        await Assert.That(accepted).IsTrue();
        await Assert.That(error).IsNull();
    }

    /// <summary>
    /// 调用参数解析器，不触达 dotnet new
    /// </summary>
    /// <param name="args">命令行参数</param>
    /// <returns>是否接受，以及错误信息</returns>
    private static (bool Accepted, string? Error) InvokeNewParse(string[] args)
    {
        var parse = typeof(NewCommand).GetMethod("TryParse", BindingFlags.NonPublic | BindingFlags.Static)!;
        var parameters = new object?[] { args, null, null };
        var accepted = (bool)parse.Invoke(null, parameters)!;
        return (accepted, parameters[2] as string);
    }
}
