// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Discovery;

/// <summary>
/// 类型被自动发现时使用的声明方式
/// </summary>
/// <remarks>
/// 特性是写在类型或成员上的方括号标记。
/// 同一种能力可以用不同写法声明。
/// </remarks>
public enum FurionDiscoveryDeclarationKind
{
    /// <summary>
    /// 未设置或旧数据无法识别
    /// </summary>
    Unknown = 0,

    /// <summary>
    /// 用特性声明
    /// </summary>
    Attribute = 1,

    /// <summary>
    /// 用接口实现声明
    /// </summary>
    Interface = 2,

    /// <summary>
    /// 用清单文件声明
    /// </summary>
    Manifest = 3,

    /// <summary>
    /// 由原生应用部件声明
    /// </summary>
    Native = 4
}
