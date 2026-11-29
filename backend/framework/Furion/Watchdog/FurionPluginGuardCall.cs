// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Watchdog;

/// <summary>
/// 一次插件边界调用所需的归属与限时信息
/// </summary>
/// <remarks>
/// 每次调用插件代码都要带上这份调用描述。
/// 归属标识为空或限时非正数时，守卫直接抛出异常。
/// 请求路径调用让执行上下文流动，后台路径调用不传递。
/// </remarks>
/// <param name="PluginId">被调用代码归属的插件标识，大脑自身用大脑标识</param>
/// <param name="Phase">调用阶段，取看门狗阶段常量</param>
/// <param name="Timeout">单次调用的限时上限</param>
/// <param name="Logger">日志记录器</param>
/// <param name="TimeProvider">时间提供器，控制限时与耗时，测试可注入假时钟</param>
/// <param name="FlowExecutionContext">是否让执行上下文随调用流动，默认假</param>
/// <param name="CancellationToken">调用方取消令牌</param>
internal readonly record struct FurionPluginGuardCall(
    string PluginId,
    string Phase,
    TimeSpan Timeout,
    ILogger Logger,
    TimeProvider TimeProvider,
    bool FlowExecutionContext = false,
    CancellationToken CancellationToken = default);
