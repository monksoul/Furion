// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Identity;
using System.Collections;
using System.Text.RegularExpressions;

namespace Furion.Plugins.Manifest;

/// <summary>
/// 插件清单解析器
/// </summary>
/// <remarks>
/// 把清单 JSON 文本解析成插件清单并校验字段。
/// 清单通过校验后才能装载。
/// </remarks>
internal static partial class FurionPluginManifestParser
{
    /// <summary>
    /// 清单 <c>$schema</c> 的规范地址
    /// </summary>
    internal const string CanonicalSchemaUrl = "https://furion.net/schemas/furion-plugin.schema.json";

    /// <summary>
    /// 联系邮箱语法
    /// </summary>
    /// <returns>匹配邮箱的正则</returns>
    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$")]
    private static partial Regex ContactEmailSyntax();

    /// <summary>
    /// 事件桥事件类型名语法
    /// </summary>
    /// <remarks>
    /// 区分大小写。
    /// 简单名与带命名空间的全名都合法。
    /// </remarks>
    /// <returns>匹配事件名的正则</returns>
    [GeneratedRegex("^[A-Za-z_][A-Za-z0-9_.]*$")]
    private static partial Regex EventNameSyntax();

    /// <summary>
    /// 随包第三方依赖包标识语法
    /// </summary>
    /// <remarks>
    /// 与 NuGet 包标识一致，允许字母、数字、点、下划线与连字符。
    /// </remarks>
    /// <returns>匹配包标识的正则</returns>
    [GeneratedRegex("^[A-Za-z0-9]([A-Za-z0-9._-]*[A-Za-z0-9])?$")]
    private static partial Regex NugetPackageIdSyntax();

    /// <summary>
    /// 随包第三方依赖版本语法
    /// </summary>
    /// <remarks>
    /// 精确版本，允许语义化版本后缀与构建元数据。
    /// </remarks>
    /// <returns>匹配版本的正则</returns>
    [GeneratedRegex("^[A-Za-z0-9]([A-Za-z0-9.+_-]*[A-Za-z0-9])?$")]
    private static partial Regex NugetPackageVersionSyntax();

    /// <summary>
    /// 扩展元数据键语法
    /// </summary>
    /// <remarks>
    /// 至少两段，每段用小写字母、数字与连字符，如 com.acme.category。
    /// </remarks>
    /// <returns>匹配扩展键的正则</returns>
    [GeneratedRegex(@"^[a-z0-9]([a-z0-9-]*[a-z0-9])?(\.[a-z0-9]([a-z0-9-]*[a-z0-9])?)+$")]
    private static partial Regex ExtensionKeySyntax();

    /// <summary>
    /// UTF-8 BOM 前缀
    /// </summary>
    private static ReadOnlySpan<byte> Utf8Bom => [0xEF, 0xBB, 0xBF];

    /// <summary>
    /// 清单 JSON 反序列化选项
    /// </summary>
    /// <remarks>
    /// 解析时忽略大小写，允许尾随逗号和注释。
    /// </remarks>
    private static readonly JsonSerializerOptions s_options = new()
    {
        PropertyNameCaseInsensitive = true,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip
    };

    /// <summary>
    /// 清单 JSON 文档选项
    /// </summary>
    private static readonly JsonDocumentOptions s_documentOptions = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    /// <summary>
    /// 支持的 HTTP 方法集合
    /// </summary>
    private static readonly HashSet<string> s_httpMethods = new(StringComparer.OrdinalIgnoreCase)
    {
        "GET",
        "POST",
        "PUT",
        "DELETE",
        "PATCH",
        "HEAD",
        "OPTIONS",
        "QUERY"
    };

