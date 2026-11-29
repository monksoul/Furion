// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace Furion.Pack;

/// <summary>
/// 打包期进程内卸载风险检查
/// </summary>
/// <remarks>
/// 不加载插件程序集，打包期不执行插件代码。
/// 原生导入、COM 导入与动态调用引用只给出提示。
/// 进程型插件不参与这些检查。
/// </remarks>
internal static class FurionRuntimeRiskInspector
{
    /// <summary>
    /// 动态调用运行时程序集名
    /// </summary>
    private static readonly HashSet<string> s_dynamicRuntimeAssemblies = new(StringComparer.OrdinalIgnoreCase)
    {
        "Microsoft.CSharp",
        "System.Dynamic.Runtime"
    };

    /// <summary>
    /// 检查包内程序集的卸载风险
    /// </summary>
    /// <param name="files">包内条目与物理路径</param>
    /// <param name="shape">插件形态</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>提示清单</returns>
    /// <exception cref="OperationCanceledException">取消令牌被触发时抛出</exception>
    public static IReadOnlyList<string> Inspect(IReadOnlyDictionary<string, string> files, FurionPluginShape shape, CancellationToken cancellationToken)
    {
        if (shape is FurionPluginShape.Process)
        {
            return [];
        }

        var warnings = new List<string>();
        if (files.Keys.Any(static name => name.Replace('\\', '/').StartsWith("runtimes/", StringComparison.OrdinalIgnoreCase)))
        {
            warnings.Add("The package carries a runtimes/ folder. Native assets under runtimes/ are loaded outside the plugin assembly load context and keep the load context alive after unload; prefer a process-shaped plugin when native dependencies are required.");
        }

        foreach (var (entryName, fullPath) in files)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!entryName.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            try
            {
                using var stream = File.OpenRead(fullPath);
                using var reader = new PEReader(stream);
                if (!reader.HasMetadata)
                {
                    continue;
                }

                var metadata = reader.GetMetadataReader();
                var assemblyName = metadata.IsAssembly ? metadata.GetString(metadata.GetAssemblyDefinition().Name) : Path.GetFileNameWithoutExtension(entryName);
                var nativeImport = FindNativeImport(metadata);
                if (nativeImport is not null)
                {
                    warnings.Add($"Assembly '{assemblyName}' declares native import '{nativeImport}'. In-process native handles are process-pinned; release them through IFurionPluginResourceLedger or ship this plugin with shape 'process'.");
                }

                if (FindComImport(metadata) is { } comImport)
                {
                    warnings.Add($"Assembly '{assemblyName}' declares COM import type '{comImport}'. Release every COM reference and callback, or ship this plugin with shape 'process'.");
                }

                if (ReferencesDynamicRuntime(metadata))
                {
                    warnings.Add($"Assembly '{assemblyName}' references the dynamic language runtime. The runtime symbol table and call-site caches have no public cleanup API; avoid dynamic or ship this plugin with shape 'process'.");
                }
            }
            catch (BadImageFormatException)
            {
            }
            catch (IOException)
            {
            }
        }

        return warnings;
    }

    /// <summary>
    /// 查找第一条原生导入
    /// </summary>
    /// <param name="metadata">程序集元数据</param>
    /// <returns>原生导入的模块与方法名，未找到时为空</returns>
    private static string? FindNativeImport(MetadataReader metadata)
    {
        foreach (var typeHandle in metadata.TypeDefinitions)
        {
            var type = metadata.GetTypeDefinition(typeHandle);
            foreach (var methodHandle in type.GetMethods())
            {
                var method = metadata.GetMethodDefinition(methodHandle);
                if (!method.Attributes.HasFlag(MethodAttributes.PinvokeImpl))
                {
                    continue;
                }

                var import = method.GetImport();
                return metadata.GetString(metadata.GetModuleReference(import.Module).Name) + "!" + metadata.GetString(method.Name);
            }
        }

        return null;
    }

    /// <summary>
    /// 查找第一个 COM 导入类型
    /// </summary>
    /// <param name="metadata">程序集元数据</param>
    /// <returns>类型全名，未发现时为空</returns>
    private static string? FindComImport(MetadataReader metadata)
    {
        foreach (var typeHandle in metadata.TypeDefinitions)
        {
            var type = metadata.GetTypeDefinition(typeHandle);
            if (!type.Attributes.HasFlag(TypeAttributes.Import))
            {
                continue;
            }

            var typeNamespace = metadata.GetString(type.Namespace);
            var typeName = metadata.GetString(type.Name);
            return typeNamespace.Length == 0 ? typeName : typeNamespace + "." + typeName;
        }

        return null;
    }

    /// <summary>
    /// 判断程序集是否引用动态调用运行时
    /// </summary>
    /// <param name="metadata">程序集元数据</param>
    /// <returns>引用时返回真</returns>
    private static bool ReferencesDynamicRuntime(MetadataReader metadata)
    {
        foreach (var referenceHandle in metadata.AssemblyReferences)
        {
            if (s_dynamicRuntimeAssemblies.Contains(metadata.GetString(metadata.GetAssemblyReference(referenceHandle).Name)))
            {
                return true;
            }
        }

        foreach (var referenceHandle in metadata.TypeReferences)
        {
            var reference = metadata.GetTypeReference(referenceHandle);
            if (string.Equals(metadata.GetString(reference.Namespace), "System.Dynamic", StringComparison.Ordinal)
                || string.Equals(metadata.GetString(reference.Namespace), "Microsoft.CSharp.RuntimeBinder", StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}
