// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

namespace Furion.Pack;

/// <summary>
/// 入口程序集静态校验器
/// </summary>
/// <remarks>
/// 只读 PE 元数据，不加载程序集。
/// 收集实现 <c>IFurionPlugin</c> 的非抽象类型并检查公开无参构造函数。
/// </remarks>
internal static class FurionEntryAssemblyInspector
{
    /// <summary>
    /// 插件入口契约接口命名空间
    /// </summary>
    private const string PluginInterfaceNamespace = "Furion.Plugins.Registry";

    /// <summary>
    /// 插件入口契约接口名
    /// </summary>
    private const string PluginInterfaceName = "IFurionPlugin";

    /// <summary>
    /// 平台契约程序集名
    /// </summary>
    private const string AbstractionsAssemblyName = "Furion.Abstractions";

    /// <summary>
    /// 校验结果
    /// </summary>
    /// <param name="ReferencesAbstractions">入口程序集是否引用平台契约程序集</param>
    /// <param name="PluginTypes">程序集内全部符合入口契约的类型</param>
    internal sealed record Inspection(bool ReferencesAbstractions, IReadOnlyList<PluginType> PluginTypes);

    /// <summary>
    /// 一个候选插件入口类型
    /// </summary>
    /// <param name="FullName">类型全名</param>
    /// <param name="HasPublicParameterlessConstructor">是否存在公开无参实例构造函数</param>
    internal sealed record PluginType(string FullName, bool HasPublicParameterlessConstructor);

    /// <summary>
    /// 静态检查入口程序集
    /// </summary>
    /// <remarks>
    /// 个别类型元数据损坏只跳过这个类型，不放弃整份入口校验。
    /// </remarks>
    /// <param name="assemblyPath">入口程序集文件路径</param>
    /// <returns>校验结果</returns>
    /// <exception cref="ArgumentNullException">入口程序集文件路径为 null 时抛出</exception>
    /// <exception cref="ArgumentException">入口程序集文件路径为空或只含空白时抛出</exception>
    public static Inspection Inspect(string assemblyPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(assemblyPath);
        try
        {
            using var stream = File.OpenRead(assemblyPath);
            using var reader = new PEReader(stream);
            if (!reader.HasMetadata)
            {
                return new Inspection(false, []);
            }

            var metadata = reader.GetMetadataReader();
            var referencesAbstractions = false;
            foreach (var handle in metadata.AssemblyReferences)
            {
                var reference = metadata.GetAssemblyReference(handle);
                if (string.Equals(metadata.GetString(reference.Name), AbstractionsAssemblyName, StringComparison.Ordinal))
                {
                    referencesAbstractions = true;
                    break;
                }
            }

            var types = new List<PluginType>();
            foreach (var handle in metadata.TypeDefinitions)
            {
                try
                {
                    var type = metadata.GetTypeDefinition(handle);
                    if (type.Attributes.HasFlag(TypeAttributes.Abstract) || type.Attributes.HasFlag(TypeAttributes.Interface))
                    {
                        continue;
                    }

                    if (!ImplementsPluginInterface(metadata, type, [], Path.GetDirectoryName(assemblyPath), 0, []))
                    {
                        continue;
                    }

                    var typeNamespace = metadata.GetString(type.Namespace);
                    var typeName = metadata.GetString(type.Name);
                    types.Add(new PluginType(
                        typeNamespace.Length == 0 ? typeName : typeNamespace + "." + typeName,
                        HasPublicParameterlessConstructor(metadata, type)));
                }
                catch (BadImageFormatException)
                {
                }
            }

            return new Inspection(referencesAbstractions, types);
        }
        catch (BadImageFormatException)
        {
            return new Inspection(false, []);
        }
        catch (IOException)
        {
            return new Inspection(false, []);
        }
    }

