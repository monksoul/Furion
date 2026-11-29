// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Loading;

/// <summary>
/// 共享契约程序集异常
/// </summary>
/// <remarks>
/// 契约缺失或装载后被替换时抛出。
/// </remarks>
internal sealed class FurionSharedContractException : FurionException
{
    /// <summary>
    /// 共享契约缺失错误码
    /// </summary>
    internal const string MissingCode = "plugin.contract_missing";

    /// <summary>
    /// 共享契约已变更错误码
    /// </summary>
    internal const string ChangedCode = "plugin.contract_incompatible";

    /// <summary>
    /// 初始化共享契约缺失异常
    /// </summary>
    /// <param name="contract">契约程序集简单名</param>
    /// <param name="pluginId">归属插件标识</param>
    public FurionSharedContractException(string contract, string pluginId) : base(MissingCode, $"Shared contract assembly '{contract}' declared by plugin '{pluginId}' was not found in the plugin directory or any registered contract directory.")
    {
        Contract = contract;
        PluginId = pluginId;
    }

    /// <summary>
    /// 初始化共享契约已变更异常
    /// </summary>
    /// <remarks>
    /// 契约装入默认上下文后不能卸载，源文件被替换后必须重启宿主。
    /// </remarks>
    /// <param name="contract">契约程序集简单名</param>
    private FurionSharedContractException(string contract)
        : base(ChangedCode, $"Shared contract assembly '{contract}' changed on disk after it was loaded into the default context. Restart the host to load the new contract.")
    {
        Contract = contract;
        PluginId = string.Empty;
    }

    /// <summary>
    /// 创建共享契约已变更异常
    /// </summary>
    /// <param name="contract">契约程序集简单名</param>
    /// <returns>共享契约异常</returns>
    public static FurionSharedContractException Changed(string contract) => new(contract);

    /// <summary>
    /// 契约程序集简单名
    /// </summary>
    public string Contract { get; }

    /// <summary>
    /// 归属插件标识
    /// </summary>
    public string PluginId { get; }
}
