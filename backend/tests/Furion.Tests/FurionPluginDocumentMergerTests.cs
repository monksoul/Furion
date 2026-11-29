// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Documentation;

namespace Furion.Tests;

/// <summary>
/// 插件 XML 文档合并的对抗测试
/// </summary>
/// <remarks>
/// 合并结果供 IDE 与文档站读取，输入来自插件包的 XML 文档，必须按不可信内容处理。
/// </remarks>
public sealed class FurionPluginDocumentMergerTests
{
    /// <summary>
    /// 验证合并后的文档只保留去重后的成员
    /// </summary>
    [Test]
    public async Task Build_MergesMembersAcrossDirectories_WithoutDuplicates()
    {
        var first = TestHelpers.CreateTempDirectory();
        var second = TestHelpers.CreateTempDirectory();
        try
        {
            File.WriteAllText(Path.Combine(first, "Demo.xml"), """
                <?xml version="1.0" encoding="utf-8"?>
                <doc>
                  <members>
                    <member name="T:Demo.Alpha"><summary>alpha</summary></member>
                    <member name="M:Demo.Alpha.Run"><summary>run</summary></member>
                  </members>
                </doc>
                """);
            File.WriteAllText(Path.Combine(second, "Demo.xml"), """
                <?xml version="1.0" encoding="utf-8"?>
                <doc>
                  <members>
                    <member name="M:Demo.Alpha.Run"><summary>duplicate</summary></member>
                    <member name="T:Demo.Beta"><summary>beta</summary></member>
                  </members>
                </doc>
                """);

            var document = FurionPluginDocumentMerger.Build("Demo", [first, second]);

            var members = new List<string>();
            var navigator = document.CreateNavigator()!;
            var iterator = navigator.Select("/doc/members/member/@name");
            while (iterator.MoveNext())
            {
                members.Add(iterator.Current!.Value);
            }

            await Assert.That([.. members.OrderBy(static name => name, StringComparer.Ordinal)]).IsEquivalentTo(["M:Demo.Alpha.Run", "T:Demo.Alpha", "T:Demo.Beta"], CollectionOrdering.Matching);
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(first);
            TestHelpers.TryDeleteDirectory(second);
        }
    }

    /// <summary>
    /// 验证带 DTD 外部实体的文档被跳过，不会解析本地文件
    /// </summary>
    /// <remarks>
    /// 读取器禁止 DTD，合并按"读不动就跳过"处理。
    /// 断言重点是没有把外部文件内容带进合并结果，也没有让整次合并失败。
    /// </remarks>
    [Test]
    public async Task Build_DtdExternalEntity_IsSkippedWithoutReadingLocalFile()
    {
        var directory = TestHelpers.CreateTempDirectory();
        var secret = Path.Combine(Path.GetTempPath(), "furion-xxe-" + Guid.NewGuid().ToString("N") + ".txt");
        File.WriteAllText(secret, "top-secret");
        try
        {
            File.WriteAllText(Path.Combine(directory, "Demo.xml"), $"""
                <?xml version="1.0" encoding="utf-8"?>
                <!DOCTYPE doc [ <!ENTITY file SYSTEM "{secret}"> ]>
                <doc>
                  <members>
                    <member name="T:Demo.Alpha"><summary>&file;</summary></member>
                  </members>
                </doc>
                """);
            File.WriteAllText(Path.Combine(directory, "Clean.xml"), """
                <?xml version="1.0" encoding="utf-8"?>
                <doc>
                  <members>
                    <member name="T:Demo.Clean"><summary>clean</summary></member>
                  </members>
                </doc>
                """);

            var document = FurionPluginDocumentMerger.Build("Demo", [directory]);
            var navigator = document.CreateNavigator()!;

            await Assert.That(navigator.Select("/doc/members/member[@name='T:Demo.Alpha']").Count).IsEqualTo(0);
            await Assert.That(navigator.Select("/doc/members/member[@name='T:Demo.Clean']").Count).IsEqualTo(1);
            await Assert.That(navigator.OuterXml).DoesNotContain("top-secret");
        }
        finally
        {
            File.Delete(secret);
            TestHelpers.TryDeleteDirectory(directory);
        }
    }
}
