// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using System.Globalization;

namespace Furion.Tests;

/// <summary>
/// 路由参数绑定测试用的枚举
/// </summary>
/// <remarks>
/// 测试用枚举，验证枚举参数能否按请求值绑定。
/// 取值的数值按声明顺序从 0 开始。
/// </remarks>
public enum FurionRouteFixtureKind
{
    /// <summary>
    /// 第一种取值
    /// </summary>
    One,

    /// <summary>
    /// 第二种取值
    /// </summary>
    Two
}

/// <summary>
/// 路由测试用的请求体数据
/// </summary>
/// <remarks>
/// 两个属性都可缺省，缺省时 Name 为 null、Count 为 0。
/// 请求体按 JSON 属性名绑定。
/// </remarks>
public sealed class FurionRoutePayload
{
    /// <summary>
    /// 名称
    /// </summary>
    public string? Name { get; set; }

    /// <summary>
    /// 数量
    /// </summary>
    public int Count { get; set; }
}

/// <summary>
/// 路由处理器测试夹具
/// </summary>
/// <remarks>
/// 全部公开静态方法供分发器按清单里的处理器声明解析。
/// </remarks>
public static class RouteFixtures
{
    /// <summary>
    /// 回显字符串
    /// </summary>
    /// <param name="value">值</param>
    /// <returns>值</returns>
    public static string EchoString(string value) => value;

    /// <summary>
    /// 返回自定义 400 响应
    /// </summary>
    /// <returns>自定义 400 结果</returns>
    public static IResult ReturnCustomBadRequest() => Results.BadRequest("custom");

    /// <summary>
    /// 读请求体名称
    /// </summary>
    /// <param name="payload">请求体</param>
    /// <returns>名称</returns>
    public static string EchoPayloadName(FurionRoutePayload payload) => payload.Name ?? string.Empty;

    /// <summary>
    /// 回显整数
    /// </summary>
    /// <param name="id">值</param>
    /// <returns>值</returns>
    public static int EchoInt(int id) => id;

    /// <summary>
    /// 回显长整数
    /// </summary>
    /// <param name="id">值</param>
    /// <returns>值</returns>
    public static long EchoLong(long id) => id;

    /// <summary>
    /// 回显无符号整数
    /// </summary>
    /// <param name="id">值</param>
    /// <returns>值</returns>
    public static uint EchoUInt(uint id) => id;

    /// <summary>
    /// 回显无符号长整数
    /// </summary>
    /// <param name="id">值</param>
    /// <returns>值</returns>
    public static ulong EchoULong(ulong id) => id;

    /// <summary>
    /// 回显短整数
    /// </summary>
    /// <param name="id">值</param>
    /// <returns>值</returns>
    public static short EchoShort(short id) => id;

    /// <summary>
    /// 回显无符号短整数
    /// </summary>
    /// <param name="id">值</param>
    /// <returns>值</returns>
    public static ushort EchoUShort(ushort id) => id;

    /// <summary>
    /// 回显字节
    /// </summary>
    /// <param name="id">值</param>
    /// <returns>值</returns>
    public static byte EchoByte(byte id) => id;

    /// <summary>
    /// 回显有符号字节
    /// </summary>
    /// <param name="id">值</param>
    /// <returns>值</returns>
    public static sbyte EchoSByte(sbyte id) => id;

    /// <summary>
    /// 回显单精度浮点数
    /// </summary>
    /// <param name="value">值</param>
    /// <returns>值</returns>
    public static float EchoFloat(float value) => value;

    /// <summary>
    /// 回显双精度浮点数
    /// </summary>
    /// <param name="value">值</param>
    /// <returns>值</returns>
    public static double EchoDouble(double value) => value;

    /// <summary>
    /// 回显十进制数
    /// </summary>
    /// <param name="value">值</param>
    /// <returns>值</returns>
    public static decimal EchoDecimal(decimal value) => value;

