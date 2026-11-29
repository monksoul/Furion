// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using System.ComponentModel.DataAnnotations;
using System.Globalization;

namespace Furion.Tests;

/// <summary>
/// 原生控制器请求体负载
/// </summary>
/// <remarks>
/// 名称必填，数量为普通整数。
/// 测试用控制器，验证请求体绑定与数据校验。
/// </remarks>
public sealed class FurionControllerPayload
{
    /// <summary>
    /// 名称
    /// </summary>
    [Required]
    public string? Name { get; set; }

    /// <summary>
    /// 数量
    /// </summary>
    public int Count { get; set; }
}

/// <summary>
/// 原生控制器默认规则夹具
/// </summary>
/// <remarks>
/// 普通类、无基类、无路由特性、无谓词特性，动词、路由与绑定源全部由大脑自动生成。
/// </remarks>
[FurionController]
public sealed class FurionControllerFixture
{
    /// <summary>
    /// 返回回显标记
    /// </summary>
    /// <returns>标记</returns>
    public string GetEcho() => "echo";

    /// <summary>
    /// 延迟返回慢标记
    /// </summary>
    /// <param name="cancellationToken">请求取消令牌</param>
    /// <returns>慢标记</returns>
    public async Task<string> GetSlow(CancellationToken cancellationToken)
    {
        await Task.Delay(TimeSpan.FromMilliseconds(700), cancellationToken);
        return "slow";
    }

    /// <summary>
    /// 返回查询标记
    /// </summary>
    /// <returns>标记</returns>
    public string FindAll() => "find";

    /// <summary>
    /// 返回抓取标记
    /// </summary>
    /// <returns>标记</returns>
    public string FetchOne() => "fetch";

    /// <summary>
    /// 返回检索标记
    /// </summary>
    /// <returns>标记</returns>
    public string QueryOne() => "query";

    /// <summary>
    /// 返回新建名称
    /// </summary>
    /// <param name="payload">请求体负载</param>
    /// <returns>名称</returns>
    public string PostCreate(FurionControllerPayload payload) => payload.Name ?? string.Empty;

    /// <summary>
    /// 返回追加名称
    /// </summary>
    /// <param name="payload">请求体负载</param>
    /// <returns>名称</returns>
    public string AddOne(FurionControllerPayload payload) => payload.Name ?? string.Empty;

    /// <summary>
    /// 返回创建名称
    /// </summary>
    /// <param name="payload">请求体负载</param>
    /// <returns>名称</returns>
    public string CreateOne(FurionControllerPayload payload) => payload.Name ?? string.Empty;

    /// <summary>
    /// 返回插入名称
    /// </summary>
    /// <param name="payload">请求体负载</param>
    /// <returns>名称</returns>
    public string InsertOne(FurionControllerPayload payload) => payload.Name ?? string.Empty;

    /// <summary>
    /// 返回提交名称
    /// </summary>
    /// <param name="payload">请求体负载</param>
    /// <returns>名称</returns>
    public string SubmitOne(FurionControllerPayload payload) => payload.Name ?? string.Empty;

    /// <summary>
    /// 返回更新名称
    /// </summary>
    /// <param name="payload">请求体负载</param>
    /// <returns>名称</returns>
    public string PutUpdate(FurionControllerPayload payload) => payload.Name ?? string.Empty;

    /// <summary>
    /// 返回改写名称
    /// </summary>
    /// <param name="payload">请求体负载</param>
    /// <returns>名称</returns>
    public string UpdateOne(FurionControllerPayload payload) => payload.Name ?? string.Empty;

    /// <summary>
    /// 返回删除标记
    /// </summary>
    /// <returns>标记</returns>
    public string DeleteOne() => "delete";

    /// <summary>
    /// 返回移除标记
    /// </summary>
    /// <returns>标记</returns>
    public string RemoveOne() => "remove";

    /// <summary>
    /// 返回清空标记
    /// </summary>
    /// <returns>标记</returns>
    public string ClearAll() => "clear";

    /// <summary>
    /// 返回补丁标记
    /// </summary>
    /// <returns>标记</returns>
    public string PatchOne() => "patch";

    /// <summary>
    /// 返回头标记
    /// </summary>
    /// <returns>标记</returns>
    public string HeadMeta() => "head";

    /// <summary>
    /// 返回选项标记
    /// </summary>
    /// <returns>标记</returns>
    public string OptionsAll() => "options";

    /// <summary>
    /// 返回无谓词约束标记
    /// </summary>
    /// <remarks>
    /// 有意不书写谓词特性，钉住方法名未命中谓词前缀且默认谓词为空时不注入约束的原生语义。
    /// </remarks>
    /// <returns>标记</returns>
    public string Whatever() => "whatever";

