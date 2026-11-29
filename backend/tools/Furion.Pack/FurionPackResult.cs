// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Pack;

/// <summary>
/// 打包结果
/// </summary>
/// <param name="OutputPath">产物 .fpkg 文件绝对路径</param>
/// <param name="PluginId">清单声明的插件标识</param>
/// <param name="Version">清单声明的插件版本，未声明时为空</param>
/// <param name="EntryAssembly">清单声明的入口程序集相对路径，无入口时为空</param>
/// <param name="FileCount">写入包内的文件条目数，含清单</param>
/// <param name="Signed">是否已写入作者签名</param>
/// <param name="Fingerprint">作者公钥指纹，未签名时为空</param>
/// <param name="ExcludedProvidedAssemblies">宿主提供且未随包携带的程序集简单名，默认空</param>
/// <param name="Warnings">打包期提示清单，默认空</param>
internal sealed record FurionPackResult(
    string OutputPath,
    string PluginId,
    string? Version,
    string? EntryAssembly,
    int FileCount,
    bool Signed,
    string? Fingerprint,
    IReadOnlyList<string>? ExcludedProvidedAssemblies = null,
    IReadOnlyList<string>? Warnings = null);
