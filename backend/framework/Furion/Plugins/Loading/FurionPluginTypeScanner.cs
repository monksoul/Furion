// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.Plugins.Runtime;
using Furion.Plugins.Scanning;

namespace Furion.Plugins.Loading;

/// <summary>
/// 插件扫描能力实现
/// </summary>
/// <remarks>
/// 扫描结果只含这个插件自己的类型，禁用或卸载过的插件查不到。
/// 类型名字来自可回收程序集加载上下文，即 ALC，卸载后不要长期持有。
/// </remarks>
/// <param name="host">插件装载宿主</param>
/// <param name="hub">自动发现中枢</param>
internal sealed class FurionPluginTypeScanner(IFurionPluginHost host, FurionDiscoveryHub hub) : IFurionPluginTypeScanner
{
    /// <inheritdoc />
    public IReadOnlyList<FurionActivePluginSnapshot> GetActivePluginAssemblies() => host.GetAssemblies();

    /// <inheritdoc />
    public IReadOnlyList<string> ScanTypes(FurionPluginTypeScanRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.PluginId);
        ArgumentNullException.ThrowIfNull(request.ContractType);
        return hub.ScanTypes(request.PluginId, request.ContractType);
    }

    /// <inheritdoc />
    public IReadOnlyList<FurionPluginAttributedType> ScanAttributedTypes(FurionPluginAttributeScanRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.PluginId);
        ArgumentNullException.ThrowIfNull(request.AttributeType);
        return !typeof(Attribute).IsAssignableFrom(request.AttributeType)
            ? throw new ArgumentException("The attribute type must derive from System.Attribute.", nameof(request))
            : hub.ScanAttributedTypes(request.PluginId, request.AttributeType);
    }
}
