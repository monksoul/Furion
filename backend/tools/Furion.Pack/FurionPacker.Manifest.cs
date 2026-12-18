// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Loading;
using Furion.Plugins.Manifest;
using Furion.Plugins.Storage;
using System.Globalization;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.Json.Nodes;

namespace Furion.Pack;

/// <summary>
/// 插件包清单读写分部
/// </summary>
internal sealed partial class FurionPacker
{
    /// <summary>
    /// 解析清单根对象
    /// </summary>
    /// <param name="manifestText">清单文本</param>
    /// <returns>清单根 JSON 对象</returns>
    /// <exception cref="FurionPackException">清单不是合法 JSON 对象时抛出</exception>
    private static JsonObject ParseManifestRoot(string manifestText)
    {
        var nodeOptions = new JsonNodeOptions { PropertyNameCaseInsensitive = true };
        var documentOptions = new JsonDocumentOptions
        {
            AllowTrailingCommas = true,
            CommentHandling = JsonCommentHandling.Skip
        };

        try
        {
            return JsonNode.Parse(TrimByteOrderMark(manifestText), nodeOptions, documentOptions) is not JsonObject root ? throw new FurionPackException("Manifest root must be a JSON object.", FurionPackCodes.PackageInvalid) : root;
        }
        catch (JsonException exception)
        {
            throw new FurionPackException("Manifest is not valid JSON.", exception, FurionPackCodes.PackageInvalid);
        }
    }

    /// <summary>
    /// 校验清单符合契约规则
    /// </summary>
    /// <remarks>
    /// 打包期和安装期用同一套清单校验规则。
    /// </remarks>
    /// <param name="manifestText">清单文本</param>
    /// <exception cref="FurionPackException">清单不符合契约规则时抛出</exception>
    private static FurionPluginManifest ValidateManifest(string manifestText)
    {
        try
        {
            return FurionPluginManifestParser.Parse(manifestText);
        }
        catch (FurionPluginPackageException exception)
        {
            var details = exception.Details is IReadOnlyList<string> { Count: > 0 } messages ? " " + string.Join(" ", messages) : string.Empty;
            throw new FurionPackException($"Plugin manifest is invalid: {exception.Message}{details}", exception, exception.Code);
        }
    }

    /// <summary>
    /// 校验声明的入口程序集随包携带
    /// </summary>
    /// <param name="entry">入口程序集相对路径，空表示未声明</param>
    /// <param name="files">随包携带的条目名到源文件映射</param>
    /// <exception cref="FurionPackException">入口程序集不在随包文件内时抛出</exception>
    private static void EnsureEntryFilePresent(string? entry, IReadOnlyDictionary<string, string> files)
    {
        if (string.IsNullOrWhiteSpace(entry))
        {
            return;
        }

        var normalized = entry.Replace('\\', '/');
        var carried = files.Keys.Any(name => string.Equals(name, normalized, StringComparison.OrdinalIgnoreCase)
            || name.EndsWith("/" + normalized, StringComparison.OrdinalIgnoreCase));
        if (!carried)
        {
            throw new FurionPackException($"Plugin manifest declares entry '{entry}' but the source directory does not carry it.", FurionPackCodes.PackageInvalidManifest);
        }
    }

    /// <summary>
    /// 校验清单声明的前端入口页随包携带
    /// </summary>
    /// <param name="manifest">已校验清单</param>
    /// <param name="files">随包携带的条目名到源文件映射</param>
    /// <exception cref="FurionPackException">入口页不在随包文件内时抛出</exception>
    private static void EnsureFrontendEntryPresent(FurionPluginManifest manifest, IReadOnlyDictionary<string, string> files)
    {
        if (manifest.Frontend is not { } frontend || string.IsNullOrWhiteSpace(frontend.Entry))
        {
            return;
        }

        var root = frontend.Path.Replace('\\', '/').Trim('/');
        var path = frontend.Entry.Replace('\\', '/').TrimStart('/');
        var normalized = string.IsNullOrEmpty(root) ? path : root + "/" + path;
        if (!files.Keys.Any(name => string.Equals(name.Replace('\\', '/'), normalized, StringComparison.OrdinalIgnoreCase)))
        {
            throw new FurionPackException(
                $"Plugin manifest declares frontend entry '{normalized}' but the source directory does not carry it. " +
                "Fix: build the frontend, copy its output into the declared frontend.path folder, or correct frontend.path/frontend.entry.",
                FurionPackCodes.PackageInvalidManifest);
        }
    }

