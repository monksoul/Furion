// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Loading;
using Furion.Plugins.Manifest;
using Furion.Plugins.Storage;
using System.IO.Compression;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace Furion.Pack;

/// <summary>
/// 插件包校验分部
/// </summary>
internal sealed partial class FurionPacker
{
    /// <summary>
    /// 确认产物不会覆盖源目录里的文件
    /// </summary>
    /// <remarks>
    /// 已有同名 zip 归档时放行，其余已有文件一律拒绝。
    /// </remarks>
    /// <param name="manifestPath">清单文件绝对路径</param>
    /// <param name="outputFull">产物绝对路径</param>
    /// <exception cref="FurionPackException">产物指向清单或已有非包文件时抛出</exception>
    private static void EnsureOutputKeepsSource(string manifestPath, string outputFull)
    {
        var comparison = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;
        if (string.Equals(outputFull, Path.GetFullPath(manifestPath), comparison))
        {
            throw new FurionPackException(
                "The output path points at the plugin manifest '" + FurionDefaults.ManifestFileName +
                "' inside the source directory. " +
                "Fix: write the package outside the source directory, or use a different file name.",
                FurionPackCodes.IoOutputOverwritesSource);
        }

        if (!File.Exists(outputFull))
        {
            return;
        }

        if (!IsZipArchive(outputFull))
        {
            throw new FurionPackException(
                "The output path '" + outputFull + "' already exists and is not a package archive. " +
                "Fix: remove the file or choose another output path.",
                FurionPackCodes.IoOutputOverwritesSource);
        }
    }

    /// <summary>
    /// 拒绝用未签名或不同密钥的包覆盖已签名包
    /// </summary>
    /// <param name="outputFull">产物绝对路径</param>
    /// <param name="signed">本次产物是否已签名</param>
    /// <param name="fingerprint">本次签名密钥指纹，未签名时为空</param>
    /// <param name="options">打包选项，含是否允许覆盖已签名产物</param>
    /// <exception cref="FurionPackException">输出包已签名而本次未签名或换钥时抛出</exception>
    private static void EnsureSignedOutputNotDowngraded(string outputFull, bool signed, string? fingerprint, FurionPackOptions options)
    {
        if (!File.Exists(outputFull) || !IsZipArchive(outputFull))
        {
            return;
        }

        try
        {
            using var archive = ZipFile.OpenRead(outputFull);
            var manifestEntry = archive.GetEntry(FurionDefaults.ManifestFileName);
            if (manifestEntry is null)
            {
                return;
            }

            using var reader = new StreamReader(manifestEntry.Open());
            var existing = FurionPluginManifestParser.Parse(reader.ReadToEnd());
            var existingSignature = existing.Signature;
            if (existingSignature is null || options.AllowResign)
            {
                return;
            }

            if (signed && string.Equals(existingSignature.Fingerprint, fingerprint, StringComparison.Ordinal))
            {
                return;
            }

            var reason = signed
                ? "already signed by a different author key"
                : "already signed and the new package is unsigned";
            throw new FurionPackException(
                "The output package '" + outputFull + "' is " + reason + ". " +
                "Fix: pass --allow-resign to replace the signed package intentionally, sign with the same author key, or choose another output path.",
                FurionPackCodes.IoOutputOverwritesSource);
        }
        catch (Exception exception) when (exception is InvalidDataException or FurionPluginPackageException
                                              or JsonException)
        {
        }
    }

    /// <summary>
    /// 判断已有文件是否为 zip 归档
    /// </summary>
    /// <param name="path">文件路径</param>
    /// <returns>前四字节为 zip 本地文件头时返回真</returns>
    private static bool IsZipArchive(string path)
    {
        Span<byte> header = stackalloc byte[4];
        using var stream = File.OpenRead(path);
        return stream.Read(header) == header.Length
               && header[0] == 0x50
               && header[1] == 0x4B
               && header[2] == 0x03
               && header[3] == 0x04;
    }

