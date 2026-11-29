// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using TUnit.Core.Interfaces;

namespace Furion.TestSupport;

/// <summary>
/// 重宿主测试类的类内并发上限
/// </summary>
/// <remarks>
/// 上限固定为 1，同一类的用例逐条执行。
/// 只约束本类用例，不提供跨类资源互斥。
/// </remarks>
public sealed class FurionHostParallelLimit : IParallelLimit
{
    /// <summary>
    /// 并发上限
    /// </summary>
    public int Limit => 1;
}
