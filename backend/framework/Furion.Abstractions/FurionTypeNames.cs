// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Globalization;
using System.Text;

namespace Furion;

/// <summary>
/// 类型短名渲染
/// </summary>
/// <remarks>
/// 把类型渲染成不含程序集限定与版本信息的短名。
/// 泛型实参一并展开，数组、指针与可空类型按 C# 习惯表达。
/// 只做呈现，短名相同的不同类型不作区分。
/// </remarks>
internal static class FurionTypeNames
{
    /// <summary>
    /// 渲染类型短名
    /// </summary>
    /// <param name="type">待渲染类型</param>
    /// <returns>类型短名</returns>
    /// <exception cref="ArgumentNullException">类型为空时抛出</exception>
    internal static string Format(Type type)
    {
        ArgumentNullException.ThrowIfNull(type);
        var builder = new StringBuilder();
        Append(builder, type);
        return builder.ToString();
    }

    /// <summary>
    /// 向构建器追加类型短名
    /// </summary>
    /// <remarks>
    /// 输出引用、指针、数组、可空、内置类型、嵌套类型与泛型实参，泛型参数名原样保留。
    /// </remarks>
    /// <param name="builder">目标构建器</param>
    /// <param name="type">待渲染类型</param>
    private static void Append(StringBuilder builder, Type type)
    {
        if (type.IsByRef)
        {
            Append(builder, type.GetElementType()!);
            builder.Append('&');
            return;
        }

        if (type.IsPointer)
        {
            Append(builder, type.GetElementType()!);
            builder.Append('*');
            return;
        }

        if (type.IsArray)
        {
            Append(builder, type.GetElementType()!);
            builder.Append('[').Append(',', type.GetArrayRank() - 1).Append(']');
            return;
        }

        if (Nullable.GetUnderlyingType(type) is { } underlying)
        {
            Append(builder, underlying);
            builder.Append('?');
            return;
        }

        if (type.IsGenericParameter)
        {
            builder.Append(type.Name);
            return;
        }

        if (TryGetKeyword(type) is { } keyword)
        {
            builder.Append(keyword);
            return;
        }

        var arguments = type.GetGenericArguments();
        if (type is { IsNested: true, DeclaringType: { } declaring })
        {
            Append(builder, ConstructDeclaringType(declaring, arguments));
            builder.Append('.');
        }

        var aritySeparator = type.Name.IndexOf('`');
        builder.Append(aritySeparator >= 0 ? type.Name[..aritySeparator] : type.Name);
        var arity = GenericArity(type.Name);
        if (arity <= 0)
        {
            return;
        }

        var offset = Math.Max(0, arguments.Length - arity);
        builder.Append('<');
        for (var index = offset; index < arguments.Length; index++)
        {
            if (index > offset)
            {
                builder.Append(", ");
            }

            Append(builder, arguments[index]);
        }

        builder.Append('>');
    }

    /// <summary>
    /// 还原嵌套类型的已构造声明类型
    /// </summary>
    /// <param name="declaring">嵌套类型的声明类型</param>
    /// <param name="arguments">嵌套类型的全部泛型实参，含声明类型的实参</param>
    /// <returns>已构造的声明类型</returns>
    private static Type ConstructDeclaringType(Type declaring, Type[] arguments)
    {
        var declaringArity = GenericArity(declaring.Name);
        if (!declaring.IsGenericTypeDefinition || declaringArity <= 0 || arguments.Length < declaringArity)
        {
            return declaring;
        }

        return declaring.MakeGenericType(arguments[..declaringArity]);
    }

    /// <summary>
    /// 取类型短名的泛型参数个数
    /// </summary>
    /// <param name="name">类型短名</param>
    /// <returns>泛型参数个数，无标记时为零</returns>
    private static int GenericArity(string name)
    {
        var separator = name.IndexOf('`');
        return separator >= 0 && int.TryParse(name.AsSpan(separator + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var arity) ? arity : 0;
    }

    /// <summary>
    /// 取内置类型对应的 C# 关键字
    /// </summary>
    /// <param name="type">待取关键字的类型</param>
    /// <returns>C# 关键字，非内置类型时为空</returns>
    private static string? TryGetKeyword(Type type)
    {
        if (type.IsEnum)
        {
            return null;
        }

        return Type.GetTypeCode(type) switch
        {
            TypeCode.Boolean => "bool",
            TypeCode.Byte => "byte",
            TypeCode.SByte => "sbyte",
            TypeCode.Char => "char",
            TypeCode.Decimal => "decimal",
            TypeCode.Double => "double",
            TypeCode.Single => "float",
            TypeCode.Int32 => "int",
            TypeCode.UInt32 => "uint",
            TypeCode.Int64 => "long",
            TypeCode.UInt64 => "ulong",
            TypeCode.Int16 => "short",
            TypeCode.UInt16 => "ushort",
            TypeCode.String => "string",
            TypeCode.Object => type == typeof(object) ? "object" : null,
            _ => null
        };
    }
}