    /// <summary>
    /// 删除打包中途留下的临时产物
    /// </summary>
    /// <remarks>
    /// 删除失败不抛出。
    /// </remarks>
    /// <param name="tempPath">临时产物完整路径</param>
    private static void TryDeleteTempFile(string tempPath)
    {
        try
        {
            File.Delete(tempPath);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>
    /// 收集暂存目录内的常规文件
    /// </summary>
    /// <remarks>
    /// 发现符号链接或目录联接即拒绝，不跟进去读取。
    /// </remarks>
    /// <param name="sourceFull">源目录绝对路径</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>源目录内全部常规文件的绝对路径</returns>
    /// <exception cref="FurionPackException">发现符号链接或目录联接时抛出</exception>
    /// <exception cref="OperationCanceledException">取消令牌被触发时抛出</exception>
    private static List<string> EnumerateSourceFiles(string sourceFull, CancellationToken cancellationToken)
    {
        var files = new List<string>();
        var pending = new Stack<string>();
        pending.Push(sourceFull);
        while (pending.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var directory = pending.Pop();
            foreach (var entry in new DirectoryInfo(directory).EnumerateFileSystemInfos())
            {
                if ((entry.Attributes & FileAttributes.ReparsePoint) != 0)
                {
                    throw new FurionPackException(
                        $"Staging entry '{entry.FullName}' is a symbolic link or directory junction; plugin packages must contain regular files only. " +
                        "Fix: point --source at the build output directory rather than at a project root that contains linked folders.",
                        FurionPackCodes.PackageInvalid);
                }

                if (entry is DirectoryInfo child)
                {
                    pending.Push(child.FullName);
                }
                else
                {
                    files.Add(entry.FullName);
                }
            }
        }

        return files;
    }

    /// <summary>
    /// 收集待打包文件
    /// </summary>
    /// <remarks>
    /// 大脑、契约与清单声明的宿主提供程序集不随包携带。
    /// </remarks>
    /// <param name="candidates">源目录内全部常规文件绝对路径</param>
    /// <param name="sourceFull">源目录绝对路径</param>
    /// <param name="outputFull">产物绝对路径</param>
    /// <param name="options">打包选项</param>
    /// <param name="includeRuntimeConfig">是否携带运行时配置文件</param>
    /// <param name="hostAssemblies">清单声明的宿主提供程序集简单名清单</param>
    /// <param name="excludedProvided">由宿主提供、未随本包携带的程序集简单名清单</param>
    /// <param name="unmatchedHostAssemblies">声明了宿主提供但暂存目录无匹配文件的程序集名</param>
    /// <param name="excludedXml">因未开启 XML 文档随包而剔除的文件数</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>条目名到源文件绝对路径的映射</returns>
    /// <exception cref="FurionPackException">源目录逃逸、条目名不安全或大小写冲突时抛出</exception>
    /// <exception cref="OperationCanceledException">取消令牌被触发时抛出</exception>
    private static SortedDictionary<string, string> CollectFiles(IReadOnlyList<string> candidates, string sourceFull,
        string outputFull, FurionPackOptions options, bool includeRuntimeConfig, IReadOnlyList<string> hostAssemblies,
        out IReadOnlyList<string> excludedProvided, out IReadOnlyList<string> unmatchedHostAssemblies, out int excludedXml,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var files = new SortedDictionary<string, string>(StringComparer.Ordinal);
        var excluded = new SortedSet<string>(StringComparer.Ordinal);
        var hostAssemblyNames = hostAssemblies.ToDictionary(static name => name, StringComparer.OrdinalIgnoreCase);
        var matchedHostAssemblies = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var entryNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        excludedXml = 0;

        foreach (var fullPath in candidates)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var full = Path.GetFullPath(fullPath);
            if (string.Equals(
                    full,
                    outputFull,
                    OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
                        ? StringComparison.OrdinalIgnoreCase
                        : StringComparison.Ordinal))
            {
                continue;
            }

            if (!FurionPluginPaths.IsWithin(sourceFull, full))
            {
                throw new FurionPackException($"File '{full}' escapes the source directory.",
                    FurionPackCodes.PackageInvalid);
            }

            if (full.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)
                && full.StartsWith(outputFull + ".", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var entryName = Path.GetRelativePath(sourceFull, full).Replace('\\', '/');
            if (entryName.Equals(FurionDefaults.ManifestFileName, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!FurionPluginPaths.IsSafeEntryName(entryName))
            {
                throw new FurionPackException($"Entry name '{entryName}' is not a safe relative path.",
                    FurionPackCodes.PackageInvalid);
            }

            if (TryMatchHostAssembly(entryName, hostAssemblyNames, out var hostAssembly))
            {
                matchedHostAssemblies.Add(hostAssembly);
                excluded.Add(hostAssembly);
                continue;
            }

            if (IsProvidedAssembly(entryName, out var providedAssembly))
            {
                excluded.Add(providedAssembly);
                continue;
            }

            if (IsExcluded(entryName, options, includeRuntimeConfig))
            {
                if (!options.IncludeXmlDocs && string.Equals(Path.GetExtension(entryName), ".xml",
                        StringComparison.OrdinalIgnoreCase))
                {
                    excludedXml++;
                }

                continue;
            }

            if (!entryNames.Add(entryName))
            {
                throw new FurionPackException(
                    $"Entry name '{entryName}' collides with another file by letter case; on a case-insensitive file system one would silently overwrite the other.",
                    FurionPackCodes.PackageInvalid);
            }

            files[entryName] = full;
        }

        excludedProvided = [.. excluded];
        unmatchedHostAssemblies = [.. hostAssemblies.Where(name => !matchedHostAssemblies.Contains(name))
            .OrderBy(static name => name, StringComparer.Ordinal)];
        return files;
    }

    /// <summary>
    /// 静态校验入口程序集满足插件入口契约
    /// </summary>
    /// <remarks>
    /// 只对进程内插件生效，进程型与纯前端插件没有托管入口。
    /// 要求入口引用 <c>Furion.Abstractions</c>，第一个插件类型带公开无参构造函数。
    /// </remarks>
    /// <param name="sourceFull">源目录绝对路径</param>
    /// <param name="entry">入口程序集相对路径</param>
    /// <param name="files">随包携带的条目名到源文件映射</param>
    /// <param name="manifest">已校验清单</param>
    /// <param name="targetFrameworks">打包推导的目标框架清单</param>
    /// <exception cref="FurionPackException">入口程序集不满足入口契约时抛出</exception>
    private static void ValidateEntryAssembly(
        string sourceFull,
        string? entry,
        IReadOnlyDictionary<string, string> files,
        FurionPluginManifest manifest,
        IReadOnlyList<string> targetFrameworks)
    {
        if (manifest.Shape is not FurionPluginShape.InProcess || string.IsNullOrWhiteSpace(entry))
        {
            return;
        }

        var physical = FurionPackageEntryPaths.Resolve(files.Keys, entry, targetFrameworks);
        if (physical.Count == 0)
        {
            throw new FurionPackException(
                $"Plugin manifest declares entry '{entry}' but it cannot be resolved inside the packaged file set, so the host would reject the signature on install. " +
                "Fix: keep the entry assembly at the package root or under lib/{targetFramework}/, and make the declared entry match the built file name.",
                FurionPackCodes.PackageInvalidManifest);
        }

        var entryPath = Path.GetFullPath(Path.Combine(sourceFull, physical[0]));
        var inspection = FurionEntryAssemblyInspector.Inspect(entryPath);
        if (!inspection.ReferencesAbstractions)
        {
            throw new FurionPackException(
                $"Entry assembly '{entry}' does not reference Furion.Abstractions, so the host cannot treat it as a plugin. " +
                "Fix: add a PackageReference to Furion.Abstractions in the entry project, rebuild, and repack.",
                FurionPackCodes.PackageEntryMissingContract);
        }

        var first = inspection.PluginTypes.Count == 0 ? null : inspection.PluginTypes[0];
        if (first is not null && !first.HasPublicParameterlessConstructor)
        {
            throw new FurionPackException(
                $"Plugin entry type '{first.FullName}' has no public parameterless constructor, which the host needs to instantiate it. " +
                "Fix: add a public parameterless constructor to the IFurionPlugin implementation, rebuild, and repack.",
                FurionPackCodes.PackageEntryConstructorInvalid);
        }
    }

    /// <summary>
    /// 解析插件包的目标框架清单
    /// </summary>
    /// <remarks>
    /// 多目标包按包内 lib 目录分层推导。
    /// 平铺暂存目录取目录名作为目标框架。
    /// 都推不出时返回空，装载期按未声明处理。
    /// </remarks>
    /// <param name="sourceFull">源目录绝对路径</param>
    /// <param name="entry">入口程序集相对路径，参与目标框架一致性校验</param>
    /// <returns>目标框架目录名，无法推导时为空</returns>
    /// <exception cref="FurionPackException">入口目标框架与推导结果不一致时抛出</exception>
    private static IReadOnlyList<string> ResolveTargetFrameworks(string sourceFull, string? entry)
    {
        var resolved = ResolveDeclaredTargetFrameworks(sourceFull, entry);
        ValidateEntryTargetFramework(sourceFull, entry, resolved);
        return resolved;
    }

    /// <summary>
    /// 按布局推导包内目标框架目录名
    /// </summary>
    /// <remarks>
    /// 包内有 lib 分层目录时取 lib 下的目录名，否则取暂存目录名。
    /// 暂存目录名不是目标框架名时回退读入口程序集的目标框架特性。
    /// </remarks>
    /// <param name="sourceFull">源目录绝对路径</param>
    /// <param name="entry">入口程序集相对路径，可为空</param>
    /// <returns>目标框架目录名，无法推导时为空</returns>
    private static IReadOnlyList<string> ResolveDeclaredTargetFrameworks(string sourceFull, string? entry)
    {
        var libraryDirectory = Path.Combine(sourceFull, "lib");
        if (Directory.Exists(libraryDirectory))
        {
            var layered = Directory.EnumerateDirectories(libraryDirectory)
                .Select(Path.GetFileName)
                .Where(static name => FurionPluginTargetFramework.TryParse(name, out _))
                .Select(static name => name!)
                .Order(StringComparer.Ordinal)
                .ToArray();
            if (layered.Length > 0)
            {
                return layered;
            }
        }

        var trimmed = sourceFull.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return FurionPluginTargetFramework.TryParse(Path.GetFileName(trimmed), out var directoryFramework)
            ? [directoryFramework]
            : ResolveEntryTargetFramework(sourceFull, entry);
    }

    /// <summary>
    /// 从入口程序集元数据推导目标框架
    /// </summary>
    /// <param name="sourceFull">源目录绝对路径</param>
    /// <param name="entry">入口程序集相对路径，可为空</param>
    /// <returns>入口目标框架目录名，读不到时为空</returns>
    private static IReadOnlyList<string> ResolveEntryTargetFramework(string sourceFull, string? entry)
    {
        if (entry is not { Length: > 0 })
        {
            return [];
        }

        var entryPath = Path.GetFullPath(Path.Combine(sourceFull, entry.Replace('/', Path.DirectorySeparatorChar)));
        if (!FurionPluginPaths.IsWithin(sourceFull, entryPath) || !File.Exists(entryPath))
        {
            return [];
        }

        return ReadEntryTargetFramework(entryPath) is { Length: > 0 } framework ? [framework] : [];
    }

    /// <summary>
    /// 校验入口目标框架与推导结果一致
    /// </summary>
    /// <remarks>
    /// 入口缺失、布局推导不出目标框架或入口未声明目标框架时一律放行。
    /// </remarks>
    /// <param name="sourceFull">源目录绝对路径</param>
    /// <param name="entry">入口程序集相对路径</param>
    /// <param name="declared">按布局推导出的目标框架目录名</param>
    /// <exception cref="FurionPackException">入口目标框架不在推导结果内时抛出</exception>
    private static void ValidateEntryTargetFramework(string sourceFull, string? entry, IReadOnlyList<string> declared)
    {
        if (entry is not { Length: > 0 } || declared.Count == 0)
        {
            return;
        }

        var entryPath = Path.GetFullPath(Path.Combine(sourceFull, entry.Replace('/', Path.DirectorySeparatorChar)));
        if (!FurionPluginPaths.IsWithin(sourceFull, entryPath) || !File.Exists(entryPath))
        {
            return;
        }

        if (ReadEntryTargetFramework(entryPath) is not { Length: > 0 } actual ||
            declared.Contains(actual, StringComparer.OrdinalIgnoreCase))
        {
            return;
        }

        throw new FurionPackException(
            $"Entry assembly declares target framework '{actual}' but the package derives [{string.Join(", ", declared)}]. " +
            "Place the entry under a matching lib/<tfm>/ directory, or name the staging directory after the entry's target framework.",
            FurionPackCodes.TargetFrameworkIncompatible);
    }

    /// <summary>
    /// 读取入口程序集声明的目标框架目录名
    /// </summary>
    /// <remarks>
    /// 从元数据的目标框架特性读出运行时框架名并映射为目录名。
    /// </remarks>
    /// <param name="entryPath">入口程序集绝对路径</param>
    /// <returns>目标框架目录名，读不到时为空</returns>
    private static string? ReadEntryTargetFramework(string entryPath)
    {
        using var stream = File.OpenRead(entryPath);
        using var reader = new PEReader(stream);
        if (!reader.HasMetadata)
        {
            return null;
        }

        var metadata = reader.GetMetadataReader();
        foreach (var handle in metadata.CustomAttributes)
        {
            var attribute = metadata.GetCustomAttribute(handle);
            if (attribute.Constructor.Kind is not HandleKind.MemberReference)
            {
                continue;
            }

            var member = metadata.GetMemberReference((MemberReferenceHandle)attribute.Constructor);
            if (member.Parent.Kind is not HandleKind.TypeReference)
            {
                continue;
            }

            var type = metadata.GetTypeReference((TypeReferenceHandle)member.Parent);
            if (!string.Equals(metadata.GetString(type.Name), "TargetFrameworkAttribute", StringComparison.Ordinal))
            {
                continue;
            }

            var blob = metadata.GetBlobReader(attribute.Value);
            return blob.ReadUInt16() != 0x0001
                ? null
                : FurionPluginTargetFramework.ParseFrameworkName(blob.ReadSerializedString());
        }

        return null;
    }

    /// <summary>
    /// 判断条目是否由宿主提供
    /// </summary>
    /// <remarks>
    /// 只剔除大脑、契约与宿主契约三个程序集。
    /// 其余程序集是否随包由开发者决定。
    /// </remarks>
    /// <param name="entryName">条目相对路径</param>
    /// <param name="assemblyName">条目对应的程序集简单名，取文件名去扩展名</param>
    /// <returns>由宿主提供时返回真，否则返回假</returns>
    private static bool IsProvidedAssembly(string entryName, out string assemblyName)
    {
        assemblyName = Path.GetFileNameWithoutExtension(entryName);
        return HasAssemblyArtifactExtension(entryName) && FurionHostAssemblyNames.IsFrameworkAssembly(assemblyName);
    }

    /// <summary>
    /// 匹配条目对应的宿主提供程序集
    /// </summary>
    /// <param name="entryName">条目相对路径</param>
    /// <param name="hostAssemblies">程序集简单名到清单声明名的映射</param>
    /// <param name="assemblyName">命中的清单声明名</param>
    /// <returns>命中时返回真</returns>
    private static bool TryMatchHostAssembly(string entryName, IReadOnlyDictionary<string, string> hostAssemblies, out string assemblyName)
    {
        assemblyName = string.Empty;
        if (!HasAssemblyArtifactExtension(entryName)
            || !hostAssemblies.TryGetValue(GetAssemblySimpleName(entryName), out var matched))
        {
            return false;
        }

        assemblyName = matched;
        return true;
    }

    /// <summary>
    /// 判断文件扩展名是否属于程序集产物
    /// </summary>
    /// <param name="entryName">条目相对路径</param>
    /// <returns>扩展名为 dll、pdb 或 xml 时返回真</returns>
    private static bool HasAssemblyArtifactExtension(string entryName)
    {
        var extension = Path.GetExtension(entryName);
        return string.Equals(extension, ".dll", StringComparison.OrdinalIgnoreCase)
            || string.Equals(extension, ".pdb", StringComparison.OrdinalIgnoreCase)
            || string.Equals(extension, ".xml", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 读取文件名里的程序集简单名
    /// </summary>
    /// <param name="fileName">文件名或相对路径</param>
    /// <returns>去掉扩展名与卫星资源后缀的简单名</returns>
    private static string GetAssemblySimpleName(string fileName)
    {
        var stem = Path.GetFileNameWithoutExtension(fileName);
        return stem.EndsWith(".resources", StringComparison.OrdinalIgnoreCase)
            ? stem[..^".resources".Length]
            : stem;
    }

    /// <summary>
    /// 判断条目是否应从包内剔除
    /// </summary>
    /// <param name="entryName">条目相对路径</param>
    /// <param name="options">打包选项</param>
    /// <param name="includeRuntimeConfig">是否保留运行时配置文件</param>
    /// <returns>应剔除时返回真，否则返回假</returns>
    private static bool IsExcluded(string entryName, FurionPackOptions options, bool includeRuntimeConfig)
    {
        var extension = Path.GetExtension(entryName);

        if (string.Equals(extension, ".fpkg", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (string.Equals(extension, ".xml", StringComparison.OrdinalIgnoreCase) && !options.IncludeXmlDocs)
        {
            return true;
        }

        if (string.Equals(extension, ".pdb", StringComparison.OrdinalIgnoreCase) && !options.IncludeSymbols)
        {
            return true;
        }

        if (!includeRuntimeConfig && entryName.EndsWith(".runtimeconfig.json", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return entryName.Contains(".staticwebassets", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 要求目录存在并返回绝对路径
    /// </summary>
    /// <param name="path">目录路径</param>
    /// <param name="label">选项字段含义，显示在异常消息中</param>
    /// <param name="errorCode">冻结错误码，默认空</param>
    /// <returns>目录绝对路径</returns>
    /// <exception cref="FurionPackException">路径为空或目录不存在时抛出</exception>
    private static string RequireDirectory(string path, string label, string? errorCode = null)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw new FurionPackException($"{label} must be provided.");
        }

        var full = Path.GetFullPath(path);
        if (!Directory.Exists(full))
        {
            throw new FurionPackException(
                $"{label} '{full}' does not exist. Fix: pass an existing staging directory that contains furion-plugin.json.",
                errorCode);
        }

        return full;
    }
}
