// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Furion.Tests;

/// <summary>
/// 测试侧把插件源码现场编译成程序集的工具
/// </summary>
/// <remarks>
/// 编译时补齐全局 <c>using</c> 与程序集引用，产物落盘为 dll。
/// 编译失败抛 <see cref="InvalidOperationException" /> 并附带全部错误诊断。
/// </remarks>
internal static class FurionTestPluginCompiler
{
    /// <summary>
    /// 动态插件程序集名前缀
    /// </summary>
    private const string CodeAssemblyNamePrefix = "Furion.Code.";

    /// <summary>
    /// 编译时默认引入的命名空间
    /// </summary>
    private static readonly string[] s_globalUsingNamespaces =
    [
        "Furion",
        "Furion.Configuration",
        "Furion.Diagnostics",
        "Furion.Discovery",
        "Furion.Events",
        "Furion.Events.Records",
        "Furion.Hosting",
        "Furion.Hosting.Caching",
        "Furion.Hosting.Mvc",
        "Furion.Hosting.Mvc.Views",
        "Furion.Hosting.PlatformModules",
        "Furion.Mvc",
        "Furion.Modules",
        "Furion.Modules.Activation",
        "Furion.Plugins.Dependency",
        "Furion.Plugins.Development",
        "Furion.Plugins.ExternalProcess",
        "Furion.Plugins.Identity",
        "Furion.Plugins.Loading",
        "Furion.Plugins.Manifest",
        "Furion.Plugins.Manifest.Localization",
        "Furion.Plugins.Packaging",
        "Furion.Plugins.Registry",
        "Furion.Plugins.Registry.Events",
        "Furion.Plugins.Residue",
        "Furion.Plugins.Runtime",
        "Furion.Plugins.Runtime.ExternalProcess",
        "Furion.Plugins.Scanning",
        "Furion.Plugins.Scope",
        "Furion.Plugins.Storage",
        "Furion.Serialization",
        "Furion.Tenancy",
        "Furion.Watchdog",
        "Furion.Web.Authentication",
        "Furion.Web.Endpoints",
        "Furion.Web.Frontend",
        "Furion.Web.Pipeline",
        "Furion.Web.PluginCall",
        "Furion.Web.Responses"
    ];

