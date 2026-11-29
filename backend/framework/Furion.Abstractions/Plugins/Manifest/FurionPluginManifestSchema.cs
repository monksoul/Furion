// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Manifest;

/// <summary>
/// 插件清单结构契约
/// </summary>
/// <remarks>
/// 描述 furion-plugin.json 结构的 JSON Schema 文本。
/// 开发期供编辑器补全、AI 生成和基础校验读取。
/// 最终校验以打包工具和安装期解析结果为准。
/// </remarks>
public static class FurionPluginManifestSchema
{
    /// <summary>
    /// Schema 嵌入资源名
    /// </summary>
    private const string ResourceName = "Furion.Plugins.furion-plugin.schema.json";

    /// <summary>
    /// 已加载的 Schema 文本
    /// </summary>
    private static string? s_text;

    /// <summary>
    /// Schema 文本
    /// </summary>
    /// <remarks>
    /// 同一进程内始终是同一份文本。
    /// </remarks>
    /// <exception cref="InvalidOperationException">内嵌的 Schema 资源缺失时抛出</exception>
    /// <value>JSON Schema draft 2020-12 文本</value>
    public static string Text => s_text ??= Load();

    /// <summary>
    /// 从程序集内嵌资源读取 Schema 文本
    /// </summary>
    /// <returns>Schema 文本</returns>
    /// <exception cref="InvalidOperationException">内嵌资源缺失时抛出</exception>
    private static string Load()
    {
        var assembly = typeof(FurionPluginManifestSchema).Assembly;
        using var stream = assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"Embedded plugin manifest schema '{ResourceName}' was not found.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
