// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Sandbox.Controllers;
using Furion.Sandbox.Models;
using Furion.Web.Administration;
using Furion.Web.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;

namespace Furion.Sandbox.Tests;

/// <summary>
/// 访问管理面端点测试
/// </summary>
/// <remarks>
/// 没有提供方插件时读写端点返回 503，状态端点仍返回 200。
/// 有提供方时端点把请求交给提供方，实体不存在时返回 404。
/// </remarks>
public sealed class FurionSandboxAccessControllerTests
{
    /// <summary>
    /// 验证没有提供方时状态端点报告不可用
    /// </summary>
    [Test]
    public async Task Status_WithoutProvider_ReportsUnavailable()
    {
        var controller = CreateController(null);

        var ok = (await Assert.That(controller.Status()).IsTypeOf<OkObjectResult>())!;
        var status = (await Assert.That(ok.Value).IsTypeOf<FurionSandboxAccessStatus>())!;
        await Assert.That(status.Available).IsFalse();
        await Assert.That(status.ProviderPluginId).IsNull();
    }

    /// <summary>
    /// 验证有提供方时状态端点带出提供方插件标识
    /// </summary>
    [Test]
    public async Task Status_WithProvider_ReportsProviderPluginId()
    {
        var controller = CreateController(new StubAccessAdministration());

        var ok = (await Assert.That(controller.Status()).IsTypeOf<OkObjectResult>())!;
        var status = (await Assert.That(ok.Value).IsTypeOf<FurionSandboxAccessStatus>())!;
        await Assert.That(status.Available).IsTrue();
        await Assert.That(status.ProviderPluginId).IsEqualTo("acme-identity");
    }

    /// <summary>
    /// 验证没有提供方时读端点返回 503
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ListUsers_WithoutProvider_Returns503(CancellationToken cancellationToken)
    {
        var controller = CreateController(null);

        var result = (await Assert.That(await controller.ListUsers(cancellationToken)).IsTypeOf<StatusCodeResult>())!;
        await Assert.That(result.StatusCode).IsEqualTo(StatusCodes.Status503ServiceUnavailable);
    }

    /// <summary>
    /// 验证有提供方时用户列表原样返回
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ListUsers_WithProvider_ReturnsRows(CancellationToken cancellationToken)
    {
        var controller = CreateController(new StubAccessAdministration());

        var ok = (await Assert.That(await controller.ListUsers(cancellationToken)).IsTypeOf<OkObjectResult>())!;
        var rows = (await Assert.That(ok.Value).IsTypeOf<FurionUserRow[]>())!;
        var row = (await Assert.That(rows).HasSingleItem())!;
        await Assert.That(row.Id).IsEqualTo("7");
        await Assert.That(row.Username).IsEqualTo("alice");
    }

    /// <summary>
    /// 验证实体不存在时返回 404
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ReadUser_Unknown_Returns404(CancellationToken cancellationToken)
    {
        var controller = CreateController(new StubAccessAdministration());

        await Assert.That(await controller.ReadUser("404", cancellationToken)).IsTypeOf<NotFoundResult>();
    }

    /// <summary>
    /// 验证更新已存在的用户返回 204
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task UpdateUser_Known_Returns204(CancellationToken cancellationToken)
    {
        var provider = new StubAccessAdministration();
        var controller = CreateController(provider);

        await Assert.That(await controller.UpdateUser("7", new FurionUserUpdateRequest("Alice", null, true), cancellationToken)).IsTypeOf<NoContentResult>();
        await Assert.That(provider.UpdatedUserId).IsEqualTo("7");
    }