    /// <summary>
    /// 返回无谓词约束的页面动作标记
    /// </summary>
    /// <remarks>
    /// 有意不书写谓词特性，钉住页面动作按原生语义接受任意谓词且不注入约束的约定。
    /// </remarks>
    /// <returns>标记</returns>
    public string Index() => "index";

    /// <summary>
    /// 供动作内部复用的辅助方法，不对外暴露端点
    /// </summary>
    /// <returns>辅助文本</returns>
    [NonAction]
    public string InternalHelper() => "helper";

    /// <summary>
    /// 返回标识文本
    /// </summary>
    /// <param name="id">标识</param>
    /// <returns>标识文本</returns>
    public string GetById(int id) => id.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// 返回显式查询绑定的名称
    /// </summary>
    /// <param name="payload">查询负载</param>
    /// <returns>名称</returns>
    public string GetQuery([FromQuery] FurionControllerPayload payload) => payload.Name ?? string.Empty;

    /// <summary>
    /// 返回显式请求体绑定的名称
    /// </summary>
    /// <param name="payload">请求体负载</param>
    /// <returns>名称</returns>
    public string PostBody([FromBody] FurionControllerPayload payload) => payload.Name ?? string.Empty;

    /// <summary>
    /// 返回校验通过的数量文本
    /// </summary>
    /// <param name="payload">请求体负载</param>
    /// <returns>数量文本</returns>
    public string PostValidated(FurionControllerPayload payload) => payload.Count.ToString(CultureInfo.InvariantCulture);
}

/// <summary>
/// 原生控制器显式路由夹具
/// </summary>
/// <remarks>
/// 类与方法均显式书写原生特性，大脑一分不改，原生语义原样生效。
/// </remarks>
[FurionController]
[Route("furion-fixture-explicit")]
public sealed class FurionControllerExplicitFixture
{
    /// <summary>
    /// 返回路由标识文本
    /// </summary>
    /// <param name="id">路由标识</param>
    /// <returns>标识文本</returns>
    [HttpGet("{id:int}")]
    public string GetDetail(int id) => id.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// 返回裸路由标记
    /// </summary>
    /// <remarks>
    /// 有意只写路由特性不写谓词，钉住显式路由不被干预且动作仍匹配任意谓词的行为。
    /// </remarks>
    /// <returns>标记</returns>
    [Route("[action]")]
    public string Bare() => "bare";

    /// <summary>
    /// 返回显式谓词与路径标记
    /// </summary>
    /// <param name="payload">请求负载</param>
    /// <returns>标记</returns>
    [HttpPost("submit")]
    public string Submit([FromBody] FurionControllerPayload payload) => payload.Name ?? string.Empty;
}

/// <summary>
/// 原生控制器名覆盖夹具
/// </summary>
/// <remarks>
/// 标记里写死控制器名 FurionRenamedFixture，覆盖由类名推导的名字。
/// </remarks>
[FurionController("FurionRenamedFixture")]
public sealed class FurionControllerNamedFixture
{
    /// <summary>
    /// 返回改名标记
    /// </summary>
    /// <returns>标记</returns>
    public string GetRenamed() => "renamed";
}

/// <summary>
/// 原生控制器重复标记夹具
/// </summary>
/// <remarks>
/// 显式书写 ApiController 特性时大脑不重复注入。
/// </remarks>
[FurionController]
[ApiController]
public sealed class FurionControllerApiControllerFixture
{
    /// <summary>
    /// 返回显式标记结果
    /// </summary>
    /// <returns>标记</returns>
    public string GetExplicit() => "explicit";
}

/// <summary>
/// 原生控制器筛选器夹具
/// </summary>
/// <remarks>
/// 类上贴测试筛选器，验证筛选器随控制器标记一同生效。
/// </remarks>
[FurionController]
[FurionControllerFixtureFilter]
public sealed class FurionControllerFilterFixture
{
    /// <summary>
    /// 返回筛选器标记
    /// </summary>
    /// <returns>标记</returns>
    public string GetFiltered() => "filtered";
}

/// <summary>
/// 原生控制器测试筛选器
/// </summary>
/// <remarks>
/// 动作执行时往响应头写入一个固定标记。
/// 读响应头即可判断筛选器是否运行。
/// </remarks>
public sealed class FurionControllerFixtureFilter : Attribute, IActionFilter
{
    /// <inheritdoc />
    public void OnActionExecuting(ActionExecutingContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.HttpContext.Response.Headers["x-furion-fixture-filter"] = "on";
    }

    /// <inheritdoc />
    public void OnActionExecuted(ActionExecutedContext context)
    {
    }
}

