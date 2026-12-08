// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Furion.Identity.Migrations
{
    /// <summary>
    /// 刷新令牌补充客户端指纹
    /// </summary>
    /// <remarks>
    /// 宽限期内的跨客户端重提按重放处置。
    /// </remarks>
    [DbContext(typeof(Data.FurionIdentityDbContext))]
    [Migration("20261207000001_AddRefreshTokenClientFingerprint")]
    public partial class AddRefreshTokenClientFingerprint : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ClientFingerprint",
                table: "RefreshTokens",
                type: "TEXT",
                maxLength: 64,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "ClientFingerprint", table: "RefreshTokens");
        }
    }
}
