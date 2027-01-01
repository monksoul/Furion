// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Responses;

namespace Furion.Plugins.Dependency;

/// <summary>
/// 插件依赖异常
/// </summary>
/// <remarks>
/// 依赖校验失败时抛出。
/// 标识列表随错误码列出涉及的插件。
/// </remarks>
public sealed class FurionPluginDependencyException : FurionException
{
    /// <summary>
    /// 依赖缺失错误码
    /// </summary>
    public const string MissingCode = "plugin.dependency.missing";

    /// <summary>
    /// 依赖被禁用错误码
    /// </summary>
    public const string DisabledCode = "plugin.dependency.disabled";

    /// <summary>
    /// 循环依赖错误码
    /// </summary>
    public const string CycleCode = "plugin.dependency.cycle";

    /// <summary>
    /// 依赖自身错误码
    /// </summary>
    public const string SelfCode = "plugin.dependency.self";

    /// <summary>
    /// 版本不满足错误码
    /// </summary>
    public const string VersionMismatchCode = "plugin.dependency.version_mismatch";

    /// <summary>
    /// 反向依赖阻止错误码
    /// </summary>
    public const string BlockedByCode = "plugin.dependency.blocked_by";

    /// <summary>
    /// 依赖链过深错误码
    /// </summary>
    public const string DepthExceededCode = "plugin.dependency.depth_exceeded";

    /// <summary>
    /// 创建插件依赖异常
    /// </summary>
    /// <param name="code">稳定错误码</param>
    /// <param name="message">英文错误描述</param>
    /// <param name="chain">关联的插件标识列表</param>
    /// <param name="details">结构化细节，默认空</param>
    private FurionPluginDependencyException(string code, string message, IReadOnlyList<string> chain, object? details = null) : base(code,
        message, details: details) => Chain = chain;

    /// <summary>
    /// 关联的插件标识列表
    /// </summary>
    /// <remarks>
    /// 内容随错误码不同，为插件标识、环路路径或反向依赖者。
    /// </remarks>
    public IReadOnlyList<string> Chain { get; }

    /// <summary>
    /// 创建依赖缺失异常
    /// </summary>
    /// <param name="pluginId">声明依赖的插件标识</param>
    /// <param name="dependencies">全部缺失的依赖标识</param>
    /// <returns>依赖缺失异常</returns>
    /// <exception cref="ArgumentNullException">依赖列表为空时抛出</exception>
    public static FurionPluginDependencyException Missing(string pluginId, IReadOnlyList<string> dependencies)
    {
        ArgumentNullException.ThrowIfNull(dependencies);
        var quoted = string.Join(", ", dependencies.Select(dependency => $"'{dependency}'"));
        return new(MissingCode, $"Plugin '{pluginId}' requires missing dependencies: {quoted}.", dependencies);
    }

    /// <summary>
    /// 创建依赖被禁用异常
    /// </summary>
    /// <param name="pluginId">声明依赖的插件标识</param>
    /// <param name="dependencies">全部被禁用的依赖标识</param>
    /// <returns>依赖被禁用异常</returns>
    /// <exception cref="ArgumentNullException">依赖列表为空时抛出</exception>
    public static FurionPluginDependencyException Disabled(string pluginId, IReadOnlyList<string> dependencies)
    {
        ArgumentNullException.ThrowIfNull(dependencies);
        var quoted = string.Join(", ", dependencies.Select(dependency => $"'{dependency}'"));
        return new(DisabledCode, $"Plugin '{pluginId}' requires disabled dependencies: {quoted}.", dependencies);
    }

    /// <summary>
    /// 创建循环依赖异常
    /// </summary>
    /// <param name="cycle">环路路径，至少两个插件</param>
    /// <returns>循环依赖异常</returns>
    /// <exception cref="ArgumentNullException">环路路径为 null 时抛出</exception>
    /// <exception cref="ArgumentException">环路路径少于两个插件时抛出</exception>
    public static FurionPluginDependencyException Cycle(IReadOnlyList<string> cycle)
    {
        ArgumentNullException.ThrowIfNull(cycle);
        return cycle.Count < 2
            ? throw new ArgumentException("A dependency cycle requires at least two plugins.", nameof(cycle))
            : new(CycleCode, $"Dependency cycle detected: {string.Join(" → ", cycle)}.", cycle);
    }

    /// <summary>
    /// 创建依赖自身异常
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <returns>依赖自身异常</returns>
    public static FurionPluginDependencyException Self(string pluginId) =>
        new(SelfCode, $"Plugin '{pluginId}' depends on itself.", [pluginId]);

    /// <summary>
    /// 创建依赖链过深异常
    /// </summary>
    /// <param name="pluginId">声明依赖的插件标识</param>
    /// <param name="maxDepth">允许的最大依赖深度</param>
    /// <returns>依赖链过深异常</returns>
    public static FurionPluginDependencyException DepthExceeded(string pluginId, int maxDepth) =>
        new(DepthExceededCode,
            $"Plugin '{pluginId}' has a dependency chain deeper than {maxDepth} levels; flatten the dependency graph before installing it.",
            [pluginId]);

    /// <summary>
    /// 创建版本不满足异常
    /// </summary>
    /// <param name="pluginId">声明依赖的插件标识</param>
    /// <param name="dependency">依赖标识</param>
    /// <param name="required">要求的版本区间</param>
    /// <param name="actual">已安装的版本</param>
    /// <returns>版本不满足异常</returns>
    public static FurionPluginDependencyException
        VersionMismatch(string pluginId, string dependency, string required, string actual) => new(VersionMismatchCode,
        $"Plugin '{pluginId}' requires '{dependency}' {required}, but installed version is '{actual}'.", [dependency]);

    /// <summary>
    /// 创建反向依赖阻止异常
    /// </summary>
    /// <param name="pluginId">被依赖的插件标识</param>
    /// <param name="dependents">全部反向依赖者</param>
    /// <returns>反向依赖阻止异常</returns>
    /// <exception cref="ArgumentNullException">反向依赖者列表为空时抛出</exception>
    public static FurionPluginDependencyException BlockedBy(string pluginId, IReadOnlyList<string> dependents)
    {
        ArgumentNullException.ThrowIfNull(dependents);
        var quoted = string.Join(", ", dependents.Select(dependent => $"'{dependent}'"));
        return new(BlockedByCode,
            $"Cannot proceed because {quoted} depend on '{pluginId}'. Uninstall or disable them first.", dependents,
            FurionResourceDenial.Conflict("dependents"));
    }
}
