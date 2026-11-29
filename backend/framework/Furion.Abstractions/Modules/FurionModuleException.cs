// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Modules;

/// <summary>
/// 模块装配失败异常
/// </summary>
/// <remarks>
/// 模块排序与两期执行失败都抛这个异常。
/// </remarks>
public sealed class FurionModuleException : FurionException
{
    /// <summary>
    /// 依赖成环错误码
    /// </summary>
    public const string CycleCode = "module.cycle";

    /// <summary>
    /// 依赖自身错误码
    /// </summary>
    public const string SelfDependencyCode = "module.self_dependency";

    /// <summary>
    /// 依赖缺失错误码
    /// </summary>
    public const string MissingCode = "module.missing";

    /// <summary>
    /// 重复发现错误码
    /// </summary>
    public const string DuplicateCode = "module.duplicate";

    /// <summary>
    /// 顺序冲突错误码
    /// </summary>
    public const string ConflictCode = "module.conflict";

    /// <summary>
    /// 装配失败错误码
    /// </summary>
    public const string FailedCode = "module.failed";

    /// <summary>
    /// 创建模块异常
    /// </summary>
    /// <param name="code">稳定错误码</param>
    /// <param name="message">人可读描述</param>
    /// <param name="innerException">内部异常，默认空</param>
    private FurionModuleException(string code, string message, Exception? innerException = null) : base(code, message, innerException)
    {
    }

    /// <summary>
    /// 依赖成环
    /// </summary>
    /// <param name="moduleNames">环路链路节点名，按发现顺序逐个列出</param>
    /// <param name="assemblyNames">链路各节点所在程序集简单名，与节点一一对应</param>
    /// <returns>模块异常</returns>
    /// <exception cref="ArgumentNullException">节点名或程序集名清单为 null 时抛出</exception>
    /// <exception cref="ArgumentException">节点名清单为空或与程序集名清单长度不同时抛出</exception>
    public static FurionModuleException Cycle(IReadOnlyList<string> moduleNames, IReadOnlyList<string> assemblyNames)
    {
        ArgumentNullException.ThrowIfNull(moduleNames);
        ArgumentNullException.ThrowIfNull(assemblyNames);
        if (moduleNames.Count == 0 || moduleNames.Count != assemblyNames.Count)
        {
            throw new ArgumentException("The module cycle chain must be non-empty and match the assembly list length.", nameof(moduleNames));
        }

        var chain = string.Join(" → ", moduleNames) + " → " + moduleNames[0];
        var locations = string.Join(", ", moduleNames.Select((name, index) => name + " (" + assemblyNames[index] + ")"));
        return new FurionModuleException(CycleCode, $"Module dependency cycle detected: {chain}. Nodes: {locations}.");
    }

    /// <summary>
    /// 模块依赖自身
    /// </summary>
    /// <param name="moduleName">模块类型全名</param>
    /// <returns>模块异常</returns>
    public static FurionModuleException SelfDependency(string moduleName) => new(SelfDependencyCode, $"Module '{moduleName}' declares a dependency on itself.");

    /// <summary>
    /// 引用的类型不是模块或者没被发现
    /// </summary>
    /// <param name="moduleName">声明依赖的模块类型全名</param>
    /// <param name="referencedTypeName">被引用的类型全名</param>
    /// <param name="declarationName">声明所在的参数名</param>
    /// <returns>模块异常</returns>
    public static FurionModuleException Missing(string moduleName, string referencedTypeName, string declarationName) => new(MissingCode, $"Module '{moduleName}' declares a {declarationName} dependency on '{referencedTypeName}' which is not a discovered module.");

    /// <summary>
    /// 同一模块类型被重复发现
    /// </summary>
    /// <param name="moduleName">模块类型全名</param>
    /// <param name="assemblyNames">重复发现所在程序集简单名</param>
    /// <returns>模块异常</returns>
    public static FurionModuleException Duplicate(string moduleName, IReadOnlyList<string> assemblyNames) => new(DuplicateCode, $"Module '{moduleName}' was discovered more than once in: {string.Join(", ", assemblyNames)}.");

    /// <summary>
    /// 插件模块与宿主模块的顺序冲突
    /// </summary>
    /// <remarks>
    /// 插件模块只能在本次发现的插件模块之间排序。
    /// </remarks>
    /// <param name="moduleName">模块类型全名</param>
    /// <param name="reason">冲突原因</param>
    /// <returns>模块异常</returns>
    public static FurionModuleException Conflict(string moduleName, string reason) => new(ConflictCode, $"Module '{moduleName}' ordering declaration conflicts with the platform gate order: {reason}");

    /// <summary>
    /// 模块缺少公共无参构造器
    /// </summary>
    /// <remarks>
    /// 不能用构造注入。
    /// 需要服务的模块在应用期从上下文的服务提供器取。
    /// </remarks>
    /// <param name="moduleName">模块类型全名</param>
    /// <returns>模块异常</returns>
    public static FurionModuleException ConstructorMissing(string moduleName) =>
        new(FailedCode, $"Module '{moduleName}' must declare a public parameterless constructor. Modules run their builder phase before the service provider exists and both phases share one instance, so constructor injection is not available; resolve services inside ConfigureBuilder/ConfigureApp through context.Services instead.");

    /// <summary>
    /// 模块执行失败
    /// </summary>
    /// <remarks>
    /// 模块失败即启动失败，不会跳过继续启动。
    /// </remarks>
    /// <param name="moduleName">模块类型全名</param>
    /// <param name="stage">失败阶段</param>
    /// <param name="innerException">内层原因</param>
    /// <returns>模块异常</returns>
    public static FurionModuleException Failed(string moduleName, string stage, Exception? innerException) => new(FailedCode, $"Module '{moduleName}' failed during {stage}.", innerException);

    /// <summary>
    /// 模块在限时内没有完成装配
    /// </summary>
    /// <remarks>
    /// 超时即放弃等待，宿主启动失败。
    /// </remarks>
    /// <param name="moduleName">模块类型全名</param>
    /// <param name="stage">没有完成的装配阶段</param>
    /// <param name="timeout">装配限时</param>
    /// <returns>模块异常</returns>
    public static FurionModuleException TimedOut(string moduleName, string stage, TimeSpan timeout) => new(FailedCode, $"Module '{moduleName}' did not complete during {stage} within {timeout.TotalSeconds:0.##}s and was abandoned; host startup fails fast.", null);
}
