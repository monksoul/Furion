// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Furion.Identity.Migrations
{
    /// <summary>
    /// 登录审计补充管理动作字段
    /// </summary>
    /// <remarks>
    /// 记录管理写操作的操作者、动作与目标。
    /// </remarks>
    [DbContext(typeof(Data.FurionIdentityDbContext))]
    [Migration("20261207000000_AddAdministrationAuditColumns")]
    public partial class AddAdministrationAuditColumns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Action",
                table: "AuthAudits",
                type: "TEXT",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ActorUserId",
                table: "AuthAudits",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TargetId",
                table: "AuthAudits",
                type: "TEXT",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TargetType",
                table: "AuthAudits",
                type: "TEXT",
                maxLength: 64,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "Action", table: "AuthAudits");
            migrationBuilder.DropColumn(name: "ActorUserId", table: "AuthAudits");
            migrationBuilder.DropColumn(name: "TargetId", table: "AuthAudits");
            migrationBuilder.DropColumn(name: "TargetType", table: "AuthAudits");
        }
    }
}
