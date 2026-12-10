// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Xml;
using System.Xml.XPath;

namespace Furion.Plugins.Documentation;

/// <summary>
/// 插件 XML 文档合并器
/// </summary>
/// <remarks>
/// 把多个目录下的程序集文档合并成一份文档，成员按标识去重。
/// 文档按不可信输入处理，禁止 DTD 与外部解析。
/// </remarks>
internal static class FurionPluginDocumentMerger
{
    /// <summary>
    /// 合并各目录下的 XML 文档
    /// </summary>
    /// <param name="assemblyName">合并文档的程序集名</param>
    /// <param name="directories">XML 文档所在目录</param>
    /// <returns>合并后的文档</returns>
    internal static XPathDocument Build(string assemblyName, IEnumerable<string> directories)
    {
        using var buffer = new MemoryStream();
        using (var writer = XmlWriter.Create(buffer, new XmlWriterSettings { Indent = false }))
        {
            writer.WriteStartDocument();
            writer.WriteStartElement("doc");
            writer.WriteStartElement("assembly");
            writer.WriteElementString("name", assemblyName);
            writer.WriteEndElement();
            writer.WriteStartElement("members");

            var seenMembers = new HashSet<string>(StringComparer.Ordinal);
            foreach (var file in EnumerateXmlFiles(directories))
            {
                AppendMembers(writer, file, seenMembers);
            }

            writer.WriteEndElement();
            writer.WriteEndElement();
            writer.WriteEndDocument();
        }

        buffer.Position = 0;
        return new XPathDocument(CreateSecureXmlReader(buffer));
    }

    /// <summary>
    /// 创建禁 DTD 的 XML 读取器
    /// </summary>
    /// <param name="stream">XML 内容流</param>
    /// <returns>XML 读取器</returns>
    private static XmlReader CreateSecureXmlReader(Stream stream) => XmlReader.Create(stream, new XmlReaderSettings
    {
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        CloseInput = false
    });

    /// <summary>
    /// 枚举各目录下的 XML 文档
    /// </summary>
    /// <param name="directories">目录集合</param>
    /// <returns>去重并排序后的文件路径</returns>
    private static IReadOnlyList<string> EnumerateXmlFiles(IEnumerable<string> directories)
    {
        var files = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var directory in directories)
        {
            try
            {
                foreach (var path in Directory.EnumerateFiles(directory, "*.xml", SearchOption.TopDirectoryOnly))
                {
                    files.Add(Path.GetFullPath(path));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or DirectoryNotFoundException or ArgumentException)
            {
            }
        }

        return files.OrderBy(static path => path, StringComparer.Ordinal).ToArray();
    }

    /// <summary>
    /// 把文档中的成员追加到合并文档
    /// </summary>
    /// <param name="writer">合并文档写入器</param>
    /// <param name="file">XML 文档路径</param>
    /// <param name="seenMembers">已写入的成员标识</param>
    private static void AppendMembers(XmlWriter writer, string file, HashSet<string> seenMembers)
    {
        XPathDocument document;
        try
        {
            using var stream = File.OpenRead(file);
            using var reader = CreateSecureXmlReader(stream);
            document = new XPathDocument(reader);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or XmlException)
        {
            return;
        }

        var members = document.CreateNavigator().Select("/doc/members/member");
        while (members.MoveNext())
        {
            var name = members.Current!.GetAttribute("name", string.Empty);
            if (name.Length > 0 && !seenMembers.Add(name))
            {
                continue;
            }

            members.Current.WriteSubtree(writer);
        }
    }
}