    /// <summary>
    /// 回显布尔值
    /// </summary>
    /// <param name="flag">值</param>
    /// <returns>值</returns>
    public static bool EchoBool(bool flag) => flag;

    /// <summary>
    /// 回显字符
    /// </summary>
    /// <param name="c">值</param>
    /// <returns>值</returns>
    public static char EchoChar(char c) => c;

    /// <summary>
    /// 回显全局唯一标识
    /// </summary>
    /// <param name="id">值</param>
    /// <returns>值</returns>
    public static Guid EchoGuid(Guid id) => id;

    /// <summary>
    /// 回显日期时间
    /// </summary>
    /// <param name="when">值</param>
    /// <returns>值</returns>
    public static DateTime EchoDateTime(DateTime when) => when;

    /// <summary>
    /// 回显带时区日期时间
    /// </summary>
    /// <param name="when">值</param>
    /// <returns>值</returns>
    public static DateTimeOffset EchoDateTimeOffset(DateTimeOffset when) => when;

    /// <summary>
    /// 回显日期
    /// </summary>
    /// <param name="day">值</param>
    /// <returns>值</returns>
    public static DateOnly EchoDateOnly(DateOnly day) => day;

    /// <summary>
    /// 回显时间
    /// </summary>
    /// <param name="at">值</param>
    /// <returns>值</returns>
    public static TimeOnly EchoTimeOnly(TimeOnly at) => at;

    /// <summary>
    /// 回显枚举
    /// </summary>
    /// <param name="kind">值</param>
    /// <returns>值</returns>
    public static FurionRouteFixtureKind EchoEnum(FurionRouteFixtureKind kind) => kind;

    /// <summary>
    /// 回显必填整数
    /// </summary>
    /// <param name="id">值</param>
    /// <returns>文本</returns>
    public static string EchoRequired(int id) => id.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// 回显可空整数
    /// </summary>
    /// <param name="id">值</param>
    /// <returns>值</returns>
    public static int? EchoNullable(int? id) => id;

    /// <summary>
    /// 回显可空字符串
    /// </summary>
    /// <param name="name">值</param>
    /// <returns>值</returns>
    public static string? EchoNullableString(string? name) => name;

    /// <summary>
    /// 回显请求体名称
    /// </summary>
    /// <param name="payload">请求体负载</param>
    /// <returns>名称</returns>
    public static string EchoBody(FurionRoutePayload payload) => payload.Name ?? string.Empty;

    /// <summary>
    /// 回显请求体与查询混合绑定
    /// </summary>
    /// <param name="payload">请求体负载</param>
    /// <param name="tag">查询标记</param>
    /// <returns>拼接文本</returns>
    public static string EchoBodyAndQuery(FurionRoutePayload payload, string tag) => (payload.Name ?? string.Empty) + ":" + tag;

    /// <summary>
    /// 回显请求路径
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <returns>路径</returns>
    public static string EchoContext(HttpContext context) => context.Request.Path.Value ?? string.Empty;

    /// <summary>
    /// 回显取消令牌类型名
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>类型名</returns>
    public static string EchoToken(CancellationToken cancellationToken) => typeof(CancellationToken).Name;

    /// <summary>
    /// 回显组合绑定值
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <param name="value">简单值</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>值</returns>
    public static string EchoAll(HttpContext context, string value, CancellationToken cancellationToken) => value;

    /// <summary>
    /// 同步写入标记
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    public static void WriteVoid(HttpContext context) => context.Items["fired"] = true;

    /// <summary>
    /// 异步任务写入标记
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <returns>完成写入的任务</returns>
    public static Task WriteTask(HttpContext context)
    {
        context.Items["fired"] = true;
        return Task.CompletedTask;
    }

    /// <summary>
    /// 异步值任务写入标记
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <returns>完成写入的值任务</returns>
    public static ValueTask WriteValueTask(HttpContext context)
    {
        context.Items["fired"] = true;
        return ValueTask.CompletedTask;
    }

