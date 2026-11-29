// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Configuration;

/// <summary>
/// 运行时配置的配置源
/// </summary>
/// <param name="options">运行时设置选项，默认空</param>
public sealed class FurionConfigurationSource(FurionConfigurationOptions? options = null) : IConfigurationSource
{
    /// <inheritdoc />
    /// <exception cref="ArgumentOutOfRangeException">持久化方式非法时抛出</exception>
    public IConfigurationProvider Build(IConfigurationBuilder builder) => new FurionConfigurationProvider(options);
}
