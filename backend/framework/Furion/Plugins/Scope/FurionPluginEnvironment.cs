// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Scope;

/// <summary>
/// 插件环境的默认实现
/// </summary>
/// <remarks>
/// 安装目录与数据目录为绝对路径，不随当前工作目录变化。
/// </remarks>
internal sealed class FurionPluginEnvironment : IFurionPluginEnvironment
{
    /// <summary>
    /// 初始化插件环境
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="installPath">插件安装目录</param>
    /// <param name="dataPath">插件数据目录</param>
    /// <param name="configuration">插件配置节</param>
    /// <exception cref="ArgumentNullException">任一参数为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识、安装目录或数据目录为空或只含空白时抛出</exception>
    public FurionPluginEnvironment(string pluginId, string installPath, string dataPath, IConfiguration configuration)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        ArgumentException.ThrowIfNullOrWhiteSpace(installPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(dataPath);
        ArgumentNullException.ThrowIfNull(configuration);
        PluginId = pluginId;
        InstallPath = Path.GetFullPath(installPath);
        DataPath = Path.GetFullPath(dataPath);
        Configuration = configuration;
    }

    /// <inheritdoc />
    public string PluginId { get; }

    /// <inheritdoc />
    public string InstallPath { get; }

    /// <inheritdoc />
    public string DataPath { get; }

    /// <inheritdoc />
    public IConfiguration Configuration { get; }
}
