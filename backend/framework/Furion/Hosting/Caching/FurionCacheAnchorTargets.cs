// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Hosting.Caching;

/// <summary>
/// 缓存锚点要清理的框架内部类型名清单
/// </summary>
/// <remarks>
/// 类型取不到时锚点跳过或登记缺失目标，插件程序集可能保留引用到进程重启。
/// 升级 SDK 或目标框架时必须逐项复核清单。
/// </remarks>
internal static class FurionCacheAnchorTargets
{
    /// <summary>
    /// 参数绑定方法缓存宿主
    /// </summary>
    public const string ParameterBindingMethodCache = "Microsoft.AspNetCore.Http.ParameterBindingMethodCache";

    /// <summary>
    /// 缓存表达式编译器按模型类型闭合的嵌套泛型
    /// </summary>
    public const string CachedExpressionCompiler = "Microsoft.AspNetCore.Mvc.ViewFeatures.CachedExpressionCompiler+Compiler`2";

    /// <summary>
    /// 客户端校验器缓存
    /// </summary>
    public const string ClientValidatorCache = "Microsoft.AspNetCore.Mvc.ModelBinding.Validation.ClientValidatorCache";

    /// <summary>
    /// 对象校验器内部校验器表
    /// </summary>
    public const string ValidatorCache = "Microsoft.AspNetCore.Mvc.ModelBinding.Validation.ValidatorCache";

    /// <summary>
    /// 控制器激活器缓存
    /// </summary>
    public const string TypeActivatorCache = "Microsoft.AspNetCore.Mvc.Infrastructure.TypeActivatorCache";

    /// <summary>
    /// 类型描述符进程级表
    /// </summary>
    public const string TypeDescriptor = "System.ComponentModel.TypeDescriptor";

    /// <summary>
    /// 属性助手静态缓存
    /// </summary>
    public const string PropertyHelper = "Microsoft.Extensions.Internal.PropertyHelper";

    /// <summary>
    /// 视图模型助手泛型
    /// </summary>
    public const string HtmlHelper = "Microsoft.AspNetCore.Mvc.Rendering.IHtmlHelper`1";

    /// <summary>
    /// 视图数据字典泛型
    /// </summary>
    public const string ViewDataDictionary = "Microsoft.AspNetCore.Mvc.ViewFeatures.ViewDataDictionary`1";

    /// <summary>
    /// MVC 选项
    /// </summary>
    public const string MvcOptions = "Microsoft.AspNetCore.Mvc.MvcOptions";

    /// <summary>
    /// 接口描述缓存宿主
    /// </summary>
    public const string ApiDescriptionGroupCollectionProvider = "Microsoft.AspNetCore.Mvc.ApiExplorer.ApiDescriptionGroupCollectionProvider";

    /// <summary>
    /// MVC JSON 选项
    /// </summary>
    public const string MvcJsonOptions = "Microsoft.AspNetCore.Mvc.JsonOptions";

    /// <summary>
    /// HTTP JSON 选项
    /// </summary>
    public const string HttpJsonOptions = "Microsoft.AspNetCore.Http.Json.JsonOptions";

    /// <summary>
    /// JSON 动态发射成员访问器缓存
    /// </summary>
    public const string ReflectionEmitCachingMemberAccessor = "System.Text.Json.Serialization.Metadata.ReflectionEmitCachingMemberAccessor";

    /// <summary>
    /// JSON 默认类型信息解析器
    /// </summary>
    public const string DefaultJsonTypeInfoResolver = "System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver";

    /// <summary>
    /// 数据注解验证特性存储
    /// </summary>
    public const string ValidationAttributeStore = "System.ComponentModel.DataAnnotations.ValidationAttributeStore";

    /// <summary>
    /// 依赖注入激活器缓存宿主
    /// </summary>
    public const string ActivatorUtilities = "Microsoft.Extensions.DependencyInjection.ActivatorUtilities";

    /// <summary>
    /// 数组池泛型类型
    /// </summary>
    public const string ArrayPool = "System.Buffers.ArrayPool`1";

    /// <summary>
    /// 指标仪表类型
    /// </summary>
    public const string Metrics = "System.Diagnostics.Metrics.Meter";

    /// <summary>
    /// 宿主内存缓存类型
    /// </summary>
    public const string MemoryCache = "Microsoft.Extensions.Caching.Memory.MemoryCache";

    /// <summary>
    /// 进程级应用数据槽宿主
    /// </summary>
    public const string AppContext = "System.AppContext";

    /// <summary>
    /// EF Core 服务提供器缓存宿主
    /// </summary>
    public const string EntityFramework = "Microsoft.EntityFrameworkCore.Internal.ServiceProviderCache";

    /// <summary>
    /// Json.NET 类型反射缓存宿主
    /// </summary>
    public const string JsonNetTypeReflector = "Newtonsoft.Json.Serialization.JsonTypeReflector";

    /// <summary>
    /// Json.NET 转换门面类型全名
    /// </summary>
    public const string JsonConvert = "Newtonsoft.Json.JsonConvert";

    /// <summary>
    /// 当前目标框架上必须可解析的目标类型全名
    /// </summary>
    public static IReadOnlyList<string> All { get; } =
    [
        ParameterBindingMethodCache,
        CachedExpressionCompiler,
        ClientValidatorCache,
        ValidatorCache,
        TypeActivatorCache,
        TypeDescriptor,
        PropertyHelper,
        MvcOptions,
        ApiDescriptionGroupCollectionProvider,
        MvcJsonOptions,
        HttpJsonOptions,
        ReflectionEmitCachingMemberAccessor,
        DefaultJsonTypeInfoResolver,
        HtmlHelper,
        ViewDataDictionary,
        ValidationAttributeStore,
        ActivatorUtilities,
        ArrayPool,
        Metrics,
        MemoryCache,
        AppContext
    ];
}