/// <summary>
/// 原生控制器抽象类夹具
/// </summary>
/// <remarks>
/// 抽象类不能成为控制器，发现时直接拒绝。
/// </remarks>
[FurionController]
public abstract class FurionControllerAbstractFixture
{
    /// <summary>
    /// 返回抽象标记
    /// </summary>
    /// <returns>标记</returns>
    public string GetAbstract() => "abstract";
}

/// <summary>
/// 原生控制器开放泛型夹具
/// </summary>
/// <remarks>
/// 开放泛型类不能成为控制器，发现时直接拒绝。
/// </remarks>
/// <typeparam name="T">类型参数</typeparam>
[FurionController]
public sealed class FurionControllerGenericFixture<T>
{
    /// <summary>
    /// 返回泛型标记
    /// </summary>
    /// <returns>标记</returns>
    public string GetGeneric() => "generic";
}

/// <summary>
/// 原生控制器排除夹具
/// </summary>
/// <remarks>
/// 同时贴控制器标记与 NonController 标记，排除标记优先。
/// </remarks>
[FurionController]
[NonController]
public sealed class FurionControllerExcludedFixture
{
    /// <summary>
    /// 返回排除标记
    /// </summary>
    /// <returns>标记</returns>
    public string GetExcluded() => "excluded";
}

/// <summary>
/// 贴了控制器标记的内部类夹具
/// </summary>
/// <remarks>
/// 用 internal 修饰而非 public。
/// 验证非 public 控制器类的发现与路由行为。
/// </remarks>
[FurionController]
internal sealed class FurionControllerInternalFixture
{
    /// <summary>
    /// 返回内部标记
    /// </summary>
    /// <returns>标记</returns>
    public string GetInternal() => "internal";
}

/// <summary>
/// 原生控制器未标记夹具
/// </summary>
/// <remarks>
/// 不带控制器标记，验证约定不干预未标记的类。
/// </remarks>
public sealed class FurionControllerUnmarkedFixture
{
    /// <summary>
    /// 返回未标记结果
    /// </summary>
    /// <returns>标记</returns>
    public string GetUnmarked() => "unmarked";
}

/// <summary>
/// 原生控制器经典控制器夹具
/// </summary>
/// <remarks>
/// 未贴标记，完全走原生判定与原生路由语义。
/// </remarks>
public sealed class FurionControllerClassicFixture : ControllerBase
{
    /// <summary>
    /// 返回经典标记
    /// </summary>
    /// <returns>标记</returns>
    public string GetClassic() => "classic";
}

/// <summary>
/// 原生控制器经典排除夹具
/// </summary>
/// <remarks>
/// 继承 ControllerBase 但贴 NonController 标记，排除标记优先。
/// </remarks>
[NonController]
public sealed class FurionControllerClassicExcludedFixture : ControllerBase
{
    /// <summary>
    /// 返回经典排除标记
    /// </summary>
    /// <returns>标记</returns>
    public string GetClassicExcluded() => "classic-excluded";
}

/// <summary>
/// 原生控制器尾缀剥离夹具
/// </summary>
/// <remarks>
/// 类名以 Service 结尾，路由段剥离尾缀，类名与控制器元数据分毫不动。
/// </remarks>
[FurionController]
public sealed class FurionSuffixUserService
{
    /// <summary>
    /// 返回用户档案标记
    /// </summary>
    /// <returns>标记</returns>
    public string GetProfile() => "profile";

    /// <summary>
    /// 返回新建用户标记
    /// </summary>
    /// <param name="payload">请求体负载</param>
    /// <returns>名称</returns>
    public string PostCreate(FurionControllerPayload payload) => payload.Name ?? string.Empty;
}

/// <summary>
/// 原生控制器尾缀剥离复数夹具
/// </summary>
/// <remarks>
/// 类名以 Services 结尾，路由段剥离尾缀得到 FurionSuffixOrder。
/// </remarks>
[FurionController]
public sealed class FurionSuffixOrderServices
{
    /// <summary>
    /// 返回订单标记
    /// </summary>
    /// <returns>标记</returns>
    public string GetOrders() => "orders";
}

/// <summary>
/// 原生控制器重复剥离夹具
/// </summary>
/// <remarks>
/// 类名由多个尾缀叠加，重复剥离至无可剥离，OrderServicesController 回退为 Order。
/// </remarks>
[FurionController]
public sealed class OrderServicesController
{
    /// <summary>
    /// 返回订单详情标记
    /// </summary>
    /// <returns>标记</returns>
    public string GetOrder() => "order";
}

/// <summary>
/// 原生控制器尾缀剥离控制器夹具
/// </summary>
/// <remarks>
/// 类名以 Controller 结尾，路由段剥离尾缀得到 FurionSuffixClassic。
/// </remarks>
[FurionController]
public sealed class FurionSuffixClassicController
{
    /// <summary>
    /// 返回经典标记
    /// </summary>
    /// <returns>标记</returns>
    public string GetClassic() => "suffix-classic";
}