    /// <summary>
    /// 判断类型是否直接或间接实现入口契约
    /// </summary>
    /// <param name="metadata">程序集元数据</param>
    /// <param name="type">待判定的类型</param>
    /// <param name="visited">已展开的接口与基类</param>
    /// <param name="searchDirectory">同目录程序集搜索路径，可为空</param>
    /// <param name="depth">跨程序集递归深度</param>
    /// <param name="externalVisited">已展开的跨程序集类型</param>
    /// <returns>绑定插件入口契约时返回真</returns>
    private static bool ImplementsPluginInterface(MetadataReader metadata, TypeDefinition type, HashSet<TypeDefinitionHandle> visited, string? searchDirectory, int depth, HashSet<string> externalVisited)
    {
        foreach (var implHandle in type.GetInterfaceImplementations())
        {
            if (InterfaceClosureBindsPlugin(metadata, metadata.GetInterfaceImplementation(implHandle).Interface, visited, searchDirectory, depth, externalVisited))
            {
                return true;
            }
        }

        var baseHandle = ResolveTypeDefinition(metadata, type.BaseType);
        while (baseHandle is { } baseTypeHandle)
        {
            if (!visited.Add(baseTypeHandle))
            {
                break;
            }

            var baseType = metadata.GetTypeDefinition(baseTypeHandle);
            foreach (var implHandle in baseType.GetInterfaceImplementations())
            {
                if (InterfaceClosureBindsPlugin(metadata, metadata.GetInterfaceImplementation(implHandle).Interface, visited, searchDirectory, depth, externalVisited))
                {
                    return true;
                }
            }

            baseHandle = ResolveTypeDefinition(metadata, baseType.BaseType);
        }

        return ResolveTypeReference(metadata, type.BaseType) is { } externalBase
            && ExternalBaseImplements(metadata, externalBase, searchDirectory, depth, externalVisited);
    }

    /// <summary>
    /// 在相邻程序集里继续检查跨程序集基类
    /// </summary>
    /// <remarks>
    /// 只查同目录同名程序集文件，最多递归八层。
    /// </remarks>
    /// <param name="metadata">程序集元数据</param>
    /// <param name="reference">基类类型引用</param>
    /// <param name="searchDirectory">同目录程序集搜索路径</param>
    /// <param name="depth">当前递归深度</param>
    /// <param name="visited">已展开的跨程序集类型</param>
    /// <returns>外部基类链绑定插件契约时返回真</returns>
    private static bool ExternalBaseImplements(MetadataReader metadata, TypeReference reference, string? searchDirectory, int depth, HashSet<string> visited)
    {
        if (searchDirectory is null || depth >= 8 || reference.ResolutionScope.Kind is not HandleKind.AssemblyReference)
        {
            return false;
        }

        var assemblyReference = metadata.GetAssemblyReference((AssemblyReferenceHandle)reference.ResolutionScope);
        var assemblyName = metadata.GetString(assemblyReference.Name);
        var typeNamespace = metadata.GetString(reference.Namespace);
        var typeName = metadata.GetString(reference.Name);
        if (!visited.Add(assemblyName + "|" + typeNamespace + "." + typeName))
        {
            return false;
        }

        var path = Path.Combine(searchDirectory, assemblyName + ".dll");
        if (!File.Exists(path))
        {
            return false;
        }

        try
        {
            using var stream = File.OpenRead(path);
            using var reader = new PEReader(stream);
            if (!reader.HasMetadata)
            {
                return false;
            }

            var external = reader.GetMetadataReader();
            foreach (var handle in external.TypeDefinitions)
            {
                var definition = external.GetTypeDefinition(handle);
                if (!string.Equals(external.GetString(definition.Namespace), typeNamespace, StringComparison.Ordinal)
                    || !string.Equals(external.GetString(definition.Name), typeName, StringComparison.Ordinal))
                {
                    continue;
                }

                return ImplementsPluginInterface(external, definition, [], searchDirectory, depth + 1, visited);
            }
        }
        catch (BadImageFormatException)
        {
        }
        catch (IOException)
        {
        }

        return false;
    }

    /// <summary>
    /// 从基类句柄取出跨程序集类型引用
    /// </summary>
    /// <param name="metadata">程序集元数据</param>
    /// <param name="handle">基类句柄</param>
    /// <returns>跨程序集类型引用，没有时为空</returns>
    private static TypeReference? ResolveTypeReference(MetadataReader metadata, EntityHandle handle)
    {
        if (handle.Kind is HandleKind.TypeReference)
        {
            return metadata.GetTypeReference((TypeReferenceHandle)handle);
        }

        if (handle.Kind is HandleKind.TypeSpecification)
        {
            var decoded = DecodeTypeSpecification(metadata, (TypeSpecificationHandle)handle);
            if (decoded.Kind is HandleKind.TypeReference)
            {
                return metadata.GetTypeReference((TypeReferenceHandle)decoded);
            }
        }

        return null;
    }

    /// <summary>
    /// 把类型句柄解析为同程序集类型定义
    /// </summary>
    /// <param name="metadata">程序集元数据</param>
    /// <param name="handle">基类型句柄</param>
    /// <returns>同程序集类型定义句柄，不可解析时为空</returns>
    private static TypeDefinitionHandle? ResolveTypeDefinition(MetadataReader metadata, EntityHandle handle)
    {
        if (handle.IsNil)
        {
            return null;
        }

        if (handle.Kind is HandleKind.TypeDefinition)
        {
            return (TypeDefinitionHandle)handle;
        }

        if (handle.Kind is HandleKind.TypeSpecification)
        {
            var decoded = DecodeTypeSpecification(metadata, (TypeSpecificationHandle)handle);
            if (decoded.Kind is HandleKind.TypeDefinition)
            {
                return (TypeDefinitionHandle)decoded;
            }
        }

        return null;
    }

