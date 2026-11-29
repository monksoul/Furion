// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Loading;

/// <summary>
/// 共享契约归属桶
/// </summary>
/// <param name="Contracts">契约程序集简单名清单</param>
/// <param name="Directory">归属插件安装目录，空表示当前没有定位目录</param>
internal sealed record FurionContractBucket(FrozenSet<string> Contracts, string? Directory);
