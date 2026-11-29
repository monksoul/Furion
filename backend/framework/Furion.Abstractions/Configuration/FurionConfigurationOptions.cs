// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Configuration;

/// <summary>
/// 运行时配置写入的选项
/// </summary>
/// <remarks>
/// 只决定写入的值落到文件还是只留在进程里。
/// 默认写到大脑数据目录的 configuration.json，机密值加密后写出，重启后能恢复。
/// </remarks>
public sealed class FurionConfigurationOptions
{
    /// <summary>
    /// 保存方式
    /// </summary>
    /// <remarks>
    /// 默认保存到文件，写入落到大脑数据目录，重启后能恢复。
    /// 设为只留内存后，写入只在当前进程可见，重启即丢失。
    /// </remarks>
    public FurionConfigurationPersistence Persistence { get; set; } = FurionConfigurationPersistence.File;

    /// <summary>
    /// 检查保存方式取值是否有效
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">保存方式为 <see cref="FurionConfigurationPersistence.Unknown" /> 或未定义值时抛出</exception>
    internal void Validate()
    {
        if (!Enum.IsDefined(Persistence) || Persistence is FurionConfigurationPersistence.Unknown)
        {
            throw new ArgumentOutOfRangeException(nameof(Persistence), "Persistence must be File or Memory; Unknown is not accepted.");
        }
    }

    /// <summary>
    /// 用另一份选项整体替换本选项的取值
    /// </summary>
    /// <param name="source">来源选项</param>
    /// <exception cref="ArgumentNullException">来源选项为空时抛出</exception>
    internal void ReplaceWith(FurionConfigurationOptions source)
    {
        ArgumentNullException.ThrowIfNull(source);
        Persistence = source.Persistence;
    }
}
