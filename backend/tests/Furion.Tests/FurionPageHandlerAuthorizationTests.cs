// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.Mvc.Pages;
using Furion.Plugins.Identity;
using Furion.Web.Authentication;
using Furion.Web.Endpoints;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.ApplicationModels;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Furion.Tests;

/// <summary>
/// 插件 Razor Pages 处理器级授权语义测试
/// </summary>
/// <remarks>
/// Razor Pages 按整页授权，处理器级特性要么全页一致生效，要么在模型期报错。
/// 不允许处理器级特性把权限悄悄放大到其他处理器。
/// </remarks>
public sealed class FurionPageHandlerAuthorizationTests
{
    /// <summary>
    /// 验证全部处理器都标注 AllowAnonymous 时整页匿名
    /// </summary>
    [Test]
    public async Task PageHandlerAllowAnonymous_IsAnonymous()
    {
        var model = CreateModel(
            typeof(AnonymousPage),
            [],
            (typeof(AnonymousPage).GetMethod(nameof(AnonymousPage.OnGet))!, typeof(AnonymousPage).GetMethod(nameof(AnonymousPage.OnGet))!.GetCustomAttributes(true)));

        RunProvider(model, typeof(AnonymousPage));

        var metadata = (await Assert.That(model.EndpointMetadata.OfType<FurionPluginEndpointMetadata>()).HasSingleItem())!;
        await Assert.That(metadata.Anonymous).IsTrue();
        await Assert.That(model.EndpointMetadata.OfType<IAuthorizeData>()).IsEmpty();
    }

    /// <summary>
    /// 验证部分处理器匿名、部分受保护时在模型期报错
    /// </summary>
    [Test]
    public async Task PageHandlerAllowAnonymous_MixedHandlers_Throws()
    {
        var model = CreateModel(
            typeof(MixedPage),
            [],
            (typeof(MixedPage).GetMethod(nameof(MixedPage.OnGetOpen))!, typeof(MixedPage).GetMethod(nameof(MixedPage.OnGetOpen))!.GetCustomAttributes(true)),
            (typeof(MixedPage).GetMethod(nameof(MixedPage.OnGetSecure))!, typeof(MixedPage).GetMethod(nameof(MixedPage.OnGetSecure))!.GetCustomAttributes(true)));

        var exception = (await Assert.That(() => RunProvider(model, typeof(MixedPage))).ThrowsExactly<InvalidOperationException>())!;

        await Assert.That(exception.Message).Contains("[AllowAnonymous]");
    }

    /// <summary>
    /// 验证处理器级权限与页面级权限不一致时在模型期报错，不会放大到其他处理器
    /// </summary>
    [Test]
    public async Task PageHandlerPermission_DoesNotAffectOtherHandlers()
    {
        var pageModelType = typeof(PermissionPage);
        var model = CreateModel(
            pageModelType,
            [new FurionPermissionAttribute("page.read")],
            (pageModelType.GetMethod(nameof(PermissionPage.OnGetRead))!, pageModelType.GetMethod(nameof(PermissionPage.OnGetRead))!.GetCustomAttributes(true)),
            (pageModelType.GetMethod(nameof(PermissionPage.OnGetOpen))!, pageModelType.GetMethod(nameof(PermissionPage.OnGetOpen))!.GetCustomAttributes(true)));

        var exception = (await Assert.That(() => RunProvider(model, pageModelType)).ThrowsExactly<InvalidOperationException>())!;

        await Assert.That(exception.Message).Contains("[FurionPermission]");
    }

