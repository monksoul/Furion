// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest.Localization;
using System.Text.RegularExpressions;

namespace Furion.Plugins.Manifest;

/// <summary>
/// 解析并校验插件清单的多语言覆盖文件
/// </summary>
/// <remarks>
/// 只允许 name、description 与 endpoints 三类字段，多出来的字段直接拒绝。
/// 语言名只接受字母、连字符与三位数字，如 zh、zh-Hans、es-419。
/// 覆盖里引用的端点必须在基清单里存在。
/// </remarks>
internal static partial class FurionManifestLocalizationParser
{
    /// <summary>
    /// 解析并校验多语言覆盖文件
    /// </summary>
    /// <param name="json">覆盖文件 JSON 文本</param>
    /// <param name="culture">文化名</param>
    /// <param name="baseManifest">基清单</param>
    /// <returns>覆盖声明</returns>
    /// <exception cref="ArgumentNullException">覆盖文件 JSON、文化名或基清单为空时抛出</exception>
    /// <exception cref="FurionPluginPackageException">覆盖文件不合法时抛出</exception>
    internal static FurionManifestLocalization ParseLocalization(string json, string culture, FurionPluginManifest baseManifest)
    {
        ArgumentNullException.ThrowIfNull(json);
        ArgumentNullException.ThrowIfNull(baseManifest);
        if (!IsValidCultureName(culture))
        {
            throw FurionPluginPackageException.InvalidManifest([$"Localization culture '{culture}' is invalid. Expected letters and optional hyphen segments."]);
        }

        var fileName = FurionManifestLocalizationFile.Name(culture);
        var errors = new List<string>();
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException ex)
        {
            throw FurionPluginPackageException.InvalidPackage($"{fileName} is not valid JSON: {ex.Message}");
        }

