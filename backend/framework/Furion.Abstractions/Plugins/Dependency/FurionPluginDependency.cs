// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Identity;
using System.Text.Json;

namespace Furion.Plugins.Dependency;

/// <summary>
/// 插件依赖声明
/// </summary>
/// <remarks>
/// 清单依赖数组里的一个元素，支持字符串与对象两种形态。
/// 字符串形态形如 "furion-sqlite&gt;=6.0.0&lt;7.0.0"。
/// 对象形态带标识、版本与选项三个字段，选项是消费方给提供者的参数。
/// </remarks>
public sealed record FurionPluginDependency
{
    /// <summary>
    /// 依赖插件的标识
    /// </summary>
    /// <remarks>
    /// 必填，格式须符合插件标识规则。
    /// </remarks>
    public required string Id
    {
        get;
        init => field = ValidateId(value);
    } = null!;

    /// <summary>
    /// 允许的最低版本
    /// </summary>
    /// <remarks>
    /// 为空表示不限制最低版本，判定时含本版本。
    /// </remarks>
    public FurionSemanticVersion? MinimumVersion { get; init; }

    /// <summary>
    /// 允许的最高版本
    /// </summary>
    /// <remarks>
    /// 为空表示不限制最高版本，判定时不含本版本。
    /// </remarks>
    public FurionSemanticVersion? MaximumVersion { get; init; }

    /// <summary>
    /// 版本约束原文
    /// </summary>
    /// <remarks>
    /// 对象形态版本字段的原文，如 "&gt;=1.0.0&lt;2.0.0"。
    /// 字符串形态为空。
    /// </remarks>
    public string? VersionSpec { get; init; }

    /// <summary>
    /// 消费方声明的参数
    /// </summary>
    /// <remarks>
    /// 对象形态选项字段的内容。
    /// 字符串形态为空。
    /// </remarks>
    public JsonElement? Options { get; init; }

    /// <summary>
    /// 是否来自对象形态的声明
    /// </summary>
    public bool IsObjectForm { get; init; }

    /// <summary>
    /// 版本约束的可读描述
    /// </summary>
    /// <remarks>
    /// 无约束时为 <c>any version</c>。
    /// </remarks>
    /// <value>版本区间的可读文本</value>
    public string ConstraintDescription
    {
        get
        {
            if (MinimumVersion is null)
            {
                return MaximumVersion is null ? "any version" : $"<{MaximumVersion}";
            }

            return MaximumVersion is null ? $">={MinimumVersion}" : $">={MinimumVersion} <{MaximumVersion}";
        }
    }

    /// <summary>
    /// 解析字符串形态的依赖声明
    /// </summary>
    /// <remarks>
    /// 形如 "furion-sqlite&gt;=1.0.0&lt;2.0.0"。
    /// 只写 "&lt;2.0.0" 时仅限制最高版本。
    /// 最低版本必须低于最高版本。
    /// </remarks>
    /// <param name="spec">依赖声明文本</param>
    /// <returns>解析出的依赖</returns>
    /// <exception cref="ArgumentNullException">文本为 null 时抛出</exception>
    /// <exception cref="ArgumentException">文本为空或只含空白、依赖声明非法时抛出</exception>
    internal static FurionPluginDependency Parse(string spec)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(spec);
        var minimumIndex = spec.IndexOf(">=", StringComparison.Ordinal);
        var maximumIndex = spec.IndexOf('<', minimumIndex >= 0 ? minimumIndex + 2 : 0);

        string idPart;
        FurionSemanticVersion? minimum = null;
        FurionSemanticVersion? maximum = null;
        if (minimumIndex >= 0)
        {
            idPart = spec[..minimumIndex];
            var minimumText = spec[(minimumIndex + 2)..(maximumIndex >= 0 ? maximumIndex : spec.Length)];
            if (!FurionSemanticVersion.TryParse(minimumText, out var parsedMinimum))
            {
                throw new ArgumentException($"Invalid minimum version '{minimumText}' in spec '{spec}'.", nameof(spec));
            }

            minimum = parsedMinimum;
        }
        else
        {
            idPart = maximumIndex >= 0 ? spec[..maximumIndex] : spec;
        }