    /// <summary>
    /// 验证全部处理器声明同一权限时按整页权限生效
    /// </summary>
    [Test]
    public async Task PageHandlerPermission_AllHandlersShare_PrefixesOnce()
    {
        var pageModelType = typeof(SharedPermissionPage);
        var model = CreateModel(
            pageModelType,
            [],
            (pageModelType.GetMethod(nameof(SharedPermissionPage.OnGetFirst))!, pageModelType.GetMethod(nameof(SharedPermissionPage.OnGetFirst))!.GetCustomAttributes(true)),
            (pageModelType.GetMethod(nameof(SharedPermissionPage.OnGetSecond))!, pageModelType.GetMethod(nameof(SharedPermissionPage.OnGetSecond))!.GetCustomAttributes(true)));

        RunProvider(model, pageModelType);

        var metadata = (await Assert.That(model.EndpointMetadata.OfType<FurionPluginEndpointMetadata>()).HasSingleItem())!;
        await Assert.That(metadata.Permission).IsEqualTo(FurionPluginNamespaces.Prefix("demo", "shared.read"));
        await Assert.That(model.EndpointMetadata.OfType<AuthorizeAttribute>().Any(static attribute => attribute.Policy == FurionDefaults.FurionPolicyName)).IsTrue();
    }

    /// <summary>
    /// 构造测试页面模型
    /// </summary>
    /// <param name="pageType">页面类型</param>
    /// <param name="pageAttributes">页面级特性</param>
    /// <param name="handlers">处理器方法与其特性</param>
    /// <returns>页面应用模型</returns>
    private static PageApplicationModel CreateModel(Type pageType, IReadOnlyList<object> pageAttributes, params (MethodInfo Method, object[] Attributes)[] handlers)
    {
        var descriptor = new PageActionDescriptor
        {
            RelativePath = "/Pages/Test.cshtml",
            ViewEnginePath = "/Pages/Test.cshtml"
        };
        var model = new PageApplicationModel(descriptor, pageType.GetTypeInfo(), pageAttributes);
        foreach (var (method, attributes) in handlers)
        {
            model.HandlerMethods.Add(new PageHandlerModel(method, attributes));
        }

        return model;
    }

    /// <summary>
    /// 在测试页面模型上执行提供器
    /// </summary>
    /// <param name="model">页面应用模型</param>
    /// <param name="pageType">页面类型</param>
    private static void RunProvider(PageApplicationModel model, Type pageType)
    {
        var context = new PageApplicationModelProviderContext(new PageActionDescriptor
        {
            RelativePath = "/Pages/Test.cshtml",
            ViewEnginePath = "/Pages/Test.cshtml"
        }, pageType.GetTypeInfo())
        {
            PageApplicationModel = model
        };
        new FurionPageApplicationModelProvider(new FakePluginProvider()).OnProvidersExecuting(context);
    }

    /// <summary>
    /// 全部处理器匿名的页面
    /// </summary>
    private sealed class AnonymousPage : PageModel
    {
        /// <summary>
        /// 匿名处理器
        /// </summary>
        [AllowAnonymous]
        public void OnGet()
        {
        }
    }

    /// <summary>
    /// 匿名与受保护处理器混用的页面
    /// </summary>
    private sealed class MixedPage : PageModel
    {
        /// <summary>
        /// 匿名处理器
        /// </summary>
        [AllowAnonymous]
        public void OnGetOpen()
        {
        }

        /// <summary>
        /// 受保护处理器
        /// </summary>
        public void OnGetSecure()
        {
        }
    }

    /// <summary>
    /// 页面级权限与处理器级权限冲突的页面
    /// </summary>
    private sealed class PermissionPage : PageModel
    {
        /// <summary>
        /// 带处理器级权限的处理器
        /// </summary>
        [FurionPermission("handler.read")]
        public void OnGetRead()
        {
        }

        /// <summary>
        /// 未声明的处理器
        /// </summary>
        public void OnGetOpen()
        {
        }
    }

    /// <summary>
    /// 全部处理器声明同一权限的页面
    /// </summary>
    private sealed class SharedPermissionPage : PageModel
    {
        /// <summary>
        /// 第一个处理器
        /// </summary>
        [FurionPermission("shared.read")]
        public void OnGetFirst()
        {
        }

        /// <summary>
        /// 第二个处理器
        /// </summary>
        [FurionPermission("shared.read")]
        public void OnGetSecond()
        {
        }
    }

    /// <summary>
    /// 测试用插件归属解析
    /// </summary>
    private sealed class FakePluginProvider : IFurionControllerPluginProvider
    {
        /// <inheritdoc />
        public bool TryGetPluginId(Assembly assembly, out string? pluginId)
        {
            pluginId = "demo";
            return true;
        }
    }
}
