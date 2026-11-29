// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Discovery;

/// <summary>
/// 一份参与自动发现的程序集来源
/// </summary>
/// <remarks>
/// 只读取程序集的类型与简单名，不卸载程序集。
/// </remarks>
/// <param name="SourceId">来源标识</param>
/// <param name="PluginId">归属插件标识</param>
/// <param name="Assembly">来源程序集</param>
/// <param name="ContentFingerprint">内容指纹</param>
internal sealed record FurionDiscoverySource(string SourceId, string PluginId, Assembly Assembly, string ContentFingerprint)
{
    /// <summary>
    /// 创建插件程序集来源
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="assembly">插件运行时程序集</param>
    /// <returns>发现来源</returns>
    /// <exception cref="ArgumentNullException">插件标识或程序集为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    public static FurionDiscoverySource FromPluginAssembly(string pluginId, Assembly assembly)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        ArgumentNullException.ThrowIfNull(assembly);
        return new FurionDiscoverySource(pluginId, pluginId, assembly, assembly.ManifestModule.ModuleVersionId.ToString("N"));
    }
}
