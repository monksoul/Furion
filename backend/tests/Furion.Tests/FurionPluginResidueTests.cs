// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Scanning;
using System.Runtime.Loader;

namespace Furion.Tests;

/// <summary>
/// 插件扫描面的程序集句柄残留测试
/// </summary>
/// <remarks>
/// 扫描面是插件可见的只读自省接口，不得把别的插件的程序集或装载上下文交给调用方。
/// 已激活插件只以标识、版本与程序集简名出现，程序集强引用留在大脑内部。
/// </remarks>
public sealed class FurionPluginResidueTests
{
    /// <summary>
    /// 验证扫描面公开成员不暴露程序集句柄
    /// </summary>
    /// <remarks>
    /// 扫描面接口的返回值与参数、扫描结果模型的公开成员都不得出现程序集或装载上下文类型。
    /// 已激活插件清单的元素必须只含标识、版本与程序集简名三个字符串属性。
    /// </remarks>
    [Test]
    public async Task Scanner_DoesNotExposeAssemblyHandles()
    {
        var scannerType = typeof(IFurionPluginTypeScanner);
        var scannerMethods = scannerType.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
        foreach (var method in scannerMethods)
        {
            await Assert.That(ContainsAssemblyHandle(method.ReturnType))
                .IsFalse()
                .Because($"scanner method {method.Name} must not return assembly handles");
            foreach (var parameter in method.GetParameters())
            {
                await Assert.That(ContainsAssemblyHandle(parameter.ParameterType))
                    .IsFalse()
                    .Because($"scanner method {method.Name} must not accept an assembly handle in parameter {parameter.Name}");
            }
        }

        var activeMethod = scannerType.GetMethod(nameof(IFurionPluginTypeScanner.GetActivePluginAssemblies))!;
        var activeItemType = GetElementType(activeMethod.ReturnType);
        await Assert.That(activeItemType.FullName)
            .IsEqualTo("Furion.Plugins.Registry.FurionActivePluginSnapshot");

        var properties = activeItemType.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
        var propertyNames = string.Join(',', properties.Select(static property => property.Name).OrderBy(static name => name, StringComparer.Ordinal));
        await Assert.That(propertyNames).IsEqualTo("AssemblyName,PluginId,Version");
        foreach (var property in properties)
        {
            await Assert.That(property.PropertyType).IsEqualTo(typeof(string));
        }

        await Assert.That(string.Join(';', GetAssemblyHandleMembers(activeItemType))).IsEmpty();

        var attributedMethod = scannerType.GetMethod(nameof(IFurionPluginTypeScanner.ScanAttributedTypes))!;
        var attributedItemType = GetElementType(attributedMethod.ReturnType);
        var attributedProperties = attributedItemType.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
        var attributedPropertyNames = string.Join(',', attributedProperties.Select(static property => property.Name).OrderBy(static name => name, StringComparer.Ordinal));
        await Assert.That(attributedPropertyNames).IsEqualTo("AttributeTypeName,Declaration,PluginId,TypeFullName");
        foreach (var property in attributedProperties)
        {
            await Assert.That(property.PropertyType).IsEqualTo(typeof(string));
        }

        var scanningTypes = scannerType.Assembly.GetTypes()
            .Where(static type => type.IsPublic && type.Namespace == "Furion.Plugins.Scanning");
        foreach (var scanningType in scanningTypes)
        {
            await Assert.That(string.Join(';', GetAssemblyHandleMembers(scanningType))).IsEmpty();
        }

        await Assert.That(scannerType.Assembly.GetType("Furion.Plugins.Registry.FurionActivePluginAssembly")).IsNull();
    }

    /// <summary>
    /// 判断类型签名是否含程序集或装载上下文句柄
    /// </summary>
    /// <param name="type">待检查的类型</param>
    /// <returns>含程序集或装载上下文时返回真</returns>
    private static bool ContainsAssemblyHandle(Type type)
    {
        if (type == typeof(Assembly) || type == typeof(AssemblyLoadContext))
        {
            return true;
        }

        if (type.HasElementType)
        {
            return ContainsAssemblyHandle(type.GetElementType()!);
        }

        return type.IsGenericType && type.GetGenericArguments().Any(ContainsAssemblyHandle);
    }

    /// <summary>
    /// 取泛型集合类型里的元素类型
    /// </summary>
    /// <param name="type">集合类型</param>
    /// <returns>元素类型，非泛型时返回原类型</returns>
    private static Type GetElementType(Type type) => type.IsGenericType ? type.GetGenericArguments()[0] : type;

    /// <summary>
    /// 列出公开成员签名里出现程序集句柄的位置
    /// </summary>
    /// <param name="type">待检查的类型</param>
    /// <returns>命中描述，空表示没有程序集句柄</returns>
    private static IEnumerable<string> GetAssemblyHandleMembers(Type type)
    {
        var members = type.GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly);
        foreach (var member in members)
        {
            switch (member)
            {
                case MethodInfo method:
                    if (ContainsAssemblyHandle(method.ReturnType))
                    {
                        yield return $"{type.FullName}.{method.Name} returns an assembly handle";
                    }

                    foreach (var parameter in method.GetParameters())
                    {
                        if (ContainsAssemblyHandle(parameter.ParameterType))
                        {
                            yield return $"{type.FullName}.{method.Name} accepts an assembly handle in parameter {parameter.Name}";
                        }
                    }

                    break;
                case ConstructorInfo constructor:
                    foreach (var parameter in constructor.GetParameters())
                    {
                        if (ContainsAssemblyHandle(parameter.ParameterType))
                        {
                            yield return $"{type.FullName} accepts an assembly handle in constructor parameter {parameter.Name}";
                        }
                    }

                    break;
                case PropertyInfo property:
                    if (ContainsAssemblyHandle(property.PropertyType))
                    {
                        yield return $"{type.FullName}.{property.Name} returns an assembly handle";
                    }

                    break;
                case FieldInfo field:
                    if (ContainsAssemblyHandle(field.FieldType))
                    {
                        yield return $"{type.FullName}.{field.Name} is an assembly handle";
                    }

                    break;
            }
        }
    }
}