        if (maximumIndex >= 0)
        {
            var maximumText = spec[(maximumIndex + 1)..];
            if (!FurionSemanticVersion.TryParse(maximumText, out var parsedMaximum))
            {
                throw new ArgumentException($"Invalid maximum version '{maximumText}' in spec '{spec}'.", nameof(spec));
            }

            maximum = parsedMaximum;
        }

        var id = ValidateId(idPart);
        if (minimum is not null && maximum is not null && minimum >= maximum)
        {
            throw new ArgumentException($"Minimum version must be lower than maximum in spec '{spec}'.", nameof(spec));
        }

        return new FurionPluginDependency { Id = id, MinimumVersion = minimum, MaximumVersion = maximum };
    }

    /// <summary>
    /// 解析字符串或对象形态的依赖声明节点
    /// </summary>
    /// <remarks>
    /// 对象节点要求标识必填，版本与选项可省略。
    /// </remarks>
    /// <param name="element">依赖声明的 JSON 节点</param>
    /// <returns>解析出的依赖</returns>
    /// <exception cref="ArgumentException">节点类型不符或依赖声明非法时抛出</exception>
    internal static FurionPluginDependency Parse(JsonElement element)
    {
        if (element.ValueKind is JsonValueKind.String)
        {
            return Parse(element.GetString()!);
        }

        if (element.ValueKind is not JsonValueKind.Object)
        {
            throw new ArgumentException("Dependency must be a string or an object.", nameof(element));
        }

        if (!element.TryGetProperty("id", out var idElement) || idElement.ValueKind is not JsonValueKind.String ||
            string.IsNullOrWhiteSpace(idElement.GetString()))
        {
            throw new ArgumentException("Dependency object 'id' is required.", nameof(element));
        }

        var id = ValidateId(idElement.GetString()!);
        FurionSemanticVersion? minimum = null;
        FurionSemanticVersion? maximum = null;
        string? versionSpec = null;
        if (element.TryGetProperty("version", out var versionElement) &&
            versionElement.ValueKind is not JsonValueKind.Null)
        {
            if (versionElement.ValueKind is not JsonValueKind.String)
            {
                throw new ArgumentException("Dependency object 'version' must be a string.", nameof(element));
            }

            versionSpec = versionElement.GetString()!;
            var combined = Parse(id + versionSpec);
            minimum = combined.MinimumVersion;
            maximum = combined.MaximumVersion;
        }

        JsonElement? options = null;
        if (element.TryGetProperty("options", out var optionsElement) &&
            optionsElement.ValueKind is not JsonValueKind.Null)
        {
            if (optionsElement.ValueKind is not JsonValueKind.Object)
            {
                throw new ArgumentException("Dependency object 'options' must be a JSON object.", nameof(element));
            }

            options = optionsElement.Clone();
        }

        return new FurionPluginDependency
        {
            Id = id,
            MinimumVersion = minimum,
            MaximumVersion = maximum,
            VersionSpec = versionSpec,
            Options = options,
            IsObjectForm = true
        };
    }

    /// <summary>
    /// 判断已安装版本是否满足本依赖
    /// </summary>
    /// <remarks>
    /// 最低版本含本版本，最高版本不含本版本。
    /// 已安装版本为空时，两端都不限制才返回真。
    /// </remarks>
    /// <param name="installedVersion">已安装的版本</param>
    /// <returns>满足时返回真</returns>
    public bool IsSatisfiedBy(FurionSemanticVersion? installedVersion) =>
        (MinimumVersion is null || (installedVersion is not null && installedVersion >= MinimumVersion)) &&
        (MaximumVersion is null || (installedVersion is not null && installedVersion < MaximumVersion));

    /// <summary>
    /// 比较两条依赖声明是否相等
    /// </summary>
    /// <remarks>
    /// 选项按 JSON 内容比较，不按解析实例比较。
    /// </remarks>
    /// <param name="other">另一条依赖声明</param>
    /// <returns>相等时返回真</returns>
    public bool Equals(FurionPluginDependency? other)
    {
        if (other is null)
        {
            return false;
        }

        if (ReferenceEquals(this, other))
        {
            return true;
        }

        return string.Equals(Id, other.Id, StringComparison.Ordinal)
            && Equals(MinimumVersion, other.MinimumVersion)
            && Equals(MaximumVersion, other.MaximumVersion)
            && string.Equals(VersionSpec, other.VersionSpec, StringComparison.Ordinal)
            && IsObjectForm == other.IsObjectForm
            && OptionsEqual(Options, other.Options);
    }

    /// <summary>
    /// 取依赖声明的哈希值
    /// </summary>
    /// <returns>哈希值</returns>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Id, StringComparer.Ordinal);
        hash.Add(MinimumVersion);
        hash.Add(MaximumVersion);
        hash.Add(VersionSpec, StringComparer.Ordinal);
        hash.Add(IsObjectForm);
        hash.Add(HashOptions(Options));
        return hash.ToHashCode();
    }

    /// <summary>
    /// 输出规范化的依赖声明
    /// </summary>
    /// <remarks>
    /// 例如 "furion-sqlite&gt;=1.0.0&lt;2.0.0"。
    /// </remarks>
    /// <returns>规范化声明文本</returns>
    public override string ToString()
    {
        if (MinimumVersion is null)
        {
            return MaximumVersion is null ? Id : $"{Id}<{MaximumVersion}";
        }

        return MaximumVersion is null ? $"{Id}>={MinimumVersion}" : $"{Id}>={MinimumVersion}<{MaximumVersion}";
    }

    /// <summary>
    /// 比较两个选项的 JSON 内容是否相等
    /// </summary>
    /// <param name="left">左侧选项</param>
    /// <param name="right">右侧选项</param>
    /// <returns>内容相等时返回真</returns>
    private static bool OptionsEqual(JsonElement? left, JsonElement? right)
    {
        if (left is null || right is null)
        {
            return left is null && right is null;
        }

        return JsonElement.DeepEquals(left.Value, right.Value);
    }

    /// <summary>
    /// 递归计算选项 JSON 的内容哈希
    /// </summary>
    /// <param name="options">选项 JSON</param>
    /// <returns>内容哈希，选项为空时为 0</returns>
    private static int HashOptions(JsonElement? options) =>
        options is null ? 0 : HashElement(options.Value);

    /// <summary>
    /// 递归计算单个 JSON 元素的内容哈希
    /// </summary>
    /// <param name="element">JSON 元素</param>
    /// <returns>内容哈希</returns>
    private static int HashElement(JsonElement element)
    {
        var hash = new HashCode();
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                hash.Add('o');
                foreach (var property in element.EnumerateObject().OrderBy(static property => property.Name, StringComparer.Ordinal))
                {
                    hash.Add(property.Name, StringComparer.Ordinal);
                    hash.Add(HashElement(property.Value));
                }

                break;
            case JsonValueKind.Array:
                hash.Add('a');
                foreach (var item in element.EnumerateArray())
                {
                    hash.Add(HashElement(item));
                }

                break;
            default:
                hash.Add(element.GetRawText(), StringComparer.Ordinal);
                break;
        }

        return hash.ToHashCode();
    }

    /// <summary>
    /// 校验并返回插件标识
    /// </summary>
    /// <param name="id">待校验的插件标识</param>
    /// <returns>合规的插件标识</returns>
    /// <exception cref="ArgumentException">标识不符合插件标识规则时抛出</exception>
    private static string ValidateId(string id)
    {
        return !FurionPluginIds.IsValid(id)
            ? throw new ArgumentException($"Invalid plugin id '{id}' in dependency spec.", nameof(id))
            : id;
    }
}