    /// <summary>
    /// 校验进程型插件的包内启动命令随包携带
    /// </summary>
    /// <remarks>
    /// 只校验包内相对路径的命令与运行时宿主后的脚本。
    /// dotnet、node 这类运行时宿主不参与校验。
    /// </remarks>
    /// <param name="manifest">已校验清单</param>
    /// <param name="files">随包携带的条目名到源文件映射</param>
    /// <exception cref="FurionPackException">包内启动命令不在随包文件内时抛出</exception>
    private static void EnsureProcessCommandPresent(FurionPluginManifest manifest, IReadOnlyDictionary<string, string> files)
    {
        if (manifest.Process?.Command is not { Count: > 0 } command)
        {
            return;
        }

        var executable = command[0];
        string? target = null;
        if (FurionPluginPaths.IsPackageRelativeCommand(executable))
        {
            target = executable;
        }
        else if (FurionPluginPaths.IsRuntimeHostCommand(executable))
        {
            target = command.Skip(1).FirstOrDefault(argument =>
                !argument.StartsWith('-')
                && !Path.IsPathRooted(argument)
                && (argument.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)
                    || (FurionPluginPaths.IsNodeRuntimeHostCommand(executable)
                        && (argument.EndsWith(".js", StringComparison.OrdinalIgnoreCase)
                            || argument.EndsWith(".mjs", StringComparison.OrdinalIgnoreCase)
                            || argument.EndsWith(".cjs", StringComparison.OrdinalIgnoreCase)))));
        }

        if (target is null)
        {
            return;
        }

        var normalized = target.Replace('\\', '/');
        if (normalized.StartsWith("./", StringComparison.Ordinal))
        {
            normalized = normalized[2..];
        }