    /// <summary>
    /// 验证角色权限请求原样交给提供方
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task AssignRolePermissions_PassesPermissionsToProvider(CancellationToken cancellationToken)
    {
        var provider = new StubAccessAdministration();
        var controller = CreateController(provider);

        var result = await controller.AssignRolePermissions("3", new FurionSandboxAccessPermissionsRequest(["acme.sample.view"]), cancellationToken);

        await Assert.That(result).IsTypeOf<NoContentResult>();
        await Assert.That(provider.AssignedPermissions).IsEquivalentTo(["acme.sample.view"], CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证权限目录端点返回大脑目录内容
    /// </summary>
    [Test]
    public async Task ListPermissions_ReturnsCatalogEntries()
    {
        var controller = CreateController(null, new StubCatalog());

        var ok = (await Assert.That(controller.ListPermissions()).IsTypeOf<OkObjectResult>())!;
        var entries = (await Assert.That(ok.Value).IsTypeOf<FurionPermissionDefinition[]>())!;
        var entry = (await Assert.That(entries).HasSingleItem())!;
        await Assert.That(entry.Code).IsEqualTo("acme.sample.view");
    }

    /// <summary>
    /// 验证空白口令与空白角色标识按校验错误拒绝
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task BlankValues_ReturnValidationProblem(CancellationToken cancellationToken)
    {
        var controller = CreateController(new StubAccessAdministration());

        var password = await controller.ResetUserPassword("7", new FurionSandboxAccessPasswordRequest("  "), cancellationToken);
        var roles = await controller.AssignUserRoles("7", new FurionSandboxAccessRoleIdsRequest([" "]), cancellationToken);

        var passwordResult = (await Assert.That(password).IsTypeOf<BadRequestObjectResult>())!;
        var rolesResult = (await Assert.That(roles).IsTypeOf<BadRequestObjectResult>())!;
        await Assert.That(passwordResult.StatusCode).IsEqualTo(StatusCodes.Status400BadRequest);
        await Assert.That(rolesResult.StatusCode).IsEqualTo(StatusCodes.Status400BadRequest);
    }

    /// <summary>
    /// 创建控制器
    /// </summary>
    /// <param name="provider">访问管理面提供方，默认空表示没有提供方</param>
    /// <param name="catalog">权限目录，默认空表示没有目录</param>
    /// <returns>控制器</returns>
    private static AccessController CreateController(IFurionAccessAdministration? provider, IFurionPermissionCatalog? catalog = null)
    {
        var services = new ServiceCollection();
        if (provider is not null)
        {
            _ = services.AddSingleton(provider);
        }

        if (catalog is not null)
        {
            _ = services.AddSingleton(catalog);
        }

        var context = new DefaultHttpContext { RequestServices = services.BuildServiceProvider() };
        return new AccessController(new StubHttpContextAccessor(context));
    }

    /// <summary>
    /// 测试用请求上下文访问器
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    private sealed class StubHttpContextAccessor(HttpContext context) : IHttpContextAccessor
    {
        /// <inheritdoc />
        public HttpContext? HttpContext { get; set; } = context;
    }

    /// <summary>
    /// 测试用权限目录
    /// </summary>
    private sealed class StubCatalog : IFurionPermissionCatalog
    {
        /// <inheritdoc />
        public IReadOnlyList<FurionPermissionDefinition> List() => new[] { new FurionPermissionDefinition("acme.sample.view", "acme", "sample.view", "Sample View", null) };
    }

    /// <summary>
    /// 测试用访问管理面提供方
    /// </summary>
    private sealed class StubAccessAdministration : IFurionAccessAdministration
    {
        /// <summary>
        /// 最近一次更新的用户标识
        /// </summary>
        public string? UpdatedUserId { get; private set; }

        /// <summary>
        /// 最近一次授予的权限码
        /// </summary>
        public IReadOnlyList<string> AssignedPermissions { get; private set; } = [];

        /// <inheritdoc />
        public string ProviderPluginId => "acme-identity";

        /// <inheritdoc />
        public Task<IReadOnlyList<FurionUserRow>> ListUsersAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<FurionUserRow>>(new[] { new FurionUserRow("7", "alice", "Alice", null, true, DateTimeOffset.UnixEpoch, false) });

        /// <inheritdoc />
        public Task<FurionUserRow?> FindUserAsync(string userId, CancellationToken cancellationToken = default) =>
            Task.FromResult(string.Equals(userId, "7", StringComparison.Ordinal)
                ? new FurionUserRow("7", "alice", "Alice", null, true, DateTimeOffset.UnixEpoch, false)
                : null);

        /// <inheritdoc />
        public Task<string> CreateUserAsync(FurionUserCreateRequest request, CancellationToken cancellationToken = default) =>
            Task.FromResult("8");

        /// <inheritdoc />
        public Task<bool> UpdateUserAsync(string userId, FurionUserUpdateRequest request, CancellationToken cancellationToken = default)
        {
            UpdatedUserId = userId;
            return Task.FromResult(string.Equals(userId, "7", StringComparison.Ordinal));
        }

        /// <inheritdoc />
        public Task<bool> DeleteUserAsync(string userId, CancellationToken cancellationToken = default) => Task.FromResult(false);

        /// <inheritdoc />
        public Task<bool> ResetUserPasswordAsync(string userId, string newPassword, CancellationToken cancellationToken = default) => Task.FromResult(false);

        /// <inheritdoc />
        public Task<IReadOnlyList<FurionRoleRow>> ListRolesAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<FurionRoleRow>>(new[] { new FurionRoleRow("3", "operators", null, 1, 1, DateTimeOffset.UnixEpoch, false) });

        /// <inheritdoc />
        public Task<string> CreateRoleAsync(FurionRoleCreateRequest request, CancellationToken cancellationToken = default) =>
            Task.FromResult("4");

        /// <inheritdoc />
        public Task<bool> UpdateRoleAsync(string roleId, FurionRoleUpdateRequest request, CancellationToken cancellationToken = default) => Task.FromResult(false);

        /// <inheritdoc />
        public Task<bool> DeleteRoleAsync(string roleId, CancellationToken cancellationToken = default) => Task.FromResult(false);

        /// <inheritdoc />
        public Task<IReadOnlyList<string>?> GetRolePermissionsAsync(string roleId, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<string>?>(["acme.sample.view"]);

        /// <inheritdoc />
        public Task<bool> SetRolePermissionsAsync(string roleId, IReadOnlyList<string> permissions, CancellationToken cancellationToken = default)
        {
            AssignedPermissions = permissions;
            return Task.FromResult(true);
        }

        /// <inheritdoc />
        public Task<IReadOnlyList<string>?> GetUserRolesAsync(string userId, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<string>?>(["3"]);

        /// <inheritdoc />
        public Task<bool> SetUserRolesAsync(string userId, IReadOnlyList<string> roleIds, CancellationToken cancellationToken = default) => Task.FromResult(true);
    }
}
