// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugin1.Contracts;

namespace Furion.Plugin1.Services;

/// <summary>
/// 问候服务实现
/// </summary>
public sealed class Greeter : IGreeter
{
    /// <inheritdoc />
    public string Greet(string name) => $"Hello, {name}.";
}