        if (!files.Keys.Any(name => string.Equals(name.Replace('\\', '/'), normalized, StringComparison.OrdinalIgnoreCase)))
        {
            throw new FurionPackException(
                $"Plugin process command or script '{target}' is a package-relative path but the source directory does not carry it. " +
                "Fix: publish the process plugin into the package folder and point process.command or its script argument at the published file.",
                FurionPackCodes.PackageInvalidManifest);
        }
    }

    /// <summary>
    /// 校验清单引用的端点静态文件随包携带
    /// </summary>
    /// <param name="manifest">已校验清单</param>
    /// <param name="files">随包携带的条目名到源文件映射</param>
    /// <exception cref="FurionPackException">端点文件不在随包文件内时抛出</exception>
    private static void EnsureEndpointFilesPresent(FurionPluginManifest manifest, IReadOnlyDictionary<string, string> files)
    {
        foreach (var endpoint in manifest.Endpoints)
        {
            if (string.IsNullOrWhiteSpace(endpoint.File))
            {
                continue;
            }

            var declared = endpoint.File.Replace('\\', '/').TrimStart('/');
            var carried = files.Keys.Any(name => string.Equals(name.Replace('\\', '/'), declared, StringComparison.OrdinalIgnoreCase));
            if (!carried)
            {
                throw new FurionPackException(
                    $"Plugin manifest declares endpoint '{endpoint.Method} {endpoint.Path}' with file '{declared}' but the source directory does not carry it. " +
                    "Fix: copy the file into the staging directory, or correct endpoints[].file.",
                    FurionPackCodes.PackageEndpointFileMissing);
            }
        }
    }

    /// <summary>
    /// 校验图标文件随包携带
    /// </summary>
    /// <remarks>
    /// 图标路径相对前端资源根目录，不在包内即拒绝。
    /// </remarks>
    /// <param name="manifest">已校验清单</param>
    /// <param name="files">随包携带的条目名到源文件映射</param>
    /// <exception cref="FurionPackException">图标文件不在随包文件内时抛出</exception>
    private static void EnsureIconFilePresent(FurionPluginManifest manifest, IReadOnlyDictionary<string, string> files)
    {
        if (string.IsNullOrWhiteSpace(manifest.Frontend?.Icon))
        {
            return;
        }

        var root = manifest.Frontend.Path.Replace('\\', '/').Trim('/');
        var icon = manifest.Frontend.Icon.Replace('\\', '/').TrimStart('/');
        var normalized = string.IsNullOrEmpty(root) ? icon : root + "/" + icon;
        var carried = files.Keys.Any(name =>
        {
            var candidate = name.Replace('\\', '/');
            return string.Equals(candidate, normalized, StringComparison.OrdinalIgnoreCase)
                || candidate.EndsWith("/" + normalized, StringComparison.OrdinalIgnoreCase);
        });
        if (!carried)
        {
            throw new FurionPackException(
                $"Plugin manifest declares frontend icon '{manifest.Frontend.Icon}' under root '{manifest.Frontend.Path}' but the source directory does not carry it.",
                FurionPackCodes.PackageInvalidManifest);
        }
    }

    /// <summary>
    /// 校验清单声明的共享契约随包携带
    /// </summary>
    /// <param name="files">随包携带的条目名到源文件映射</param>
    /// <param name="ownedContracts">清单 <c>sharedContracts</c> 声明的契约程序集简单名</param>
    /// <exception cref="FurionPackException">存在未随包携带的共享契约程序集时抛出</exception>
    private static void ValidateSharedContracts(IReadOnlyDictionary<string, string> files, IReadOnlyList<string> ownedContracts)
    {
        if (ownedContracts.Count == 0)
        {
            return;
        }

        var carried = files.Keys.Select(Path.GetFileName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var missing = ownedContracts.Where(name => !carried.Contains(name + ".dll")).ToArray();
        if (missing.Length == 0)
        {
            return;
        }

        throw new FurionPackException(
            $"Manifest declares sharedContracts [{string.Join(", ", missing)}] but no matching *.dll is staged beside the entry assembly. " +
            "Fix: build the contract project and copy its *.dll next to the entry dll, or remove the names from 'sharedContracts' if they are not shared contracts of this plugin.",
            FurionPackCodes.PackageSharedContractMissing);
    }

    /// <summary>
    /// 读取清单里的目标框架字段
    /// </summary>
    /// <param name="root">清单根对象</param>
    /// <returns>目标框架名清单</returns>
    private static IReadOnlyList<string> ReadDerivedTargetFrameworks(JsonObject root) => ReadStringArray(root, "targetFrameworks");

    /// <summary>
    /// 比较两个目标版本声明的主版本号
    /// </summary>
    /// <remarks>
    /// 声明形如 "6"、"6.0"、"7.0.1"，解析不出主版本号时按相等处理。
    /// </remarks>
    /// <param name="left">左侧声明</param>
    /// <param name="right">右侧声明</param>
    /// <returns>左大为正数，左小为负数，否则返回 0</returns>
    private static int CompareMajorVersion(string left, string right)
    {
        var leftMajor = ReadMajorVersion(left);
        var rightMajor = ReadMajorVersion(right);
        return leftMajor is null || rightMajor is null ? 0 : leftMajor.Value.CompareTo(rightMajor.Value);
    }

    /// <summary>
    /// 读取版本声明的主版本号
    /// </summary>
    /// <param name="value">版本声明</param>
    /// <returns>主版本号，无法解析时为空</returns>
    private static int? ReadMajorVersion(string value)
    {
        var digits = new StringBuilder();
        foreach (var character in value.Trim())
        {
            if (char.IsDigit(character))
            {
                digits.Append(character);
                continue;
            }

            break;
        }

        return digits.Length > 0 && int.TryParse(digits.ToString(), out var major) ? major : null;
    }

    /// <summary>
    /// 推导并写入目标框架、版本与依赖字段
    /// </summary>
    /// <remarks>
    /// 作者声明与推导不一致时以推导值为准并给出提示。
    /// </remarks>
    /// <param name="root">清单根对象</param>
    /// <param name="sourceFull">源目录绝对路径</param>
    /// <param name="entry">入口程序集相对路径，可为空</param>
    /// <param name="files">收集后随包携带的条目名到源文件映射</param>
    /// <param name="hostAssemblies">清单声明的宿主提供程序集简单名清单</param>
    /// <param name="warnings">打包期提示收集容器</param>
    /// <returns>入口程序集在包内的全部物理相对路径</returns>
    /// <exception cref="FurionPackException">目标 Furion 版本更高或目标框架不符时抛出</exception>
    private static IReadOnlyList<string> ApplyGeneratedFields(JsonObject root, string sourceFull, string? entry,
        IReadOnlyDictionary<string, string> files, IReadOnlyList<string> hostAssemblies, List<string> warnings)
    {
        var targetFrameworks = ResolveTargetFrameworks(sourceFull, entry);
        var physicalEntries = FurionPackageEntryPaths.Resolve(files.Keys, entry, targetFrameworks);

        if (targetFrameworks.Count > 0)
        {
            MergeDerivedArray(root, "targetFrameworks", targetFrameworks, warnings);
        }

        if (ResolveTargetFurionVersion(sourceFull, physicalEntries) is { } targetFurionVersion)
        {
            if (root["targetFurionVersion"] is JsonValue declaredVersion
                && declaredVersion.TryGetValue<string>(out var declaredTarget)
                && !string.Equals(declaredTarget, targetFurionVersion, StringComparison.Ordinal))
            {
                if (CompareMajorVersion(declaredTarget, targetFurionVersion) > 0)
                {
                    throw new FurionPackException(
                        $"Manifest field 'targetFurionVersion' is declared as '{declaredTarget}' but this packer and the build support '{targetFurionVersion}'. Lower the declaration or upgrade the tool; the declaration is no longer rewritten silently.",
                        FurionPackCodes.PackageInvalidManifest);
                }

                warnings.Add($"Manifest field 'targetFurionVersion' is declared as '{declaredTarget}' but the build derives '{targetFurionVersion}'; the derived value is used. Remove the field or align it with the build.");
            }

            root["targetFurionVersion"] = targetFurionVersion;
        }
        else if (entry is { Length: > 0 } && physicalEntries.Count > 0)
        {
            warnings.Add($"Could not derive the target Furion major version from entry '{entry}' because it does not reference Furion.Abstractions; the host will skip compatibility gating. Add a reference to Furion.Abstractions and rebuild.");
        }

        var packages = ResolveNuGetPackages(sourceFull, entry, physicalEntries, files, hostAssemblies, warnings);
        if (packages.Count > 0)
        {
            MergeDerivedObject(root, "nugetPackages", packages, warnings);
        }

        return physicalEntries;
    }

    /// <summary>
    /// 用推导值覆盖数组字段
    /// </summary>
    /// <remarks>
    /// 作者声明不一致时给出提示。
    /// </remarks>
    /// <param name="root">清单根对象</param>
    /// <param name="field">字段名</param>
    /// <param name="derived">推导出的数组值</param>
    /// <param name="warnings">打包期提示收集容器</param>
    private static void MergeDerivedArray(JsonObject root, string field, IReadOnlyList<string> derived, List<string> warnings)
    {
        if (root.ContainsKey(field))
        {
            var declared = ReadStringArray(root, field);
            if (!declared.SequenceEqual(derived, StringComparer.Ordinal))
            {
                warnings.Add($"Manifest field '{field}' is declared as [{string.Join(", ", declared)}] but the build derives [{string.Join(", ", derived)}]; the derived value is used. Remove the field or align it with the build.");
            }
        }

        root[field] = new JsonArray([.. derived.Select(static item => (JsonNode)item)]);
    }

    /// <summary>
    /// 用推导值覆盖对象字段
    /// </summary>
    /// <remarks>
    /// 作者声明不一致时给出提示。
    /// </remarks>
    /// <param name="root">清单根对象</param>
    /// <param name="field">字段名</param>
    /// <param name="derived">推导出的对象值</param>
    /// <param name="warnings">打包期提示收集容器</param>
    private static void MergeDerivedObject(JsonObject root, string field, IReadOnlyDictionary<string, string> derived, List<string> warnings)
    {
        if (root[field] is JsonObject declared)
        {
            var declaredMap = declared
                .Where(static entry => entry.Value is not null)
                .ToDictionary(static entry => entry.Key, static entry => entry.Value!.GetValue<string>(), StringComparer.Ordinal);
            if (declaredMap.Count != derived.Count
                || derived.Any(entry => !declaredMap.TryGetValue(entry.Key, out var value) || !string.Equals(value, entry.Value, StringComparison.Ordinal)))
            {
                warnings.Add($"Manifest field '{field}' differs from the packages derived from the dependency manifest; the derived value is used.");
            }
        }

        var replacement = new JsonObject();
        foreach (var (name, version) in derived)
        {
            replacement[name] = version;
        }

        root[field] = replacement;
    }

    /// <summary>
    /// 解析目标 Furion 大版本
    /// </summary>
    /// <remarks>
    /// 入口引用平台契约时取引用的大版本。
    /// 入口缺失、不是合法程序集或未引用平台契约时返回空。
    /// </remarks>
    /// <param name="sourceFull">源目录绝对路径</param>
    /// <param name="physicalEntries">入口程序集在包内的全部物理相对路径</param>
    /// <returns>目标 Furion 大版本，推导不出为空</returns>
    private static string? ResolveTargetFurionVersion(string sourceFull, IReadOnlyList<string> physicalEntries)
    {
        foreach (var physicalEntry in physicalEntries)
        {
            var entryPath = Path.GetFullPath(Path.Combine(sourceFull, physicalEntry.Replace('/', Path.DirectorySeparatorChar)));
            if (!FurionPluginPaths.IsWithin(sourceFull, entryPath) || !File.Exists(entryPath))
            {
                continue;
            }

            try
            {
                using var stream = File.OpenRead(entryPath);
                using var reader = new PEReader(stream);
                if (!reader.HasMetadata)
                {
                    continue;
                }

                var metadata = reader.GetMetadataReader();
                foreach (var handle in metadata.AssemblyReferences)
                {
                    var reference = metadata.GetAssemblyReference(handle);
                    if (string.Equals(metadata.GetString(reference.Name), FurionHostAssemblyNames.AbstractionsAssemblyName, StringComparison.Ordinal))
                    {
                        return reference.Version.Major.ToString(CultureInfo.InvariantCulture);
                    }
                }
            }
            catch (BadImageFormatException)
            {
            }
            catch (IOException)
            {
            }
        }

        return null;
    }

    /// <summary>
    /// 从依赖清单解析随包 NuGet 依赖
    /// </summary>
    /// <remarks>
    /// 只登记依赖清单里类型为 package、非平台包自身，且运行时资产随包携带的条目。
    /// 键为包标识，值为精确版本。
    /// 确有可携带运行时资产却一个都未随包携带时给出提示，元包与声明为宿主提供的包不提示。
    /// </remarks>
    /// <param name="sourceFull">源目录绝对路径</param>
    /// <param name="entry">入口程序集相对路径</param>
    /// <param name="physicalEntries">入口程序集在包内的全部物理相对路径</param>
    /// <param name="files">随包携带的条目名到源文件映射</param>
    /// <param name="hostAssemblies">清单声明的宿主提供程序集简单名清单</param>
    /// <param name="warnings">打包期提示收集容器</param>
    /// <returns>按包标识排序的依赖版本映射</returns>
    private static IReadOnlyDictionary<string, string> ResolveNuGetPackages(string sourceFull, string? entry, IReadOnlyList<string> physicalEntries, IReadOnlyDictionary<string, string> files, IReadOnlyList<string> hostAssemblies, List<string> warnings)
    {
        if (entry is not { Length: > 0 } || files.Count == 0)
        {
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }

        var dependencyPaths = ResolveDependencyManifestPaths(sourceFull, entry, physicalEntries, files);
        if (dependencyPaths.Count == 0)
        {
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }

        var carried = new HashSet<string>(files.Keys.Select(Path.GetFileName)!, StringComparer.OrdinalIgnoreCase);
        var excludedHostAssemblies = hostAssemblies.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var packages = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var dependencyPath in dependencyPaths)
        {
            ReadPackagesFromDependencyManifest(dependencyPath, carried, excludedHostAssemblies, packages, warnings);
        }

        return packages;
    }

    /// <summary>
    /// 定位入口程序集对应的依赖清单文件
    /// </summary>
    /// <remarks>
    /// 取入口目录的同名 .deps.json 与包内其余 .deps.json，去重。
    /// </remarks>
    /// <param name="sourceFull">源目录绝对路径</param>
    /// <param name="entry">入口程序集相对路径</param>
    /// <param name="physicalEntries">入口程序集在包内的全部物理相对路径</param>
    /// <param name="files">随包携带的条目名到源文件映射</param>
    /// <returns>依赖清单的绝对物理路径，去重后</returns>
    private static List<string> ResolveDependencyManifestPaths(string sourceFull, string entry, IReadOnlyList<string> physicalEntries, IReadOnlyDictionary<string, string> files)
    {
        var dependencyName = Path.GetFileNameWithoutExtension(entry.Replace('/', Path.DirectorySeparatorChar)) + ".deps.json";
        var resolved = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var physicalEntry in physicalEntries)
        {
            var sameDirectory = Path.Combine(
                Path.GetDirectoryName(Path.Combine(sourceFull, physicalEntry.Replace('/', Path.DirectorySeparatorChar)))!,
                dependencyName);
            if (File.Exists(sameDirectory) && seen.Add(sameDirectory))
            {
                resolved.Add(sameDirectory);
            }
        }

        foreach (var packaged in files.Keys)
        {
            if (!packaged.EndsWith(".deps.json", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var absolute = Path.GetFullPath(Path.Combine(sourceFull, packaged.Replace('/', Path.DirectorySeparatorChar)));
            if (File.Exists(absolute) && seen.Add(absolute))
            {
                resolved.Add(absolute);
            }
        }

        return resolved;
    }

    /// <summary>
    /// 从一份依赖清单登记随包依赖
    /// </summary>
    /// <remarks>
    /// 依赖清单非法或读取失败时跳过这个文件，不阻断打包。
    /// </remarks>
    /// <param name="dependencyPath">依赖清单绝对路径</param>
    /// <param name="carried">随包携带的运行时文件名集合</param>
    /// <param name="hostAssemblies">宿主提供程序集简单名集合</param>
    /// <param name="packages">累计的依赖条目集合，键为包标识、值为精确版本</param>
    /// <param name="warnings">打包期提示收集容器</param>
    private static void ReadPackagesFromDependencyManifest(string dependencyPath, HashSet<string> carried, HashSet<string> hostAssemblies, SortedDictionary<string, string> packages, List<string> warnings)
    {
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(dependencyPath));
            if (!document.RootElement.TryGetProperty("libraries", out var libraries) || libraries.ValueKind is not JsonValueKind.Object)
            {
                return;
            }

            var runtimeAssets = ReadRuntimeAssets(document.RootElement);
            foreach (var library in libraries.EnumerateObject())
            {
                if (!library.Value.TryGetProperty("type", out var type) || !string.Equals(type.GetString(), "package", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var separator = library.Name.IndexOf('/');
                var packageId = separator < 0 ? library.Name : library.Name[..separator];
                if (FurionHostAssemblyNames.IsFrameworkAssembly(packageId))
                {
                    continue;
                }

                if (!runtimeAssets.TryGetValue(library.Name, out var assets))
                {
                    continue;
                }

                if (!assets.Any(carried.Contains))
                {
                    if (assets.All(asset => hostAssemblies.Contains(GetAssemblySimpleName(asset))))
                    {
                        continue;
                    }

                    warnings.Add($"NuGet package '{library.Name}' is declared in the dependency manifest '{Path.GetFileName(dependencyPath)}' but none of its runtime assets are staged; the host can load it only if the host or another plugin provides it.");
                    continue;
                }

                if (separator > 0)
                {
                    packages[packageId] = library.Name[(separator + 1)..];
                }
            }
        }
        catch (JsonException exception)
        {
            warnings.Add($"The dependency manifest '{Path.GetFileName(dependencyPath)}' is not valid JSON and its packages were not recorded in the manifest: {exception.Message}");
        }
        catch (IOException exception)
        {
            warnings.Add($"The dependency manifest '{Path.GetFileName(dependencyPath)}' could not be read and its packages were not recorded in the manifest: {exception.Message}");
        }
    }

    /// <summary>
    /// 读取依赖清单里每个库的运行时资产文件名
    /// </summary>
    /// <remarks>
    /// 只登记确有运行时资产的库，元包等空资产集不进入结果。
    /// </remarks>
    /// <param name="root">依赖清单根元素</param>
    /// <returns>库名到运行时资产文件名的映射</returns>
    private static Dictionary<string, HashSet<string>> ReadRuntimeAssets(JsonElement root)
    {
        var assets = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        if (!root.TryGetProperty("targets", out var targets) || targets.ValueKind is not JsonValueKind.Object)
        {
            return assets;
        }

        foreach (var target in targets.EnumerateObject())
        {
            if (target.Value.ValueKind is not JsonValueKind.Object)
            {
                continue;
            }

            foreach (var library in target.Value.EnumerateObject())
            {
                if (library.Value.ValueKind is not JsonValueKind.Object)
                {
                    continue;
                }

                foreach (var section in s_runtimeAssetSections)
                {
                    if (!library.Value.TryGetProperty(section, out var entries) || entries.ValueKind is not JsonValueKind.Object)
                    {
                        continue;
                    }

                    foreach (var asset in entries.EnumerateObject())
                    {
                        if (!assets.TryGetValue(library.Name, out var names))
                        {
                            names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                            assets[library.Name] = names;
                        }

                        names.Add(Path.GetFileName(asset.Name));
                    }
                }
            }
        }

        return assets;
    }

    /// <summary>
    /// 读取清单根对象的字符串字段
    /// </summary>
    /// <param name="root">清单根对象</param>
    /// <param name="name">字段名</param>
    /// <returns>字段字符串值，缺失或非字符串时为空</returns>
    private static string? ReadString(JsonObject root, string name)
    {
        if (root[name] is JsonValue value && value.TryGetValue<string>(out var text))
        {
            return text;
        }

        return null;
    }

    /// <summary>
    /// 读取清单根对象的字符串数组字段
    /// </summary>
    /// <param name="root">清单根对象</param>
    /// <param name="name">字段名</param>
    /// <returns>非空字符串清单，缺失或非数组时为空</returns>
    private static IReadOnlyList<string> ReadStringArray(JsonObject root, string name)
    {
        if (root[name] is not JsonArray array)
        {
            return [];
        }

        var values = new List<string>(array.Count);
        foreach (var node in array)
        {
            if (node is JsonValue value && value.TryGetValue<string>(out var text) && !string.IsNullOrWhiteSpace(text))
            {
                values.Add(text.Trim());
            }
        }

        return values;
    }

    /// <summary>
    /// 按名称忽略大小写移除对象属性
    /// </summary>
    /// <param name="root">JSON 对象</param>
    /// <param name="name">属性名</param>
    private static void RemoveProperty(JsonObject root, string name)
    {
        foreach (var property in root)
        {
            if (string.Equals(property.Key, name, StringComparison.OrdinalIgnoreCase))
            {
                root.Remove(property.Key);
                return;
            }
        }
    }

    /// <summary>
    /// 剥离文本起始处的字节顺序标记
    /// </summary>
    /// <param name="text">原始文本</param>
    /// <returns>无字节顺序标记的文本</returns>
    private static string TrimByteOrderMark(string text) => text.Length > 0 && text[0] == '﻿' ? text[1..] : text;
}
