// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Residue;
using Furion.Plugins.Runtime.ExternalProcess;

namespace Furion.Plugins.Registry;

/// <summary>
/// 插件注册中心可选集成
/// </summary>
/// <remarks>
/// 未装配时对应能力按缺失处理。
/// </remarks>
/// <param name="PackageSignature">包签名算法</param>
/// <param name="ExternalProcessHost">外部进程宿主，未启用时为空</param>
/// <param name="Catalog">插件目录，未装配时为空且无法解析依赖</param>
/// <param name="ResidueDiagnoser">卸载残留诊断器，未装配时为空</param>
/// <param name="TrustStore">作者受信库，未装配时为空</param>
/// <param name="Services">宿主服务提供器，未装配时为空</param>
internal sealed record FurionPluginRegistryIntegrations(
    IFurionPackageSignature PackageSignature,
    FurionExternalProcessHost? ExternalProcessHost,
    IFurionPluginCatalog? Catalog,
    FurionPluginResidueDiagnoser? ResidueDiagnoser,
    IFurionPackageTrustStore? TrustStore,
    IServiceProvider? Services);
