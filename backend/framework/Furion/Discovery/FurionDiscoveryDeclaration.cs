// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Discovery;

/// <summary>
/// 一条能力发现声明
/// </summary>
/// <remarks>
/// 按特性、契约或清单类型之一匹配插件类型。
/// 装载回调返回的句柄在来源退役时释放。
/// </remarks>
internal sealed class FurionDiscoveryDeclaration
{
    /// <summary>
    /// 清单声明的类型全名集合
    /// </summary>
    private readonly HashSet<string> _manifestTypeNames;

    /// <summary>
    /// 初始化能力发现声明
    /// </summary>
    /// <param name="name">声明名</param>
    /// <param name="load">命中后的装载回调</param>
    /// <param name="contractType">目标契约类型，可为开放泛型，默认空</param>
    /// <param name="attributeType">目标特性类型，默认空</param>
    /// <param name="manifestTypeNames">清单声明的类型全名集合，默认空</param>
    /// <param name="unload">来源退役回调，默认空</param>
    /// <param name="naming">单条观测命名投影，默认空</param>
    /// <param name="namingMany">多条观测命名投影，一个命中可有多条记录，默认空</param>
    /// <param name="activatesPluginAtLoad">是否在装载期立即实例化插件类型，默认假</param>
    /// <exception cref="ArgumentNullException">声明名或装载回调为空时抛出</exception>
    /// <exception cref="ArgumentException">声明名为空、特性类型不合法或缺少匹配面时抛出</exception>
    public FurionDiscoveryDeclaration(string name, Func<FurionDiscoveryMatch, IFurionDiscoveryLoadHandle?> load, Type? contractType = null, Type? attributeType = null, IReadOnlyCollection<string>? manifestTypeNames = null, Action<FurionDiscoverySource, FurionDiscoveryRetireReason>? unload = null, Func<FurionDiscoveryMatch, (string Family, string? ContractTypeName)>? naming = null, Func<FurionDiscoveryMatch, IReadOnlyList<(string Family, string? ContractTypeName)>>? namingMany = null, bool activatesPluginAtLoad = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(load);
        if (attributeType is not null && !typeof(Attribute).IsAssignableFrom(attributeType))
        {
            throw new ArgumentException("The attribute type must derive from System.Attribute.", nameof(attributeType));
        }

        if (contractType is null && attributeType is null && manifestTypeNames is not { Count: > 0 })
        {
            throw new ArgumentException("A discovery declaration requires at least one match face.", nameof(contractType));
        }

        Name = name;
        Load = load;
        ContractType = contractType;
        AttributeType = attributeType;
        Unload = unload;
        Naming = naming;
        NamingMany = namingMany;
        ActivatesPluginAtLoad = activatesPluginAtLoad;
        _manifestTypeNames = manifestTypeNames is null ? new HashSet<string>(StringComparer.Ordinal) : [.. manifestTypeNames];
    }

    /// <summary>
    /// 声明名
    /// </summary>
    public string Name { get; }

    /// <summary>
    /// 目标契约类型
    /// </summary>
    public Type? ContractType { get; }

    /// <summary>
    /// 目标特性类型
    /// </summary>
    public Type? AttributeType { get; }

    /// <summary>
    /// 命中后的装载回调
    /// </summary>
    public Func<FurionDiscoveryMatch, IFurionDiscoveryLoadHandle?> Load { get; }

    /// <summary>
    /// 来源退役回调
    /// </summary>
    public Action<FurionDiscoverySource, FurionDiscoveryRetireReason>? Unload { get; }

    /// <summary>
    /// 单条观测命名投影
    /// </summary>
    public Func<FurionDiscoveryMatch, (string Family, string? ContractTypeName)>? Naming { get; }

    /// <summary>
    /// 多条观测命名投影
    /// </summary>
    public Func<FurionDiscoveryMatch, IReadOnlyList<(string Family, string? ContractTypeName)>>? NamingMany { get; }

    /// <summary>
    /// 是否在装载期立即实例化插件类型
    /// </summary>
    /// <remarks>
    /// 为真时装载由激活看门狗限时，超时按装载失败处理。
    /// </remarks>
    public bool ActivatesPluginAtLoad { get; }

    /// <summary>
    /// 读取类型在本声明下的命中
    /// </summary>
    /// <param name="source">发现来源</param>
    /// <param name="type">候选类型</param>
    /// <returns>命中清单，无命中为空</returns>
    public IReadOnlyList<FurionDiscoveryMatch> Match(FurionDiscoverySource source, Type type)
    {
        if (_manifestTypeNames.Count > 0 && type.FullName is { } typeName && _manifestTypeNames.Contains(typeName))
        {
            return [new FurionDiscoveryMatch(source, type, FurionDiscoveryDeclarationKind.Manifest, typeName)];
        }

        if (AttributeType is not null)
        {
            var attributes = type.GetCustomAttributesData();
            var matches = new List<FurionDiscoveryMatch>(attributes.Count);
            foreach (var attribute in attributes)
            {
                if (AttributeType.IsAssignableFrom(attribute.AttributeType))
                {
                    matches.Add(new FurionDiscoveryMatch(source, type, FurionDiscoveryDeclarationKind.Attribute, AttributeType.FullName));
                }
            }

            if (matches.Count > 0)
            {
                return matches;
            }
        }

        if (ContractType is not null && MatchesContract(type))
        {
            return [new FurionDiscoveryMatch(source, type, FurionDiscoveryDeclarationKind.Interface, ContractType.FullName)];
        }

        return [];
    }

    /// <summary>
    /// 判定类型是否命中契约面
    /// </summary>
    /// <param name="type">候选类型</param>
    /// <returns>是否命中</returns>
    private bool MatchesContract(Type type)
    {
        if (!ContractType!.IsGenericTypeDefinition)
        {
            return ContractType.IsAssignableFrom(type);
        }

        foreach (var implemented in type.GetInterfaces())
        {
            if (implemented.IsGenericType && implemented.GetGenericTypeDefinition() == ContractType)
            {
                return true;
            }
        }

        return false;
    }
}