    /// <summary>
    /// 全局 using 语句生成的语法树
    /// </summary>
    private static readonly SyntaxTree s_globalUsingsTree = CSharpSyntaxTree.ParseText(
        string.Join("\n", s_globalUsingNamespaces.Select(static ns => "global using " + ns + ";")) + "\n",
        CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Latest),
        "Furion.GlobalUsings.g.cs");

    /// <summary>
    /// 把安装目录内的源码编译成插件程序集文件
    /// </summary>
    /// <param name="installPath">插件安装目录</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="patterns">源码相对模式，具体文件、一层 <c>*.cs</c> 或目录递归 <c>**</c></param>
    /// <returns>落盘程序集文件名</returns>
    /// <exception cref="InvalidOperationException">源码编译失败时抛出并附带全部错误诊断</exception>
    internal static string Compile(string installPath, string pluginId, string[] patterns)
    {
        var sourceFiles = MatchSourceFiles(installPath, patterns);
        var parseOptions = CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Latest);
        var syntaxTrees = new[] { s_globalUsingsTree }
            .Concat(sourceFiles.Select(path => CSharpSyntaxTree.ParseText(File.ReadAllText(path), parseOptions, path)))
            .ToList();

        var references = BuildReferences();
        foreach (var dependency in Directory.GetFiles(installPath, "*.dll", SearchOption.TopDirectoryOnly))
        {
            references.TryAdd(Path.GetFileNameWithoutExtension(dependency), CreateReference(dependency));
        }

        var compilation = CSharpCompilation.Create(
            CodeAssemblyNamePrefix + pluginId,
            syntaxTrees,
            references.Values,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, optimizationLevel: OptimizationLevel.Debug));

        using var pe = new MemoryStream();
        var result = compilation.Emit(pe);
        if (!result.Success)
        {
            var diagnostics = string.Join(
                Environment.NewLine,
                result.Diagnostics.Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).Select(static diagnostic => diagnostic.ToString()));
            throw new InvalidOperationException($"Test plugin compilation failed for '{pluginId}':{Environment.NewLine}{diagnostics}");
        }

        var fileName = CodeAssemblyNamePrefix + pluginId + ".dll";
        File.WriteAllBytes(Path.Combine(installPath, fileName), pe.ToArray());
        return fileName;
    }

    /// <summary>
    /// 按模式找出安装目录内的源码文件
    /// </summary>
    /// <param name="installPath">插件安装目录</param>
    /// <param name="patterns">源码相对模式</param>
    /// <returns>命中源码文件的完整路径</returns>
    private static IReadOnlyList<string> MatchSourceFiles(string installPath, string[] patterns)
    {
        var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Action<string, SearchOption> addDirectory = (relativeDirectory, depth) =>
        {
            var directory = string.IsNullOrEmpty(relativeDirectory)
                ? installPath
                : Path.Combine(installPath, relativeDirectory.Replace('/', Path.DirectorySeparatorChar));
            if (!Directory.Exists(directory))
            {
                return;
            }

            foreach (var file in Directory.EnumerateFiles(directory, "*.cs", depth))
            {
                found.Add(Path.GetFullPath(file));
            }
        };

        foreach (var raw in patterns)
        {
            var pattern = raw.Replace('\\', '/').Trim().TrimStart('/').TrimEnd('/');
            if (pattern.Length == 0)
            {
                continue;
            }

            if (pattern.EndsWith("/**", StringComparison.Ordinal))
            {
                addDirectory(pattern[..^3], SearchOption.AllDirectories);
            }
            else if (pattern == "**")
            {
                addDirectory(string.Empty, SearchOption.AllDirectories);
            }
            else if (pattern.EndsWith("/*.cs", StringComparison.Ordinal))
            {
                addDirectory(pattern[..^5], SearchOption.TopDirectoryOnly);
            }
            else if (pattern == "*.cs")
            {
                addDirectory(string.Empty, SearchOption.TopDirectoryOnly);
            }
            else
            {
                var exact = Path.GetFullPath(Path.Combine(installPath, pattern.Replace('/', Path.DirectorySeparatorChar)));
                if (File.Exists(exact))
                {
                    found.Add(exact);
                }
            }
        }

        return [.. found.OrderBy(static path => path, StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>
    /// 构建测试编译引用的程序集元数据
    /// </summary>
    /// <returns>按程序集简单名索引的元数据引用，磁盘上已不存在的程序集不纳入</returns>
    internal static Dictionary<string, MetadataReference> BuildReferences()
    {
        var references = new Dictionary<string, MetadataReference>(StringComparer.OrdinalIgnoreCase);

        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            if (assembly.IsDynamic || string.IsNullOrEmpty(assembly.Location) || !File.Exists(assembly.Location))
            {
                continue;
            }

            references.TryAdd(assembly.GetName().Name!, CreateReference(assembly.Location));
        }

        foreach (var dll in Directory.GetFiles(AppContext.BaseDirectory, "*.dll", SearchOption.TopDirectoryOnly))
        {
            references.TryAdd(Path.GetFileNameWithoutExtension(dll), CreateReference(dll));
        }

        if (AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") is string trustedPlatformAssemblies)
        {
            foreach (var path in trustedPlatformAssemblies.Split(Path.PathSeparator))
            {
                if (File.Exists(path))
                {
                    references.TryAdd(Path.GetFileNameWithoutExtension(path), CreateReference(path));
                }
            }
        }

        return references;
    }

    /// <summary>
    /// 创建程序集文件的元数据引用
    /// </summary>
    /// <remarks>
    /// 文件被占用时按共享方式读入内存。
    /// </remarks>
    /// <param name="path">程序集文件路径</param>
    /// <returns>元数据引用</returns>
    private static MetadataReference CreateReference(string path)
    {
        try
        {
            return MetadataReference.CreateFromFile(path);
        }
        catch (IOException)
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var buffer = new MemoryStream();
            file.CopyTo(buffer);
            buffer.Position = 0;
            return MetadataReference.CreateFromStream(buffer, filePath: path);
        }
    }
}