    /// <summary>
    /// 回显任务字符串
    /// </summary>
    /// <param name="value">值</param>
    /// <returns>值任务</returns>
    public static Task<string> EchoTask(string value) => Task.FromResult(value);

    /// <summary>
    /// 回显值任务字符串
    /// </summary>
    /// <param name="value">值</param>
    /// <returns>值任务</returns>
    public static ValueTask<string> EchoValueTask(string value) => ValueTask.FromResult(value);

    /// <summary>
    /// 返回字符串
    /// </summary>
    /// <returns>字符串</returns>
    public static string ReturnString() => "hello";

    /// <summary>
    /// 返回端点结果
    /// </summary>
    /// <returns>端点结果</returns>
    public static IResult ReturnIResult() => Results.Json(new { ok = true });

    /// <summary>
    /// 返回流
    /// </summary>
    /// <returns>流</returns>
    public static Stream ReturnStream() => new MemoryStream([1, 2, 3]);

    /// <summary>
    /// 返回字节数组
    /// </summary>
    /// <returns>字节数组</returns>
    public static byte[] ReturnBytes() => [4, 5, 6];

    /// <summary>
    /// 返回对象
    /// </summary>
    /// <returns>对象</returns>
    public static FurionRoutePayload ReturnObject() => new() { Name = "obj", Count = 7 };

    /// <summary>
    /// 返回空
    /// </summary>
    /// <returns>空</returns>
    public static string? ReturnNull() => null;

    /// <summary>
    /// 抛出未预期异常
    /// </summary>
    /// <returns>不返回</returns>
    /// <exception cref="InvalidOperationException">被分发器调用时抛出</exception>
    public static string ThrowUnexpected() => throw new InvalidOperationException("boom");

    /// <summary>
    /// 抛出路由异常
    /// </summary>
    /// <returns>不返回</returns>
    /// <exception cref="FurionPluginEndpointException">被分发器调用时抛出</exception>
    public static string ThrowRoute() => throw new FurionPluginEndpointException("route boom");

    /// <summary>
    /// 抛出取消异常
    /// </summary>
    /// <returns>不返回</returns>
    /// <exception cref="OperationCanceledException">被分发器调用时抛出</exception>
    public static string ThrowCancelled() => throw new OperationCanceledException("cancelled");

    /// <summary>
    /// 探测插件管理面
    /// </summary>
    /// <remarks>
    /// 命中与否只由可见面白名单决定。
    /// </remarks>
    /// <param name="context">HTTP 上下文</param>
    /// <returns>served 或 blocked</returns>
    public static string ProbeAdministration(HttpContext context) => context.RequestServices.GetService<IFurionPluginAdministration>() is null ? "blocked" : "served";

    /// <summary>
    /// 探测租户上下文
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <returns>served 或 blocked</returns>
    public static string ProbeTenant(HttpContext context) => context.RequestServices.GetService<IFurionTenant>() is null ? "blocked" : "served";

    /// <summary>
    /// 探测事件总线边界
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <returns>served 或 blocked</returns>
    public static string ProbeEventBus(HttpContext context) => context.RequestServices.GetService<IFurionEventBus>() is null ? "blocked" : "served";

    /// <summary>
    /// 探测事件观测缓冲边界
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <returns>served 或 blocked</returns>
    public static string ProbeEventBuffer(HttpContext context) => context.RequestServices.GetService<IFurionEventBuffer>() is null ? "blocked" : "served";

    /// <summary>
    /// 探测宿主配置
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <returns>served 或 blocked</returns>
    public static string ProbeConfiguration(HttpContext context) => context.RequestServices.GetService<IConfiguration>() is null ? "blocked" : "served";

    /// <summary>
    /// 探测宿主选项
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <returns>served 或 blocked</returns>
    public static string ProbeOptions(HttpContext context) => context.RequestServices.GetService<FurionOptions>() is null ? "blocked" : "served";

