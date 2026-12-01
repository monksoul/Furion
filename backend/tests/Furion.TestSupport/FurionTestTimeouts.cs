// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.TestSupport;

/// <summary>
/// 测试超时常量
/// </summary>
/// <remarks>
/// 用例特性统一引用本类。
/// 规模用例用 <see cref="Scale" /> 放宽上限，仍有封顶，挂死会被判失败。
/// </remarks>
public static class FurionTestTimeouts
{
    /// <summary>
    /// 默认上限，毫秒
    /// </summary>
    /// <remarks>
    /// 值为 3 分钟。
    /// </remarks>
    public const int Default = 180_000;

    /// <summary>
    /// 长时工具用例上限，毫秒
    /// </summary>
    /// <remarks>
    /// 值为 10 分钟，供真实模板生成、打包与外部进程用例使用。
    /// </remarks>
    public const int Extended = 600_000;

    /// <summary>
    /// 规模用例上限，毫秒
    /// </summary>
    /// <remarks>
    /// 值为 40 分钟。
    /// </remarks>
    public const int Scale = 2_400_000;
}