    /// <summary>
    /// 把类型规格解码为类型句柄
    /// </summary>
    /// <param name="metadata">程序集元数据</param>
    /// <param name="handle">类型规格句柄</param>
    /// <returns>解码出的类型句柄，解析不到时为空句柄</returns>
    private static EntityHandle DecodeTypeSpecification(MetadataReader metadata, TypeSpecificationHandle handle)
    {
        var blob = metadata.GetBlobReader(metadata.GetTypeSpecification(handle).Signature);
        return new SignatureDecoder<EntityHandle, object?>(TypeHandleProvider.Instance, metadata, genericContext: null).DecodeType(ref blob);
    }

    /// <summary>
    /// 判定接口实现记录是否绑定插件入口契约
    /// </summary>
    /// <param name="metadata">程序集元数据</param>
    /// <param name="handle">接口句柄</param>
    /// <param name="visited">已展开的同程序集接口</param>
    /// <param name="searchDirectory">同目录程序集搜索路径，可为空</param>
    /// <param name="depth">跨程序集递归深度</param>
    /// <param name="externalVisited">已展开的跨程序集接口</param>
    /// <returns>绑定插件入口契约时返回真</returns>
    private static bool InterfaceClosureBindsPlugin(MetadataReader metadata, EntityHandle handle, HashSet<TypeDefinitionHandle> visited, string? searchDirectory, int depth, HashSet<string> externalVisited)
    {
        if (IsPluginInterfaceReference(metadata, handle))
        {
            return true;
        }

        if (handle.Kind is HandleKind.TypeSpecification)
        {
            var decoded = DecodeTypeSpecification(metadata, (TypeSpecificationHandle)handle);
            if (decoded.Kind is HandleKind.TypeReference)
            {
                var specificationReference = metadata.GetTypeReference((TypeReferenceHandle)decoded);
                return IsPluginInterfaceReference(metadata, decoded)
                    || ExternalInterfaceBindsPlugin(metadata, specificationReference, searchDirectory, depth, externalVisited);
            }

            if (decoded.Kind is not HandleKind.TypeDefinition)
            {
                return false;
            }

            handle = decoded;
        }

        if (handle.Kind is HandleKind.TypeReference)
        {
            return ExternalInterfaceBindsPlugin(metadata, metadata.GetTypeReference((TypeReferenceHandle)handle), searchDirectory, depth, externalVisited);
        }

        if (handle.Kind is not HandleKind.TypeDefinition)
        {
            return false;
        }

        var interfaceHandle = (TypeDefinitionHandle)handle;
        if (!visited.Add(interfaceHandle))
        {
            return false;
        }

        var definition = metadata.GetTypeDefinition(interfaceHandle);
        foreach (var implHandle in definition.GetInterfaceImplementations())
        {
            if (InterfaceClosureBindsPlugin(metadata, metadata.GetInterfaceImplementation(implHandle).Interface, visited, searchDirectory, depth, externalVisited))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 在相邻程序集里继续展开接口闭包
    /// </summary>
    /// <remarks>
    /// 只查同目录同名程序集文件，最多递归八层。
    /// </remarks>
    /// <param name="metadata">程序集元数据</param>
    /// <param name="reference">接口类型引用</param>
    /// <param name="searchDirectory">同目录程序集搜索路径</param>
    /// <param name="depth">当前递归深度</param>
    /// <param name="externalVisited">已展开的跨程序集接口</param>
    /// <returns>外部接口闭包绑定插件契约时返回真</returns>
    private static bool ExternalInterfaceBindsPlugin(MetadataReader metadata, TypeReference reference, string? searchDirectory, int depth, HashSet<string> externalVisited)
    {
        if (searchDirectory is null || depth >= 8 || reference.ResolutionScope.Kind is not HandleKind.AssemblyReference)
        {
            return false;
        }

        var assemblyReference = metadata.GetAssemblyReference((AssemblyReferenceHandle)reference.ResolutionScope);
        var assemblyName = metadata.GetString(assemblyReference.Name);
        var typeNamespace = metadata.GetString(reference.Namespace);
        var typeName = metadata.GetString(reference.Name);
        if (!externalVisited.Add(assemblyName + "|" + typeNamespace + "." + typeName))
        {
            return false;
        }

        var path = Path.Combine(searchDirectory, assemblyName + ".dll");
        if (!File.Exists(path))
        {
            return false;
        }

        try
        {
            using var stream = File.OpenRead(path);
            using var reader = new PEReader(stream);
            if (!reader.HasMetadata)
            {
                return false;
            }

            var external = reader.GetMetadataReader();
            foreach (var handle in external.TypeDefinitions)
            {
                var definition = external.GetTypeDefinition(handle);
                if (!string.Equals(external.GetString(definition.Namespace), typeNamespace, StringComparison.Ordinal)
                    || !string.Equals(external.GetString(definition.Name), typeName, StringComparison.Ordinal))
                {
                    continue;
                }

                var interfaces = new HashSet<TypeDefinitionHandle>();
                foreach (var implHandle in definition.GetInterfaceImplementations())
                {
                    if (InterfaceClosureBindsPlugin(external, external.GetInterfaceImplementation(implHandle).Interface, interfaces, Path.GetDirectoryName(path), depth + 1, externalVisited))
                    {
                        return true;
                    }
                }
            }
        }
        catch (BadImageFormatException)
        {
        }
        catch (IOException)
        {
        }

        return false;
    }

    /// <summary>
    /// 判定类型句柄指向插件入口契约接口
    /// </summary>
    /// <param name="metadata">元数据读取器</param>
    /// <param name="handle">类型句柄</param>
    /// <returns>指向插件入口契约接口时返回真</returns>
    private static bool IsPluginInterfaceReference(MetadataReader metadata, EntityHandle handle)
    {
        if (handle.Kind is not HandleKind.TypeReference)
        {
            return false;
        }

        var reference = metadata.GetTypeReference((TypeReferenceHandle)handle);
        return string.Equals(metadata.GetString(reference.Name), PluginInterfaceName, StringComparison.Ordinal)
            && string.Equals(metadata.GetString(reference.Namespace), PluginInterfaceNamespace, StringComparison.Ordinal);
    }

    /// <summary>
    /// 判定类型是否声明公开无参实例构造函数
    /// </summary>
    /// <param name="metadata">元数据读取器</param>
    /// <param name="type">类型定义</param>
    /// <returns>声明公开无参实例构造函数时返回真</returns>
    private static bool HasPublicParameterlessConstructor(MetadataReader metadata, TypeDefinition type)
    {
        foreach (var methodHandle in type.GetMethods())
        {
            var method = metadata.GetMethodDefinition(methodHandle);
            if (!string.Equals(metadata.GetString(method.Name), ".ctor", StringComparison.Ordinal))
            {
                continue;
            }

            if (!method.Attributes.HasFlag(MethodAttributes.Public) || method.Attributes.HasFlag(MethodAttributes.Static))
            {
                continue;
            }

            if (method.GetParameters().Count == 0)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 类型签名到类型句柄的解码器
    /// </summary>
    private sealed class TypeHandleProvider : ISignatureTypeProvider<EntityHandle, object?>
    {
        /// <summary>
        /// 共享实例
        /// </summary>
        public static readonly TypeHandleProvider Instance = new();

        /// <inheritdoc />
        public EntityHandle GetArrayType(EntityHandle elementType, ArrayShape shape) => elementType;

        /// <inheritdoc />
        public EntityHandle GetByReferenceType(EntityHandle elementType) => elementType;

        /// <inheritdoc />
        public EntityHandle GetFunctionPointerType(MethodSignature<EntityHandle> signature) => default;

        /// <inheritdoc />
        public EntityHandle GetGenericInstantiation(EntityHandle genericType, ImmutableArray<EntityHandle> typeArguments) => genericType;

        /// <inheritdoc />
        public EntityHandle GetGenericMethodParameter(object? genericContext, int index) => default;

        /// <inheritdoc />
        public EntityHandle GetGenericTypeParameter(object? genericContext, int index) => default;

        /// <inheritdoc />
        public EntityHandle GetModifiedType(EntityHandle modifier, EntityHandle unmodifiedType, bool isRequired) => unmodifiedType;

        /// <inheritdoc />
        public EntityHandle GetPinnedType(EntityHandle elementType) => elementType;

        /// <inheritdoc />
        public EntityHandle GetPointerType(EntityHandle elementType) => elementType;

        /// <inheritdoc />
        public EntityHandle GetPrimitiveType(PrimitiveTypeCode typeCode) => default;

        /// <inheritdoc />
        public EntityHandle GetSZArrayType(EntityHandle elementType) => elementType;

        /// <inheritdoc />
        public EntityHandle GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind) => handle;

        /// <inheritdoc />
        public EntityHandle GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind) => handle;

        /// <inheritdoc />
        public EntityHandle GetTypeFromSpecification(MetadataReader reader, object? genericContext, TypeSpecificationHandle handle, byte rawTypeKind) => handle;
    }
}