    /// <summary>
    /// 宿主保留、不得作为端口环境变量名的名称
    /// </summary>
    /// <remarks>
    /// 端口名会成为子进程的环境变量名，不能取这些保留名，否则会破坏子进程启动与鉴别。
    /// </remarks>
    private static readonly HashSet<string> s_reservedPortNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "PATH",
        "PATHEXT",
        "DOTNET_ROOT",
        "DOTNET_ROOT(x86)",
        "HOME",
        "USERPROFILE",
        "HOMEDRIVE",
        "HOMEPATH",
        "TEMP",
        "TMP",
        "TMPDIR",
        "LANG",
        "LC_ALL",
        "TZ",
        "SystemRoot",
        "windir",
        "ComSpec",
        "LD_LIBRARY_PATH",
        "DYLD_LIBRARY_PATH",
        "ASPNETCORE_ENVIRONMENT",
        "DOTNET_ENVIRONMENT",
        "ASPNETCORE_URLS",
        "DOTNET_URLS",
        FurionDefaults.PluginChannelTokenVariable,
        FurionDefaults.PluginChannelTokenHeaderVariable,
        FurionDefaults.PluginChannelChallengeHeaderVariable,
        FurionDefaults.PluginChannelChallengeResponseHeaderVariable,
        "FURION_PLUGIN_ID",
        "FURION_PLUGIN_DIR",
        "FURION_PLUGIN_DATA_DIR"
    };

    /// <summary>
    /// 解析并校验插件清单
    /// </summary>
    /// <param name="json">清单 JSON 文本</param>
    /// <returns>插件清单</returns>
    /// <exception cref="ArgumentNullException">清单 JSON 文本为空时抛出</exception>
    /// <exception cref="FurionPluginPackageException">JSON 非法或字段校验失败时抛出</exception>
    public static FurionPluginManifest Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        return ParseCore(Encoding.UTF8.GetBytes(json));
    }

    /// <summary>
    /// 解析并校验插件清单
    /// </summary>
    /// <param name="utf8Json">清单 JSON 的 UTF-8 字节</param>
    /// <returns>插件清单</returns>
    /// <exception cref="FurionPluginPackageException">JSON 非法、内容为空或字段校验失败时抛出</exception>
    public static FurionPluginManifest Parse(ReadOnlySpan<byte> utf8Json)
    {
        return utf8Json.IsEmpty
            ? throw FurionPluginPackageException.InvalidPackage(
                $"Invalid {FurionDefaults.ManifestFileName} JSON: Manifest JSON is empty.")
            : ParseCore(utf8Json);
    }

    /// <summary>
    /// 解析清单 JSON
    /// </summary>
    /// <remarks>
    /// 容忍开头的 UTF-8 BOM。
    /// 解析失败时在错误信息里指明缺失或非法的字段。
    /// </remarks>
    /// <param name="utf8Json">清单 JSON 的 UTF-8 字节</param>
    /// <returns>插件清单</returns>
    /// <exception cref="FurionPluginPackageException">JSON 非法或字段校验失败时抛出</exception>
    private static FurionPluginManifest ParseCore(ReadOnlySpan<byte> utf8Json)
    {
        if (utf8Json.StartsWith(Utf8Bom))
        {
            utf8Json = utf8Json[Utf8Bom.Length..];
        }

        var json = Encoding.UTF8.GetString(utf8Json);
        FurionPluginManifest manifest;
        try
        {
            manifest = JsonSerializer.Deserialize<FurionPluginManifest>(json, s_options) ??
                       throw new JsonException("Manifest JSON is empty.");
        }
        catch (Exception ex) when (ex is JsonException)
        {
            var detail = ex.InnerException is { } inner ? inner.Message : ex.Message;
            if (ex.Message.Contains("missing required properties", StringComparison.OrdinalIgnoreCase))
            {
                throw FurionPluginPackageException.InvalidManifest([detail]);
            }

            if (DescribeFieldConversionFailure(detail) is { } fieldFailure)
            {
                throw FurionPluginPackageException.InvalidManifest([fieldFailure]);
            }

            throw FurionPluginPackageException.InvalidPackage(
                $"Invalid {FurionDefaults.ManifestFileName} JSON: {detail}");
        }
        catch (ArgumentException ex)
        {
            throw FurionPluginPackageException.InvalidPackage(
                $"Invalid {FurionDefaults.ManifestFileName} JSON: {ex.Message}");
        }

        if (DeclaresFrontendIcon(json))
        {
            throw FurionPluginPackageException.InvalidManifest([
                "Field 'frontend.icon' is not supported; declare the plugin icon at the root with 'icon'."
            ]);
        }

        var errors = Validate(manifest);
        return errors.Count > 0
            ? throw FurionPluginPackageException.InvalidManifest(errors)
            : NormalizeManifest(manifest);
    }

    /// <summary>
    /// 判断清单的前端节是否声明了图标
    /// </summary>
    /// <param name="json">清单 JSON 文本</param>
    /// <returns>前端节声明图标时返回真</returns>
    private static bool DeclaresFrontendIcon(string json)
    {
        using var document = JsonDocument.Parse(json, s_documentOptions);
        if (document.RootElement.ValueKind is not JsonValueKind.Object)
        {
            return false;
        }

        foreach (var property in document.RootElement.EnumerateObject())
        {
            if (!string.Equals(property.Name, "frontend", StringComparison.OrdinalIgnoreCase)
                || property.Value.ValueKind is not JsonValueKind.Object)
            {
                continue;
            }

            foreach (var field in property.Value.EnumerateObject())
            {
                if (string.Equals(field.Name, "icon", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// 把字段值转换失败转成指名字段的说明
    /// </summary>
    /// <param name="detail">反序列化错误明细</param>
    /// <returns>字段说明，不是字段值转换失败时为空</returns>
    private static string? DescribeFieldConversionFailure(string detail)
    {
        if (!detail.Contains("could not be converted", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var pathStart = detail.IndexOf("Path: ", StringComparison.Ordinal);
        if (pathStart < 0)
        {
            return null;
        }

        var path = detail[(pathStart + 6)..];
        var separator = path.IndexOfAny([' ', '|']);
        if (separator > 0)
        {
            path = path[..separator];
        }

        if (string.IsNullOrEmpty(path) || !path.StartsWith("$.", StringComparison.Ordinal))
        {
            return null;
        }

        return string.Equals(path, "$.shape", StringComparison.Ordinal)
            ? $"Field '{path}' has an invalid value; allowed values are inProcess, process, frontend."
            : $"Field '{path}' has an invalid value.";
    }

    /// <summary>
    /// 规范化清单字段
    /// </summary>
    /// <remarks>
    /// 补全端点权限前缀。
    /// 把宿主程序集名统一为不带 .dll 的简单名。
    /// </remarks>
    /// <param name="manifest">已校验清单</param>
    /// <returns>规范化后的清单</returns>
    private static FurionPluginManifest NormalizeManifest(FurionPluginManifest manifest)
    {
        IReadOnlyList<string> hostAssemblies = manifest.HostAssemblies;
        if (hostAssemblies.Any(static name => name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)))
        {
            hostAssemblies = [.. hostAssemblies.Select(FurionContractNames.TrimDllExtension)];
        }

        if (manifest.Endpoints.Count == 0 && ReferenceEquals(hostAssemblies, manifest.HostAssemblies))
        {
            return manifest;
        }

        return new FurionPluginManifest
        {
            Schema = manifest.Schema,
            Id = manifest.Id,
            Name = manifest.Name,
            Version = manifest.Version,
            TargetFurionVersion = manifest.TargetFurionVersion,
            PackageSha256 = manifest.PackageSha256,
            Description = manifest.Description,
            Author = manifest.Author,
            Company = manifest.Company,
            Contact = manifest.Contact,
            License = manifest.License,
            Repository = manifest.Repository,
            Homepage = manifest.Homepage,
            Icon = manifest.Icon,
            Dependencies = manifest.Dependencies,
            NuGetPackages = manifest.NuGetPackages,
            Entry = manifest.Entry,
            Shape = manifest.Shape,
            IsSystem = manifest.IsSystem,
            Endpoints = manifest.Endpoints.Count == 0
                ? manifest.Endpoints
                : [
                    .. manifest.Endpoints.Select(endpoint => new FurionPluginEndpoint
                    {
                        Method = endpoint.Method,
                        Path = endpoint.Path,
                        Description = endpoint.Description,
                        Permission =
                            string.IsNullOrEmpty(endpoint.Permission)
                                ? endpoint.Permission
                                : FurionPluginCodeQualifier.Qualify(manifest.Id, endpoint.Permission),
                        Handler = endpoint.Handler,
                        File = endpoint.File,
                        Text = endpoint.Text,
                        ContentType = endpoint.ContentType,
                        Anonymous = endpoint.Anonymous,
                        Integrity = endpoint.Integrity,
                        InteropOnly = endpoint.InteropOnly,
                        Tags = endpoint.Tags,
                        InteropCallers = endpoint.InteropCallers,
                        Realms = endpoint.Realms
                    })
                ],
            Frontend = manifest.Frontend,
            Home = manifest.Home,
            MountAt = manifest.MountAt,
            Signature = manifest.Signature,
            Licensing = manifest.Licensing,
            SharedContracts = manifest.SharedContracts,
            HostAssemblies = hostAssemblies,
            AdministrationContracts = manifest.AdministrationContracts,
            TargetFrameworks = manifest.TargetFrameworks,
            Process = manifest.Process,
            Extensions = manifest.Extensions,
            Tags = manifest.Tags
        };
    }

    /// <summary>
    /// 判断是否形如命名空间加类型名的全名
    /// </summary>
    /// <param name="value">待校验文本</param>
    /// <returns>形如 A.B.C 时返回真</returns>
    private static bool IsValidTypeName(string value)
    {
        var segments = value.Split('.');
        if (segments.Length < 2)
        {
            return false;
        }

        foreach (var segment in segments)
        {
            if (segment.Length == 0 || (!char.IsLetter(segment[0]) && segment[0] != '_'))
            {
                return false;
            }

            foreach (var character in segment)
            {
                if (!char.IsLetterOrDigit(character) && character != '_')
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>
    /// 校验集合字段与集合项不为空
    /// </summary>
    /// <param name="manifest">已反序列化清单</param>
    /// <returns>全部校验错误</returns>
    private static List<string> ValidateCollections(FurionPluginManifest manifest)
    {
        var errors = new List<string>();
        AddIfNull(errors, manifest.Dependencies, "dependencies");
        AddIfNull(errors, manifest.NuGetPackages, "nugetPackages");
        AddIfNull(errors, manifest.Endpoints, "endpoints");
        AddIfNull(errors, manifest.SharedContracts, "sharedContracts");
        AddIfNull(errors, manifest.HostAssemblies, "hostAssemblies");
        AddIfNull(errors, manifest.AdministrationContracts, "administrationContracts");
        AddIfNull(errors, manifest.TargetFrameworks, "targetFrameworks");
        AddIfNull(errors, manifest.Tags, "tags");
        if (manifest.Process is { } processFields)
        {
            AddIfNull(errors, processFields.Command, "process.command");
            AddIfNull(errors, processFields.Arguments, "process.args");
            AddIfNull(errors, processFields.Ports, "process.ports");
            AddIfNull(errors, processFields.Events, "process.events");
        }

        if (manifest.Frontend is { } frontendFields)
        {
            AddIfNull(errors, frontendFields.ImmutablePaths, "frontend.immutablePaths");
            AddIfNull(errors, frontendFields.RewritePaths, "frontend.rewritePaths");
        }

        if (manifest.Endpoints is not null)
        {
            for (var index = 0; index < manifest.Endpoints.Count; index++)
            {
                var endpoint = manifest.Endpoints[index];
                if (endpoint is null)
                {
                    errors.Add($"endpoints[{index}] must not be null.");
                    continue;
                }

                AddIfNull(errors, endpoint.InteropCallers, $"endpoints[{index}].interopCallers");
                AddIfNull(errors, endpoint.Realms, $"endpoints[{index}].realms");
                AddIfNull(errors, endpoint.Tags, $"endpoints[{index}].tags");
                AddIfNullItem(errors, endpoint.InteropCallers, $"endpoints[{index}].interopCallers");
                AddIfNullItem(errors, endpoint.Realms, $"endpoints[{index}].realms");
            }
        }

        AddIfNullItem(errors, manifest.SharedContracts, "sharedContracts");
        AddIfNullItem(errors, manifest.HostAssemblies, "hostAssemblies");
        AddIfNullItem(errors, manifest.AdministrationContracts, "administrationContracts");
        AddIfNullItem(errors, manifest.TargetFrameworks, "targetFrameworks");
        AddIfNullItem(errors, manifest.Tags, "tags");

        if (manifest.Process is { } processItems)
        {
            AddIfNullItem(errors, processItems.Command, "process.command");
            AddIfNullItem(errors, processItems.Arguments, "process.args");
            AddIfNullItem(errors, processItems.Events, "process.events");
            if (processItems.Ports is not null)
            {
                for (var index = 0; index < processItems.Ports.Count; index++)
                {
                    if (processItems.Ports[index] is null)
                    {
                        errors.Add($"process.ports[{index}] must not be null.");
                    }
                }
            }
        }

        if (manifest.Frontend is { } frontendItems)
        {
            AddIfNullItem(errors, frontendItems.ImmutablePaths, "frontend.immutablePaths");
            AddIfNullItem(errors, frontendItems.RewritePaths, "frontend.rewritePaths");
        }

        return errors;
    }

    /// <summary>
    /// 集合字段为空时登记校验错误
    /// </summary>
    /// <param name="errors">错误清单</param>
    /// <param name="value">集合字段值</param>
    /// <param name="field">字段路径</param>
    private static void AddIfNull(List<string> errors, object? value, string field)
    {
        if (value is null)
        {
            errors.Add($"{field} must not be null; omit the field or use an empty array.");
        }
    }

    /// <summary>
    /// 集合项为空时登记校验错误
    /// </summary>
    /// <param name="errors">错误清单</param>
    /// <param name="values">集合字段值</param>
    /// <param name="field">字段路径</param>
    private static void AddIfNullItem(List<string> errors, IEnumerable? values, string field)
    {
        if (values is null)
        {
            return;
        }

        var index = 0;
        foreach (var value in values)
        {
            if (value is null)
            {
                errors.Add($"{field}[{index}] must not be null; remove the entry or use a value.");
            }

            index++;
        }
    }
}
