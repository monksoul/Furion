// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 租户与隔离上下文的测试
/// </summary>
/// <remarks>
/// 租户标识只允许字母、数字、点、横线、下划线。
/// 斜杠、反斜杠、冒号、空格等写法一律拒绝。
/// 切换租户只在当前异步上下文里生效，退出作用域即还原。
/// 并发执行的代码各用各的租户上下文，互不串扰。
/// </remarks>
public sealed class FurionTenantTests
{
    /// <summary>
    /// 验证空与空白标识拒绝
    /// </summary>
    /// <param name="tenantId">非法标识</param>
    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments("   ")]
    public async Task TenantInfo_EmptyTenantId_ThrowsArgumentException(string? tenantId)
    {
        var exception = (await Assert.That(() => new FurionTenantIdentity(tenantId!)).Throws<ArgumentException>())!;

        await Assert.That(exception.ParamName).IsEqualTo("tenantId");
    }

    /// <summary>
    /// 验证非法标识语法拒绝并携带稳定错误码
    /// </summary>
    /// <param name="tenantId">非法标识</param>
    [Test]
    [Arguments("acme/corp")]
    [Arguments("acme\\corp")]
    [Arguments("acme:corp")]
    [Arguments("acme corp")]
    [Arguments("acme\tcorp")]
    [Arguments("acme..corp")]
    [Arguments(".acme")]
    [Arguments("acme.")]
    [Arguments("租户")]
    [Arguments("acme@corp")]
    [Arguments("Acme")]
    [Arguments("acme.Corp")]
    public async Task TenantInfo_IllegalTenantId_ThrowsTenantException(string tenantId)
    {
        var exception = (await Assert.That(() => new FurionTenantIdentity(tenantId)).ThrowsExactly<FurionTenantException>())!;

        await Assert.That(exception.Code).IsEqualTo("tenant.invalid");
        await Assert.That(exception.Message).Contains(tenantId);
    }

    /// <summary>
    /// 验证超长标识拒绝而边界长度可用
    /// </summary>
    [Test]
    public async Task TenantInfo_LengthBoundary_EnforcedAt128()
    {
        var boundary = new string('a', 128);
        await Assert.That(new FurionTenantIdentity(boundary).TenantId).IsEqualTo(boundary);

        await Assert.That((await Assert.That(() => new FurionTenantIdentity(new string('a', 129))).ThrowsExactly<FurionTenantException>())!.Code).IsEqualTo("tenant.invalid");
    }

    /// <summary>
    /// 验证合法标识持有标识与名称
    /// </summary>
    [Test]
    public async Task TenantInfo_LegalTenantId_HoldsValues()
    {
        var tenant = new FurionTenantIdentity("acme.corp-01_a", "示例租户");

        await Assert.That(tenant.TenantId).IsEqualTo("acme.corp-01_a");
        await Assert.That(tenant.Name).IsEqualTo("示例租户");
        await Assert.That(new FurionTenantIdentity("acme").Name).IsNull();
        await Assert.That(new FurionTenantIdentity("acme", null)).IsEqualTo(new FurionTenantIdentity("acme"));
        await Assert.That(new FurionTenantIdentity("acme", "另一个名称")).IsEqualTo(new FurionTenantIdentity("acme", "示例租户"));
        await Assert.That(new FurionTenantIdentity("globex")).IsNotEqualTo(new FurionTenantIdentity("acme"));
    }

    /// <summary>
    /// 验证租户异常构造与内部异常传递
    /// </summary>
    [Test]
    public async Task TenantException_CarriesCodeAndInnerException()
    {
        var inner = new InvalidOperationException("inner");
        var exception = new FurionTenantException("boom", inner);

        await Assert.That(exception.Code).IsEqualTo("tenant.invalid");
        await Assert.That(exception.Message).IsEqualTo("boom");
        await Assert.That(exception.InnerException).IsSameReferenceAs(inner);
        await Assert.That(new FurionTenantException("boom").Code).IsEqualTo("tenant.invalid");
        await Assert.That(new FurionTenantException("boom").InnerException).IsNull();
    }

    /// <summary>
    /// 验证无租户时读取与限定零改写
    /// </summary>
    [Test]
    public async Task Tenant_NoTenant_ReadsNullAndQualifiesIdentity()
    {
        var tenant = new FurionTenant();

        await Assert.That(tenant.Current).IsNull();
        await Assert.That(tenant.TenantId).IsNull();
        await Assert.That(tenant.KeyPrefix).IsNull();
        await Assert.That(tenant.QualifyKey("furion-cache.key")).IsEqualTo("furion-cache.key");
        await Assert.That(tenant.QualifyPath("report/2026.txt")).IsEqualTo("report/2026.txt");
    }

    /// <summary>
    /// 验证有租户时限定入口按最外层租户维改写
    /// </summary>
    [Test]
    public async Task Tenant_WithTenant_QualifiesKeyAndPath()
    {
        var tenant = new FurionTenant();
        using var scope = tenant.Change(new FurionTenantIdentity("acme", "示例"));

        await Assert.That(tenant.TenantId).IsEqualTo("acme");
        await Assert.That(tenant.KeyPrefix).IsEqualTo("acme@");
        await Assert.That(tenant.Current!.TenantId).IsEqualTo("acme");
        await Assert.That(tenant.QualifyKey("furion-settings.theme")).IsEqualTo("acme@furion-settings.theme");
        await Assert.That(tenant.QualifyPath("report/2026.txt")).IsEqualTo("acme/report/2026.txt");
    }

    /// <summary>
    /// 验证路径限定拒绝绝对路径与穿越段
    /// </summary>
    [Test]
    public async Task Tenant_QualifyPath_RejectsTraversal()
    {
        var tenant = new FurionTenant();
        using var scope = tenant.Change(new FurionTenantIdentity("acme"));

        foreach (var path in new[] { "../etc/passwd", "/etc/passwd", "orders/../../secret", "orders/./2026.json", "orders//2026.json", "orders\\2026.json", "C:/data" })
        {
            var exception = (await Assert.That(() => tenant.QualifyPath(path)).ThrowsExactly<ArgumentException>())!;
            await Assert.That(exception.ParamName).IsEqualTo("path");
        }
    }

    /// <summary>
    /// 验证限定入口空值校验
    /// </summary>
    [Test]
    public async Task Tenant_QualifyWithBlankName_Throws()
    {
        var tenant = new FurionTenant();

        await Assert.That((await Assert.That(() => tenant.QualifyKey(" ")).ThrowsExactly<ArgumentException>())!.ParamName).IsEqualTo("key");
        await Assert.That((await Assert.That(() => tenant.QualifyPath(" ")).ThrowsExactly<ArgumentException>())!.ParamName).IsEqualTo("path");
    }

    /// <summary>
    /// 验证切换作用域嵌套与清空语义
    /// </summary>
    [Test]
    public async Task Tenant_Change_NestsAndRestores()
    {
        var tenant = new FurionTenant();
        var acme = new FurionTenantIdentity("acme");

        using (var outer = tenant.Change(acme))
        {
            await Assert.That(tenant.Current).IsSameReferenceAs(acme);
            using (var inner = tenant.Change(new FurionTenantIdentity("globex")))
            {
                await Assert.That(tenant.TenantId).IsEqualTo("globex");
                using (tenant.Change(null))
                {
                    await Assert.That(tenant.Current).IsNull();
                }

                await Assert.That(tenant.TenantId).IsEqualTo("globex");
            }

            await Assert.That(tenant.Current).IsSameReferenceAs(acme);
        }

        await Assert.That(tenant.Current).IsNull();
    }

    /// <summary>
    /// 验证切换作用域释放幂等
    /// </summary>
    [Test]
    public async Task Tenant_ChangeScope_DisposeIsIdempotent()
    {
        var tenant = new FurionTenant();
        var scope = tenant.Change(new FurionTenantIdentity("acme"));

        scope.Dispose();
        scope.Dispose();

        await Assert.That(tenant.Current).IsNull();
    }

    /// <summary>
    /// 验证租户随异步续体向下传播
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Tenant_Change_FlowsThroughAsyncContinuation(CancellationToken cancellationToken)
    {
        var tenant = new FurionTenant();
        using var scope = tenant.Change(new FurionTenantIdentity("acme"));

        await Task.Yield();
        var observed = await Task.Run(() => tenant.TenantId, cancellationToken);

        await Assert.That(observed).IsEqualTo("acme");
    }

    /// <summary>
    /// 验证子作用域切换不向上回写
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Tenant_Change_ChildScopeDoesNotLeakToParent(CancellationToken cancellationToken)
    {
        var tenant = new FurionTenant();
        using var scope = tenant.Change(new FurionTenantIdentity("acme"));

        await Task.Run(async () =>
        {
            using var child = tenant.Change(new FurionTenantIdentity("globex"));
            await Assert.That(tenant.TenantId).IsEqualTo("globex");
        }, cancellationToken);

        await Assert.That(tenant.TenantId).IsEqualTo("acme");
    }

    /// <summary>
    /// 验证并发切换各归各的异步上下文
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Tenant_Change_ConcurrentContexts_AreIsolated(CancellationToken cancellationToken)
    {
        var tenant = new FurionTenant();
        var mismatches = 0;

        var first = Task.Run(async () =>
        {
            using var scope = tenant.Change(new FurionTenantIdentity("acme"));
            for (var index = 0; index < 200; index++)
            {
                await Task.Yield();
                if (tenant.TenantId != "acme")
                {
                    Interlocked.Increment(ref mismatches);
                }
            }
        }, cancellationToken);

        var second = Task.Run(async () =>
        {
            for (var index = 0; index < 200; index++)
            {
                await Task.Yield();
                if (tenant.TenantId is not null)
                {
                    Interlocked.Increment(ref mismatches);
                }
            }
        }, cancellationToken);

        await Task.WhenAll(first, second);

        await Assert.That(mismatches).IsEqualTo(0);
        await Assert.That(tenant.TenantId).IsNull();
    }

    /// <summary>
    /// 验证空上下文读取拒绝
    /// </summary>
    [Test]
    public async Task GetFurionTenant_NullContext_Throws()
    {
        var exception = (await Assert.That(() => FurionTenantExtensions.GetFurionTenant(null!)).ThrowsExactly<ArgumentNullException>())!;

        await Assert.That(exception.ParamName).IsEqualTo("context");
    }

    /// <summary>
    /// 验证无特性时读取为空
    /// </summary>
    [Test]
    public async Task GetFurionTenant_NoFeature_ReturnsNull() => await Assert.That(new DefaultHttpContext().GetFurionTenant()).IsNull();

    /// <summary>
    /// 验证特性就位时读取租户
    /// </summary>
    [Test]
    public async Task GetFurionTenant_Feature_ReturnsTenant()
    {
        var context = new DefaultHttpContext();
        var tenant = new FurionTenantIdentity("acme", "示例");
        context.Features.Set<IFurionTenantFeature>(new FurionTenantFeature(tenant));

        await Assert.That(context.GetFurionTenant()).IsSameReferenceAs(tenant);
    }

    /// <summary>
    /// 验证解析上下文空值校验与载荷
    /// </summary>
    [Test]
    public async Task ResolveContext_ValidatesAndHoldsPayload()
    {
        var context = new DefaultHttpContext();
        using var services = new ServiceCollection().BuildServiceProvider();

        await Assert.That((await Assert.That(() => new FurionTenantResolveContext(null!, services)).ThrowsExactly<ArgumentNullException>())!.ParamName).IsEqualTo("httpContext");
        await Assert.That((await Assert.That(() => new FurionTenantResolveContext(context, null!)).ThrowsExactly<ArgumentNullException>())!.ParamName).IsEqualTo("services");

        var resolveContext = new FurionTenantResolveContext(context, services);
        await Assert.That(resolveContext.HttpContext).IsSameReferenceAs(context);
        await Assert.That(resolveContext.Services).IsSameReferenceAs(services);
    }
}
