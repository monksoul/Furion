// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace Furion.Tests;

/// <summary>
/// 类型短名渲染的测试
/// </summary>
/// <remarks>
/// 泛型实参、嵌套泛型、数组、可空、开放泛型与嵌套类型都按 C# 习惯渲染。
/// 渲染结果不含程序集限定与版本信息。
/// </remarks>
public sealed class FurionTypeNamesTests
{
    /// <summary>
    /// 验证泛型实参渲染为短名
    /// </summary>
    [Test]
    public async Task Format_GenericArgument_RendersShortName()
    {
        await Assert.That(FurionTypeNames.Format(typeof(IConfigureOptions<MvcOptions>))).IsEqualTo("IConfigureOptions<MvcOptions>");
    }

    /// <summary>
    /// 验证嵌套泛型实参递归渲染
    /// </summary>
    [Test]
    public async Task Format_NestedGenericArguments_RenderRecursively()
    {
        await Assert.That(FurionTypeNames.Format(typeof(IConfigureOptions<Dictionary<string, IConfigureOptions<MvcOptions>>>))).IsEqualTo("IConfigureOptions<Dictionary<string, IConfigureOptions<MvcOptions>>>");
    }

    /// <summary>
    /// 验证数组类型按 C# 习惯渲染
    /// </summary>
    [Test]
    public async Task Format_ArrayTypes_RenderCSharpSyntax()
    {
        await Assert.That(FurionTypeNames.Format(typeof(MvcOptions[]))).IsEqualTo("MvcOptions[]");
        await Assert.That(FurionTypeNames.Format(typeof(MvcOptions[,]))).IsEqualTo("MvcOptions[,]");
        await Assert.That(FurionTypeNames.Format(typeof(MvcOptions[][]))).IsEqualTo("MvcOptions[][]");
    }

    /// <summary>
    /// 验证可空值类型按 C# 习惯渲染
    /// </summary>
    [Test]
    public async Task Format_NullableType_RendersQuestionMark()
    {
        await Assert.That(FurionTypeNames.Format(typeof(int?))).IsEqualTo("int?");
        await Assert.That(FurionTypeNames.Format(typeof(List<int?>))).IsEqualTo("List<int?>");
    }

    /// <summary>
    /// 验证开放泛型按泛型参数名渲染
    /// </summary>
    [Test]
    public async Task Format_OpenGenericType_RendersGenericParameterName()
    {
        await Assert.That(FurionTypeNames.Format(typeof(IConfigureOptions<>))).IsEqualTo("IConfigureOptions<TOptions>");
    }

    /// <summary>
    /// 验证嵌套类型保留声明类型短名
    /// </summary>
    [Test]
    public async Task Format_NestedType_RendersDeclaringType()
    {
        await Assert.That(FurionTypeNames.Format(typeof(Dictionary<string, int>.KeyCollection))).IsEqualTo("Dictionary<string, int>.KeyCollection");
    }

    /// <summary>
    /// 验证按引用传递类型渲染为与号后缀
    /// </summary>
    [Test]
    public async Task Format_ByRefType_RendersAmpersand()
    {
        await Assert.That(FurionTypeNames.Format(typeof(int).MakeByRefType())).IsEqualTo("int&");
    }

    /// <summary>
    /// 验证渲染结果不含程序集限定与版本信息
    /// </summary>
    [Test]
    public async Task Format_GenericArgument_OmitsAssemblyQualification()
    {
        var rendered = FurionTypeNames.Format(typeof(IConfigureOptions<MvcOptions>));

        await Assert.That(rendered).DoesNotContain("Version=");
        await Assert.That(rendered).DoesNotContain("Culture=");
        await Assert.That(rendered).DoesNotContain("PublicKeyToken");
        await Assert.That(rendered).DoesNotContain("Microsoft.Extensions.Options");
    }
}