    /// <summary>
    /// 探测插件面提供器
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <returns>blocked 或 leaked</returns>
    public static string ProbeFacadeProvider(HttpContext context) => context.RequestServices.GetService<IFurionPluginIdentityProvider>() is null ? "blocked" : "leaked";

    /// <summary>
    /// 探测插件注册中心
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <returns>blocked 或 leaked</returns>
    public static string ProbeRegistry(HttpContext context) => context.RequestServices.GetService<IFurionPluginRegistry>() is null ? "blocked" : "leaked";

    /// <summary>
    /// 探测作用域工厂是否可绕行到宿主服务
    /// </summary>
    /// <remarks>
    /// 作用域工厂只覆盖插件自有注册。
    /// </remarks>
    /// <param name="context">HTTP 上下文</param>
    /// <returns>blocked 或 leaked</returns>
    public static string ProbeScopeFactory(HttpContext context)
    {
        var factory = context.RequestServices.GetService<IServiceScopeFactory>();
        if (factory is null)
        {
            return "blocked";
        }

        using var scope = factory.CreateScope();
        return scope.ServiceProvider.GetService<IFurionPluginIdentityProvider>() is null ? "blocked" : "leaked";
    }

    /// <summary>
    /// 读取请求插件自身的插件面标识
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <returns>插件面归属插件标识</returns>
    public static string ProbeOwnFacade(HttpContext context) => context.RequestServices.GetRequiredService<IFurionPluginIdentity>().PluginId;

    /// <summary>
    /// 读取插件自有的运行时注册
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <returns>动态注册值</returns>
    public static string ProbeDynamic(HttpContext context) => context.RequestServices.GetRequiredService<FurionRequestScopeMarker>().Value;

    /// <summary>
    /// 注册响应完成回调以探测宿主服务面
    /// </summary>
    /// <remarks>
    /// 响应完成后回调里取宿主服务提供器必须为空。
    /// </remarks>
    /// <param name="context">HTTP 上下文</param>
    /// <returns>文本</returns>
    public static string ProbeOnCompletedEscape(HttpContext context)
    {
        context.Response.OnCompleted(() =>
        {
            FurionOnCompletedProbe.Record(context.RequestServices.GetService<IFurionPluginIdentityProvider>() is null ? "blocked" : "leaked");
            return Task.CompletedTask;
        });
        return "scheduled";
    }

    /// <summary>
    /// 返回读取宿主服务的自定义结果
    /// </summary>
    /// <remarks>
    /// 自定义 IResult 在端点过滤管线之外执行，取宿主服务提供器必须为空。
    /// </remarks>
    /// <returns>端点结果</returns>
    public static IResult ProbeResultEscape() => new FurionResultEscapeProbe();
}

/// <summary>
/// 响应完成回调探测记录器
/// </summary>
/// <remarks>
/// 跨请求单次使用，测试必须在使用前调用 Reset。
/// 回调写入后由 WaitAsync 读取观测结果。
/// </remarks>
public static class FurionOnCompletedProbe
{
    /// <summary>
    /// 观测结果
    /// </summary>
    private static TaskCompletionSource<string> s_result = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>
    /// 清空记录
    /// </summary>
    public static void Reset() => s_result = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>
    /// 记录回调观测结果
    /// </summary>
    /// <param name="outcome">观测结果</param>
    public static void Record(string outcome) => s_result.TrySetResult(outcome);

    /// <summary>
    /// 等待回调观测结果
    /// </summary>
    /// <returns>观测结果</returns>
    public static Task<string> WaitAsync() => s_result.Task;
}

