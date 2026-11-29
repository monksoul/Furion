// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Manifest.Localization;

/// <summary>
/// 清单多语言解析能力契约
/// </summary>
/// <remarks>
/// 按插件安装目录与基清单生成展示用的清单副本。
/// 语言查找顺序为请求语言、进程当前语言、英语、基清单。
/// 覆盖文件内容非法时跳过并记警告。
/// </remarks>
public interface IFurionManifestLocalizer
{
    /// <summary>
    /// 列出安装目录里可用的语言
    /// </summary>
    /// <remarks>
    /// 只扫描安装目录根级的覆盖文件。
    /// 目录不存在时返回空列表。
    /// </remarks>
    /// <param name="installPath">插件安装目录</param>
    /// <returns>语言名清单，统一小写并按字母排序</returns>
    /// <exception cref="ArgumentException">安装目录为空或只含空白时抛出</exception>
    IReadOnlyList<string> GetAvailableCultures(string installPath);

    /// <summary>
    /// 按语言解析本地化清单
    /// </summary>
    /// <remarks>
    /// 取查找顺序里第一个能用的覆盖文件，与基清单逐字段合并。
    /// 没有任何覆盖命中时回退基清单。
    /// </remarks>
    /// <param name="installPath">插件安装目录</param>
    /// <param name="baseManifest">基清单，默认语言的完整清单</param>
    /// <param name="culture">请求语言，可为空，为空时按查找顺序回退</param>
    /// <returns>合并后的展示清单</returns>
    /// <exception cref="ArgumentException">安装目录为空或只含空白时抛出</exception>
    /// <exception cref="ArgumentNullException">基清单为空时抛出</exception>
    FurionPluginManifest Resolve(string installPath, FurionPluginManifest baseManifest, string? culture);
}
