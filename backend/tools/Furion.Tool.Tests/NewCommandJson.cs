// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tool.Tests;

/// <summary>
/// new 子命令 JSON 信封的测试
/// </summary>
public sealed class NewCommandJson
{
    /// <summary>
    /// 验证 new 成功输出单行 JSON 信封
    /// </summary>
    [Test]
    public async Task New_JsonSuccess_EmitsSingleEnvelope()
    {
        CliAmbient.Globals = new CliGlobals(true, CliVerbosity.Quiet, false);
        var original = Console.Out;
        using var writer = new StringWriter();
        Console.SetOut(writer);
        try
        {
            CliOutput.WriteSuccess("new", new { name = "demo", output = "demo", shape = "ClassLibrary" });
        }
        finally
        {
            Console.SetOut(original);
        }

        var text = writer.ToString().TrimEnd('\r', '\n');
        await Assert.That(text).DoesNotContain("\n");
        await Assert.That(text).StartsWith("{\"ok\":true");
        await Assert.That(text).Contains("\"command\":\"new\"");
    }
}
