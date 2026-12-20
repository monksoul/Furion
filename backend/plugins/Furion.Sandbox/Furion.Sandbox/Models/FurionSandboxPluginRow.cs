// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Sandbox.Models;

/// <summary>
/// 插件列表行
/// </summary>
/// <remarks>
/// 控制台列表页与管理脚本读取的最小字段集合。
/// 序列化后属性名为 camelCase。
/// </remarks>
/// <param name="PluginId">插件标识</param>
/// <param name="Name">展示名称</param>
/// <param name="Version">语义化版本</param>
/// <param name="State">运行状态小写标识</param>
/// <param name="Source">来源标识，installed 为安装账本，developer 为开发模式直载</param>
/// <param name="Slot">路由挂载槽位</param>
/// <param name="Shape">插件形状标识，inProcess 为进程内，process 为进程型，frontend 为纯前端</param>
/// <param name="System">是否系统级插件</param>
/// <param name="IconUrl">图标地址，可直接交给浏览器加载，未声明或路径越界时为空</param>
/// <param name="PublicPath">公开访问地址，未启用或无法解析时为空</param>
/// <param name="InstalledAtUtc">安装或升级时间，UTC 时间</param>
public sealed record FurionSandboxPluginRow(
    string PluginId,
    string Name,
    string Version,
    string State,
    string Source,
    string Slot,
    string Shape,
    bool System,
    string? IconUrl,
    string? PublicPath,
    DateTimeOffset InstalledAtUtc)
{
    /// <summary>
    /// 依赖当前插件的插件标识清单
    /// </summary>
    public IReadOnlyList<string> Dependents { get; init; } = [];

    /// <summary>
    /// 插件标签
    /// </summary>
    /// <remarks>
    /// 清单未声明时为空数组。
    /// </remarks>
    public IReadOnlyList<string> Tags { get; init; } = [];
}

/// <summary>
/// 插件列表响应
/// </summary>
/// <remarks>
/// 返回全部插件行，不分页。
/// </remarks>
/// <param name="Items">插件行数组</param>
public sealed record FurionSandboxPluginListResult(IReadOnlyList<FurionSandboxPluginRow> Items);

/// <summary>
/// 后台清理死信行
/// </summary>
/// <remarks>
/// 后台清理连续失败到上限后放弃，不再重试，残留文件需人工删除。
/// </remarks>
/// <param name="PluginId">插件标识</param>
/// <param name="Attempts">已尝试次数</param>
public sealed record FurionSandboxCleanupDeadLetterRow(string PluginId, int Attempts);