        using (document)
        {
            if (document.RootElement.ValueKind is not JsonValueKind.Object)
            {
                throw FurionPluginPackageException.InvalidManifest([$"{fileName} must be a JSON object."]);
            }

            var localization = ParseLocalizationCore(document.RootElement, culture, baseManifest, errors);
            if (errors.Count > 0)
            {
                throw FurionPluginPackageException.InvalidManifest(errors);
            }

            if (localization.Name is null && localization.Description is null && localization.Endpoints.Count == 0)
            {
                throw FurionPluginPackageException.InvalidManifest([$"{fileName} declares no localizable display fields."]);
            }

            return localization;
        }
    }

    /// <summary>
    /// 文化名正则
    /// </summary>
    /// <returns>匹配文化名的正则</returns>
    [GeneratedRegex("^[a-zA-Z]{2,3}(-[a-zA-Z]{2,8}|-[0-9]{3})*$", RegexOptions.CultureInvariant)]
    private static partial Regex CultureNameSyntax();

    /// <summary>
    /// 判断文化名是否合法
    /// </summary>
    /// <remarks>
    /// 区域性名称语法，如 zh、zh-Hans、en-US、es-419。
    /// </remarks>
    /// <param name="culture">文化名</param>
    /// <returns>合法时返回真</returns>
    /// <exception cref="ArgumentNullException">文化名为空时抛出</exception>
    internal static bool IsValidCultureName(string culture)
    {
        ArgumentNullException.ThrowIfNull(culture);
        return CultureNameSyntax().IsMatch(culture);
    }

    /// <summary>
    /// 解析覆盖文件
    /// </summary>
    /// <param name="root">覆盖文件根节点</param>
    /// <param name="culture">文化名</param>
    /// <param name="baseManifest">基清单</param>
    /// <param name="errors">校验错误收集器</param>
    /// <returns>覆盖声明</returns>
    private static FurionManifestLocalization ParseLocalizationCore(JsonElement root, string culture, FurionPluginManifest baseManifest, List<string> errors)
    {
        var fileName = FurionManifestLocalizationFile.Name(culture);
        var localization = new FurionManifestLocalization();
        foreach (var property in root.EnumerateObject())
        {
            switch (property.Name.ToLowerInvariant())
            {
                case "name":
                    if (property.Value.ValueKind is JsonValueKind.Null)
                    {
                        break;
                    }

                    if (property.Value.ValueKind is not JsonValueKind.String)
                    {
                        errors.Add($"Localization 'name' must be a string in {fileName}.");
                        break;
                    }

                    var name = property.Value.GetString();
                    if (string.IsNullOrWhiteSpace(name))
                    {
                        errors.Add($"Localization 'name' must not be blank in {fileName}.");
                        break;
                    }

                    localization = new FurionManifestLocalization { Name = name, Description = localization.Description, Endpoints = localization.Endpoints };
                    break;
                case "description":
                    if (property.Value.ValueKind is JsonValueKind.Null)
                    {
                        break;
                    }

                    if (property.Value.ValueKind is not JsonValueKind.String)
                    {
                        errors.Add($"Localization 'description' must be a string in {fileName}.");
                        break;
                    }

                    var description = property.Value.GetString();
                    if (string.IsNullOrWhiteSpace(description))
                    {
                        errors.Add($"Localization 'description' must not be blank in {fileName}.");
                        break;
                    }

                    localization = new FurionManifestLocalization { Name = localization.Name, Description = description, Endpoints = localization.Endpoints };
                    break;
                case "endpoints":
                    localization = new FurionManifestLocalization { Name = localization.Name, Description = localization.Description, Endpoints = ParseEndpointLocalizations(property.Value, culture, baseManifest, errors) };
                    break;
                default:
                    errors.Add($"Localization field '{property.Name}' is not allowed in {fileName}.");
                    break;
            }
        }

        return localization;
    }

    /// <summary>
    /// 解析端点覆盖清单
    /// </summary>
    /// <param name="element">端点覆盖节点</param>
    /// <param name="culture">文化名</param>
    /// <param name="baseManifest">基清单</param>
    /// <param name="errors">校验错误收集器</param>
    /// <returns>端点覆盖清单</returns>
    private static IReadOnlyList<FurionManifestEndpointLocalization> ParseEndpointLocalizations(JsonElement element, string culture, FurionPluginManifest baseManifest, List<string> errors)
    {
        var fileName = FurionManifestLocalizationFile.Name(culture);
        if (element.ValueKind is not JsonValueKind.Array)
        {
            errors.Add($"Localization 'endpoints' must be an array in {fileName}.");
            return [];
        }

        var endpoints = new List<FurionManifestEndpointLocalization>();
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in element.EnumerateArray())
        {
            if (item.ValueKind is not JsonValueKind.Object || !item.TryGetProperty("method", out var methodElement) || methodElement.ValueKind is not JsonValueKind.String || string.IsNullOrWhiteSpace(methodElement.GetString()) || !item.TryGetProperty("path", out var pathElement) || pathElement.ValueKind is not JsonValueKind.String || string.IsNullOrWhiteSpace(pathElement.GetString()))
            {
                errors.Add($"Endpoint localization 'method' and 'path' are required in {fileName}.");
                continue;
            }

            var method = methodElement.GetString()!;
            var path = pathElement.GetString()!;
            if (!keys.Add(method + " " + path))
            {
                errors.Add($"Duplicate endpoint localization '{method} {path}' in {fileName}.");
            }

            if (baseManifest.Endpoints.All(endpoint => !endpoint.Method.Equals(method, StringComparison.OrdinalIgnoreCase) || !endpoint.Path.Equals(path, StringComparison.OrdinalIgnoreCase)))
            {
                errors.Add($"Endpoint localization '{method} {path}' does not exist in the base manifest.");
            }

            foreach (var property in item.EnumerateObject())
            {
                if (property.Name.Equals("method", StringComparison.OrdinalIgnoreCase) || property.Name.Equals("path", StringComparison.OrdinalIgnoreCase) || property.Name.Equals("description", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                errors.Add($"Endpoint localization field '{property.Name}' is not allowed in {fileName}.");
            }

            string? description = null;
            if (item.TryGetProperty("description", out var descriptionElement) && descriptionElement.ValueKind is not JsonValueKind.Null)
            {
                if (descriptionElement.ValueKind is not JsonValueKind.String)
                {
                    errors.Add($"Endpoint localization 'description' must be a string in {fileName}.");
                }
                else
                {
                    description = descriptionElement.GetString();
                    if (string.IsNullOrWhiteSpace(description))
                    {
                        errors.Add($"Endpoint localization 'description' must not be blank in {fileName}.");
                        description = null;
                    }
                }
            }

            endpoints.Add(new FurionManifestEndpointLocalization { Method = method, Path = path, Description = description });
        }

        return endpoints;
    }
}