/// <summary>
/// 原生控制器纯尾缀类名夹具
/// </summary>
/// <remarks>
/// 类名由尾缀构成且剥离结果为空，按按确定性规则生成路由段并记警告日志。
/// </remarks>
[FurionController]
public sealed class ServicesController
{
    /// <summary>
    /// 返回默认标记
    /// </summary>
    /// <returns>标记</returns>
    public string GetFallback() => "fallback";
}

/// <summary>
/// 原生控制器显式路由模板夹具
/// </summary>
/// <remarks>
/// 类上显式书写原生路由特性优先于一切由类名推导的约定。
/// </remarks>
[FurionController]
[Route("furion-route-explicit")]
public sealed class FurionControllerRouteFixture
{
    /// <summary>
    /// 返回显式路由标记
    /// </summary>
    /// <returns>标记</returns>
    public string GetRouted() => "routed";
}

/// <summary>
/// 原生控制器同段冲突夹具甲
/// </summary>
/// <remarks>
/// 未贴标记，仅在手工构造的应用模型里以注入标记的方式参与同段冲突验证。
/// </remarks>
public sealed class FurionConflictAlphaService
{
    /// <summary>
    /// 返回冲突标记
    /// </summary>
    /// <returns>标记</returns>
    public string GetAlpha() => "alpha";
}

/// <summary>
/// 原生控制器同段冲突夹具乙
/// </summary>
/// <remarks>
/// 与甲剥离出同一路由段，验证同段冲突直接失败。
/// </remarks>
public sealed class FurionConflictAlphaController
{
    /// <summary>
    /// 返回冲突标记
    /// </summary>
    /// <returns>标记</returns>
    public string GetBeta() => "beta";
}

/// <summary>
/// 原生控制器尾缀大小写夹具
/// </summary>
/// <remarks>
/// 尾缀匹配只按精确匹配，大小写不同即不剥离。
/// </remarks>
[FurionController]
public sealed class FurionSuffixCaseSERVICE
{
    /// <summary>
    /// 返回大小写标记
    /// </summary>
    /// <returns>标记</returns>
    public string GetCased() => "cased";
}

/// <summary>
/// 原生控制器方法可见性夹具
/// </summary>
/// <remarks>
/// 仅 public 实例方法成为动作，私有、受保护、内部、静态方法与标记 [NonAction] 的公开方法一律不暴露端点，与原生控制器发现规则一致。
/// </remarks>
[FurionController]
public class FurionControllerVisibilityFixture
{
    /// <summary>
    /// 返回可见标记
    /// </summary>
    /// <returns>标记</returns>
    public string GetVisible() => "visible";

    /// <summary>
    /// 标记为非动作的公开方法
    /// </summary>
    /// <returns>标记</returns>
    [NonAction]
    public string GetIgnored() => "ignored";

    /// <summary>
    /// 私有方法
    /// </summary>
    /// <returns>标记</returns>
    private string GetPrivate() => "private";

    /// <summary>
    /// 受保护方法
    /// </summary>
    /// <returns>标记</returns>
    protected string GetProtected() => "protected";

    /// <summary>
    /// 内部方法
    /// </summary>
    /// <returns>标记</returns>
    internal string GetInternal() => "internal";

    /// <summary>
    /// 公开静态方法
    /// </summary>
    /// <returns>标记</returns>
    public static string GetStatic() => "static";
}

/// <summary>
/// 原生控制器继承基类夹具
/// </summary>
/// <remarks>
/// 不贴标记的普通基类，其公开实例方法被派生控制器继承为动作，标记 [NonAction] 的方法不暴露。
/// </remarks>
public abstract class FurionControllerInheritanceBase
{
    /// <summary>
    /// 返回基类标记
    /// </summary>
    /// <returns>标记</returns>
    public string GetFromBase() => "base";

    /// <summary>
    /// 基类中非动作的公开方法
    /// </summary>
    /// <returns>标记</returns>
    [NonAction]
    public string GetIgnoredBase() => "ignored-base";
}

/// <summary>
/// 原生控制器继承派生夹具
/// </summary>
/// <remarks>
/// 继承普通基类的标记控制器，基类公开方法与自身公开方法同样成为动作，发现规则与原生控制器一致。
/// </remarks>
[FurionController]
public sealed class FurionControllerDerivedFixture : FurionControllerInheritanceBase
{
    /// <summary>
    /// 返回派生类标记
    /// </summary>
    /// <returns>标记</returns>
    public string GetFromDerived() => "derived";
}