/// <summary>
/// 结果执行窗口探测结果
/// </summary>
/// <remarks>
/// ExecuteAsync 内读宿主服务面，可达回写 leaked，不可达回写 blocked。
/// </remarks>
public sealed class FurionResultEscapeProbe : IResult
{
    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">httpContext 为 null 时抛出</exception>
    public async Task ExecuteAsync(HttpContext httpContext)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        var leaked = httpContext.RequestServices.GetService<IFurionPluginIdentityProvider>() is not null;
        await httpContext.Response.WriteAsync(leaked ? "leaked" : "blocked", httpContext.RequestAborted);
    }
}

/// <summary>
/// 分发器必须拒绝的处理器测试夹具
/// </summary>
/// <remarks>
/// 每个方法代表一种不合法的处理器签名。
/// 分发器遇到这些签名时应报错，不得调用它们。
/// </remarks>
public static class RouteInvalidFixtures
{
    /// <summary>
    /// 引用参数处理器
    /// </summary>
    /// <param name="value">值</param>
    public static void RefOut(ref int value) => value = 1;

    /// <summary>
    /// 接口参数处理器
    /// </summary>
    /// <param name="services">服务提供器</param>
    /// <returns>文本</returns>
    public static string InterfaceParam(IServiceProvider services) => "x";

    /// <summary>
    /// 抽象参数处理器
    /// </summary>
    /// <param name="stream">流</param>
    /// <returns>文本</returns>
    public static string AbstractParam(Stream stream) => "x";

    /// <summary>
    /// 泛型方法处理器
    /// </summary>
    /// <typeparam name="T">类型参数</typeparam>
    /// <returns>默认值</returns>
    public static T Generic<T>() => default!;
}

/// <summary>
/// 重载歧义路由处理器测试夹具
/// </summary>
/// <remarks>
/// 两个同名方法参数不同，用来验证重载导致的路由歧义。
/// 分发器遇到重载时必须拒绝注册。
/// </remarks>
public static class RouteOverloadedFixtures
{
    /// <summary>
    /// 无参重载
    /// </summary>
    public static void Overloaded()
    {
    }

    /// <summary>
    /// 带参重载
    /// </summary>
    /// <param name="value">值</param>
    public static void Overloaded(int value)
    {
    }
}

/// <summary>
/// 入口类型路由处理器测试夹具
/// </summary>
/// <remarks>
/// 用来验证按入口类型解析静态处理器方法。
/// </remarks>
public sealed class RouteEntryFixtures
{
    /// <summary>
    /// 入口回显处理器
    /// </summary>
    /// <param name="value">值</param>
    /// <returns>值</returns>
    public static string EntryEcho(string value) => value;
}

/// <summary>
/// 插件看门狗路由处理器测试夹具
/// </summary>
/// <remarks>
/// 看门狗指监视处理器执行时间并在超时后放弃的组件。
/// 覆盖拒不结束的处理器与先写响应再挂起的处理器。
/// </remarks>
public static class WatchdogRouteFixtures
{
    /// <summary>
    /// 挂起处理器
    /// </summary>
    /// <remarks>
    /// 无视取消令牌，验证超时放弃。
    /// </remarks>
    public static async Task HangAsync() => await Task.Delay(TimeSpan.FromSeconds(30));

    /// <summary>
    /// 先写响应再挂起
    /// </summary>
    /// <remarks>
    /// 验证已开始响应后的断开连接。
    /// </remarks>
    /// <param name="context">HTTP 上下文</param>
    /// <returns>完成挂起的任务</returns>
    public static async Task HangAfterWriteAsync(HttpContext context)
    {
        await context.Response.WriteAsync("partial");
        await Task.Delay(TimeSpan.FromSeconds(30));
    }

    /// <summary>
    /// 快速异步处理器
    /// </summary>
    /// <remarks>
    /// 验证限时内正常完成的异步路径。
    /// </remarks>
    /// <returns>完成值</returns>
    public static async Task<string> QuickAsync()
    {
        await Task.Delay(TimeSpan.FromMilliseconds(30));
        return "quick";
    }
}
