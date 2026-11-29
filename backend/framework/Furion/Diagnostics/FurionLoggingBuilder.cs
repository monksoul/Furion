// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Diagnostics;

/// <summary>
/// 把服务集合包装成日志构建器
/// </summary>
/// <remarks>
/// 插件模块继续使用原生日志构建器扩展方法。
/// </remarks>
/// <param name="services">服务集合</param>
internal sealed class FurionLoggingBuilder(IServiceCollection services) : ILoggingBuilder
{
    /// <inheritdoc />
    public IServiceCollection Services { get; } = services;
}
