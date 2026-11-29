// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Mvc;
using Furion.Plugin1.Contracts;
using Furion.Plugins.Scope;
using Microsoft.AspNetCore.Mvc;

namespace Furion.Plugin1.Controllers;

/// <summary>
/// 示例控制器
/// </summary>
/// <remarks>
/// 标记 FurionController 后，前缀 /furion/{插件标识} 自动生成，不要手写。
/// </remarks>
[FurionController]
// 模板默认不要求认证：DevHost 不注册认证处理器，保留 [Authorize] 会让首次访问直接 401。
// 需要认证时取消下面一行注释，并在宿主里注册对应的认证方案。
// [Authorize]
public sealed class PluginController
{
    /// <summary>
    /// 当前插件身份
    /// </summary>
    private readonly IFurionPluginIdentity _identity;

    /// <summary>
    /// 问候服务
    /// </summary>
    private readonly IGreeter _greeter;

    /// <summary>
    /// 初始化示例控制器
    /// </summary>
    /// <param name="identity">当前插件身份</param>
    /// <param name="greeter">问候服务</param>
    public PluginController(IFurionPluginIdentity identity, IGreeter greeter)
    {
        _identity = identity;
        _greeter = greeter;
    }

    /// <summary>
    /// 问候端点
    /// </summary>
    /// <returns>问候文本</returns>
    [HttpGet("hello")]
    public string Hello() => $"hello from {_identity.PluginId}";

    /// <summary>
    /// 经依赖注入消费插件服务的端点
    /// </summary>
    /// <returns>问候服务产出的文本</returns>
    [HttpGet("greet")]
    public string Greet() => _greeter.Greet(_identity.PluginId);
}
