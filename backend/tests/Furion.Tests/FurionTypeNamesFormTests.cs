// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 类型短名渲染的形态与关键字覆盖测试
/// </summary>
/// <remarks>
/// 覆盖指针、多维数组、枚举、内嵌泛型声明类型与内置类型关键字。
/// 每种形态都断言渲染结果与 C# 书写习惯一致。
/// </remarks>
public sealed class FurionTypeNamesFormTests
{
    /// <summary>
    /// 内置类型渲染为 C# 关键字
    /// </summary>
    /// <param name="type">待渲染类型</param>
    /// <param name="expected">期望短名</param>
    [Test]
    [Arguments(typeof(bool), "bool")]
    [Arguments(typeof(byte), "byte")]
    [Arguments(typeof(sbyte), "sbyte")]
    [Arguments(typeof(char), "char")]
    [Arguments(typeof(decimal), "decimal")]
    [Arguments(typeof(double), "double")]
    [Arguments(typeof(float), "float")]
    [Arguments(typeof(int), "int")]
    [Arguments(typeof(uint), "uint")]
    [Arguments(typeof(long), "long")]
    [Arguments(typeof(ulong), "ulong")]
    [Arguments(typeof(short), "short")]
    [Arguments(typeof(ushort), "ushort")]
    [Arguments(typeof(string), "string")]
    [Arguments(typeof(object), "object")]
    public async Task Format_BuiltInType_RendersKeyword(Type type, string expected)
        => await Assert.That(FurionTypeNames.Format(type)).IsEqualTo(expected);

    /// <summary>
    /// 枚举不按内置类型渲染，按类型名渲染
    /// </summary>
    [Test]
    public async Task Format_EnumType_RendersTypeName()
        => await Assert.That(FurionTypeNames.Format(typeof(DayOfWeek))).IsEqualTo(nameof(DayOfWeek));

    /// <summary>
    /// 非泛型非内置类型只渲染类型名
    /// </summary>
    [Test]
    public async Task Format_PlainType_RendersTypeName()
        => await Assert.That(FurionTypeNames.Format(typeof(Uri))).IsEqualTo(nameof(Uri));

    /// <summary>
    /// 指针类型渲染为星号后缀
    /// </summary>
    [Test]
    public async Task Format_PointerType_RendersAsterisk()
        => await Assert.That(FurionTypeNames.Format(typeof(int).MakePointerType())).IsEqualTo("int*");

    /// <summary>
    /// 二维数组渲染为逗号分隔的方括号
    /// </summary>
    [Test]
    public async Task Format_MultiDimensionalArray_RendersCommas()
        => await Assert.That(FurionTypeNames.Format(typeof(int[,]))).IsEqualTo("int[,]");

    /// <summary>
    /// 指针与引用叠加时由内到外渲染
    /// </summary>
    [Test]
    public async Task Format_ByRefPointerType_RendersBothMarkers()
        => await Assert.That(FurionTypeNames.Format(typeof(int).MakePointerType().MakePointerType())).IsEqualTo("int**");

    /// <summary>
    /// 泛型声明类型里的内嵌泛型类型按外层实参还原
    /// </summary>
    [Test]
    public async Task Format_NestedGenericInsideGeneric_RendersDeclaringArguments()
        => await Assert.That(FurionTypeNames.Format(typeof(Outer<int>.Inner<string>))).IsEqualTo("FurionTypeNamesFormTests.Outer<int>.Inner<string>");

    /// <summary>
    /// 内嵌在非泛型类型里的类型只补声明类型名
    /// </summary>
    [Test]
    public async Task Format_NestedInsidePlainType_RendersDeclaringName()
        => await Assert.That(FurionTypeNames.Format(typeof(Plain.Inner))).IsEqualTo("FurionTypeNamesFormTests.Plain.Inner");

    /// <summary>
    /// 空类型参数被拒绝
    /// </summary>
    [Test]
    public async Task Format_NullType_Throws()
        => await Assert.That(() => FurionTypeNames.Format(null!)).ThrowsExactly<ArgumentNullException>();

    /// <summary>
    /// 泛型声明类型夹具
    /// </summary>
    /// <typeparam name="T">外层类型实参</typeparam>
    private sealed class Outer<T>
    {
        /// <summary>
        /// 内嵌泛型类型
        /// </summary>
        /// <typeparam name="U">内层类型实参</typeparam>
        internal sealed class Inner<U>;
    }

    /// <summary>
    /// 非泛型声明类型夹具
    /// </summary>
    private sealed class Plain
    {
        /// <summary>
        /// 内嵌类型
        /// </summary>
        internal sealed class Inner;
    }
}
