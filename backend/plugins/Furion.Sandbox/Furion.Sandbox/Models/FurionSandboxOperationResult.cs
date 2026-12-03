// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;

namespace Furion.Sandbox.Models;

/// <summary>
/// 插件管理操作结果
/// </summary>
/// <remarks>
/// 安装、升级与启用时依赖的插件在前。
/// 卸载与禁用时依赖它的插件在前。
/// </remarks>
/// <param name="Plugins">本次操作链的插件标识</param>
/// <param name="State">操作状态，默认 <c>completed</c>，卸载时为 <c>uninstalling</c></param>
public sealed record FurionSandboxOperationResult(IReadOnlyList<string> Plugins, string State = "completed")
{
    /// <summary>
    /// 由插件记录链构造操作结果
    /// </summary>
    /// <param name="chain">本次操作链的插件记录，按操作顺序排列</param>
    /// <param name="state">操作状态，默认 <c>completed</c></param>
    /// <returns>操作结果</returns>
    public static FurionSandboxOperationResult From(IReadOnlyList<FurionPluginRecord> chain, string state = "completed") => new(chain.Select(static record => record.PluginId).ToArray(), state);
}

/// <summary>
/// 作者不在受信库时的拒绝响应
/// </summary>
/// <remarks>
/// 插件包作者签名不在受信库时，安装或升级接口回 409。
/// 带 <c>approve</c> 重试需要批准受信作者的权限，缺少时回 403。
/// </remarks>
/// <param name="PluginId">插件标识</param>
/// <param name="Fingerprint">作者公钥指纹</param>
/// <param name="Signer">作者署名</param>
/// <param name="Code">稳定错误码</param>
/// <param name="Message">异常消息</param>
public sealed record FurionSandboxTrustDenial(string PluginId, string Fingerprint, string Signer, string Code, string Message);
