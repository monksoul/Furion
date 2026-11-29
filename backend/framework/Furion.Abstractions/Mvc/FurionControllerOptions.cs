// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.Http;
using System.Collections.ObjectModel;

namespace Furion.Mvc;

/// <summary>
/// Furion 控制器选项
/// </summary>
/// <remarks>
/// 以下都是默认值，显式标注的路由与谓词特性优先。
/// </remarks>
public sealed class FurionControllerOptions
{
    /// <summary>
    /// 方法名前缀到 HTTP 谓词的映射表
    /// </summary>
    private IReadOnlyDictionary<string, string> _verbMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["Get"] = HttpMethods.Get,
        ["Find"] = HttpMethods.Get,
        ["Fetch"] = HttpMethods.Get,
        ["Query"] = HttpMethods.Get,
        ["Post"] = HttpMethods.Post,
        ["Add"] = HttpMethods.Post,
        ["Create"] = HttpMethods.Post,
        ["Insert"] = HttpMethods.Post,
        ["Submit"] = HttpMethods.Post,
        ["Put"] = HttpMethods.Put,
        ["Update"] = HttpMethods.Put,
        ["Delete"] = HttpMethods.Delete,
        ["Remove"] = HttpMethods.Delete,
        ["Clear"] = HttpMethods.Delete,
        ["Patch"] = HttpMethods.Patch,
        ["Head"] = HttpMethods.Head,
        ["Options"] = HttpMethods.Options
    };

    /// <summary>
    /// 方法名前缀到 HTTP 谓词的映射表
    /// </summary>
    /// <remarks>
    /// 默认内置常用前缀与谓词的映射。
    /// 最长前缀优先，忽略大小写，都没命中时取默认谓词。
    /// 校验后整体冻结为只读。
    /// </remarks>
    public IReadOnlyDictionary<string, string> VerbMap => _verbMap;

    /// <summary>
    /// 配置方法名前缀对应的 HTTP 谓词
    /// </summary>
    /// <param name="prefix">方法名前缀</param>
    /// <param name="method">HTTP 谓词</param>
    /// <exception cref="ArgumentNullException">前缀或谓词为 null 时抛出</exception>
    /// <exception cref="ArgumentException">前缀或谓词为空或只含空白时抛出</exception>
    /// <exception cref="NotSupportedException">冻结后修改时抛出</exception>
    public void SetVerb(string prefix, string method)
    {
        ThrowIfFrozen();
        ArgumentException.ThrowIfNullOrWhiteSpace(prefix);
        ArgumentException.ThrowIfNullOrWhiteSpace(method);
        var map = new Dictionary<string, string>(_verbMap, StringComparer.OrdinalIgnoreCase)
        {
            [prefix] = method
        };
        _verbMap = map;
    }

    /// <summary>
    /// 清空方法名前缀映射
    /// </summary>
    /// <exception cref="NotSupportedException">冻结后修改时抛出</exception>
    public void ClearVerbs()
    {
        ThrowIfFrozen();
        _verbMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 默认 HTTP 谓词
    /// </summary>
    /// <remarks>
    /// 默认空，方法名前缀没命中映射表时用它。
    /// 为空表示不注入谓词约束，动作按原生语义匹配任意谓词。
    /// 校验后不可再改。
    /// </remarks>
    /// <exception cref="NotSupportedException">冻结后修改时抛出</exception>
    public string DefaultVerb
    {
        get => _defaultVerb;
        set
        {
            ThrowIfFrozen();
            _defaultVerb = value;
        }
    }

    /// <summary>
    /// 控制器路由模板
    /// </summary>
    /// <remarks>
    /// 默认 [controller]，标记类没有书写路由特性时注入。
    /// 校验后不可再改。
    /// </remarks>
    /// <exception cref="NotSupportedException">冻结后修改时抛出</exception>
    public string ControllerRouteTemplate
    {
        get => _controllerRouteTemplate;
        set
        {
            ThrowIfFrozen();
            _controllerRouteTemplate = value;
        }
    }

    /// <summary>
    /// 动作路由模板
    /// </summary>
    /// <remarks>
    /// 默认 [action]，标记类的方法既没有书写路由特性也没有书写谓词特性时注入。
    /// 校验后不可再改。
    /// </remarks>
    /// <exception cref="NotSupportedException">冻结后修改时抛出</exception>
    public string ActionRouteTemplate
    {
        get => _actionRouteTemplate;
        set
        {
            ThrowIfFrozen();
            _actionRouteTemplate = value;
        }
    }

    /// <summary>
    /// 类名尾缀集合
    /// </summary>
    private IReadOnlyList<string> _routeSuffixes = ["Controller", "Service", "Services"];

    /// <summary>
    /// 默认 HTTP 谓词
    /// </summary>
    private string _defaultVerb = string.Empty;

    /// <summary>
    /// 控制器路由模板
    /// </summary>
    private string _controllerRouteTemplate = "[controller]";

    /// <summary>
    /// 动作路由模板
    /// </summary>
    private string _actionRouteTemplate = "[action]";

    /// <summary>
    /// 是否已冻结
    /// </summary>
    private bool _frozen;

    /// <summary>
    /// 类名尾缀集合
    /// </summary>
    /// <remarks>
    /// 默认 <c>Controller</c>、<c>Service</c>、<c>Services</c>。
    /// 生成路由段时按最长匹配从类名尾部剥离。
    /// </remarks>
    public IReadOnlyList<string> RouteSuffixes => _routeSuffixes;

    /// <summary>
    /// 追加一个类名尾缀
    /// </summary>
    /// <param name="suffix">类名尾缀</param>
    /// <exception cref="ArgumentNullException">尾缀为 null 时抛出</exception>
    /// <exception cref="ArgumentException">尾缀为空或只含空白时抛出</exception>
    /// <exception cref="NotSupportedException">冻结后修改时抛出</exception>
    public void AddRouteSuffix(string suffix)
    {
        ThrowIfFrozen();
        ArgumentException.ThrowIfNullOrWhiteSpace(suffix);
        _routeSuffixes = [.. _routeSuffixes, suffix];
    }

    /// <summary>
    /// 清空类名尾缀
    /// </summary>
    /// <exception cref="NotSupportedException">冻结后修改时抛出</exception>
    public void ClearRouteSuffixes()
    {
        ThrowIfFrozen();
        _routeSuffixes = [];
    }

    /// <summary>
    /// 校验配置是否合法
    /// </summary>
    /// <remarks>
    /// 校验通过后两个集合冻结为只读。
    /// </remarks>
    /// <exception cref="ArgumentNullException">路由模板或集合条目为 null 时抛出</exception>
    /// <exception cref="ArgumentException">路由模板或集合条目为空白时抛出</exception>
    internal void Validate()
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ControllerRouteTemplate);
        ArgumentException.ThrowIfNullOrWhiteSpace(ActionRouteTemplate);
        foreach (var suffix in RouteSuffixes)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(suffix);
        }

        foreach (var pair in VerbMap)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(pair.Key);
            ArgumentException.ThrowIfNullOrWhiteSpace(pair.Value);
        }

        Freeze();
    }

    /// <summary>
    /// 把两个集合冻结为只读快照
    /// </summary>
    private void Freeze()
    {
        _frozen = true;
        _verbMap = new ReadOnlyDictionary<string, string>(new Dictionary<string, string>(_verbMap, StringComparer.OrdinalIgnoreCase));
        _routeSuffixes = new ReadOnlyCollection<string>([.. _routeSuffixes]);
    }

    /// <summary>
    /// 已冻结时拒绝修改
    /// </summary>
    /// <exception cref="NotSupportedException">冻结后修改时抛出</exception>
    private void ThrowIfFrozen()
    {
        if (_frozen)
        {
            throw new NotSupportedException("Controller options are frozen after validation; change them only during host configuration.");
        }
    }

    /// <summary>
    /// 用另一份选项整体替换本选项的约定取值
    /// </summary>
    /// <remarks>
    /// 两个集合整体替换并保持只读。
    /// </remarks>
    /// <param name="source">来源选项</param>
    /// <exception cref="ArgumentNullException">来源选项为空时抛出</exception>
    internal void ReplaceWith(FurionControllerOptions source)
    {
        ArgumentNullException.ThrowIfNull(source);
        _controllerRouteTemplate = source.ControllerRouteTemplate;
        _actionRouteTemplate = source.ActionRouteTemplate;
        _defaultVerb = source.DefaultVerb;
        _verbMap = new ReadOnlyDictionary<string, string>(new Dictionary<string, string>(source._verbMap, StringComparer.OrdinalIgnoreCase));
        _routeSuffixes = new ReadOnlyCollection<string>([.. source._routeSuffixes]);
        _frozen = true;
    }
}
