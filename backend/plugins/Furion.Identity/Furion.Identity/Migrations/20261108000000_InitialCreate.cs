// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Furion.Identity.Migrations
{
    /// <summary>
    /// 身份域初始表结构
    /// </summary>
    /// <remarks>
    /// 旧库需要删除后重建。
    /// </remarks>
    public partial class InitialCreate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                            name: "RolePermissions",
                            columns: table => new
                            {
                                RoleId = table.Column<int>(type: "INTEGER", nullable: false),
                                Permission = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false)
                            },
                            constraints: table =>
                            {
                                table.PrimaryKey("PK_RolePermissions", x => new { x.RoleId, x.Permission });
                            });

            migrationBuilder.CreateTable(
                name: "Roles",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    Description = table.Column<string>(type: "TEXT", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Roles", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "UserRoles",
                columns: table => new
                {
                    UserId = table.Column<int>(type: "INTEGER", nullable: false),
                    RoleId = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserRoles", x => new { x.UserId, x.RoleId });
                });

            migrationBuilder.CreateTable(
                name: "Users",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Username = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    NormalizedUsername = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false, defaultValue: ""),
                    DisplayName = table.Column<string>(type: "TEXT", nullable: false),
                    Email = table.Column<string>(type: "TEXT", nullable: true),
                    PasswordHash = table.Column<string>(type: "TEXT", nullable: false),
                    IsEnabled = table.Column<bool>(type: "INTEGER", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Users", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Roles_Name",
                table: "Roles",
                column: "Name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Users_Username",
                table: "Users",
                column: "Username",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Users_NormalizedUsername",
                table: "Users",
                column: "NormalizedUsername",
                unique: true);

            migrationBuilder.AddColumn<int>(
                            name: "TokenVersion",
                            table: "Users",
                            type: "INTEGER",
                            nullable: false,
                            defaultValue: 0);

            migrationBuilder.AddColumn<bool>(
                            name: "MustChangePassword",
                            table: "Users",
                            type: "INTEGER",
                            nullable: false,
                            defaultValue: false);

            migrationBuilder.AddColumn<string>(
                            name: "TenantId",
                            table: "Users",
                            type: "TEXT",
                            maxLength: 128,
                            nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TenantId",
                table: "UserRoles",
                type: "TEXT",
                maxLength: 128,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "UserLogins",
                columns: table => new
                {
                    UserId = table.Column<int>(type: "INTEGER", nullable: false),
                    ProviderId = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                    ExternalKey = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false),
                    TenantId = table.Column<string>(type: "TEXT", maxLength: 128, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserLogins", x => new { x.ProviderId, x.ExternalKey });
                });

            migrationBuilder.CreateTable(
                            name: "RefreshTokens",
                            columns: table => new
                            {
                                Id = table.Column<int>(type: "INTEGER", nullable: false)
                                    .Annotation("Sqlite:Autoincrement", true),
                                UserId = table.Column<int>(type: "INTEGER", nullable: false),
                                TokenHash = table.Column<string>(type: "TEXT", maxLength: 128, nullable: false),
                                TenantId = table.Column<string>(type: "TEXT", maxLength: 128, nullable: true),
                                ExpiresAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                                RevokedAt = table.Column<DateTime>(type: "TEXT", nullable: true)
                            },
                            constraints: table =>
                            {
                                table.PrimaryKey("PK_RefreshTokens", x => x.Id);
                            });

            migrationBuilder.CreateIndex(
                name: "IX_RefreshTokens_TokenHash",
                table: "RefreshTokens",
                column: "TokenHash",
                unique: true);

            migrationBuilder.CreateTable(
                            name: "AuthAudits",
                            columns: table => new
                            {
                                Id = table.Column<int>(type: "INTEGER", nullable: false)
                                    .Annotation("Sqlite:Autoincrement", true),
                                TimestampUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                                ProviderId = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                                Username = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                                UserId = table.Column<int>(type: "INTEGER", nullable: true),
                                TenantId = table.Column<string>(type: "TEXT", maxLength: 128, nullable: true),
                                Outcome = table.Column<int>(type: "INTEGER", nullable: false),
                                ClientAddress = table.Column<string>(type: "TEXT", maxLength: 64, nullable: true)
                            },
                            constraints: table =>
                            {
                                table.PrimaryKey("PK_AuthAudits", x => x.Id);
                            });

            migrationBuilder.CreateIndex(
                name: "IX_AuthAudits_TimestampUtc",
                table: "AuthAudits",
                column: "TimestampUtc");

            migrationBuilder.DropPrimaryKey(
                            name: "PK_UserLogins",
                            table: "UserLogins");

            migrationBuilder.Sql("UPDATE \"UserLogins\" SET \"TenantId\" = '' WHERE \"TenantId\" IS NULL;");

            migrationBuilder.AlterColumn<string>(
                name: "TenantId",
                table: "UserLogins",
                type: "TEXT",
                maxLength: 128,
                nullable: false,
                defaultValue: "",
                oldClrType: typeof(string),
                oldType: "TEXT",
                oldMaxLength: 128,
                oldNullable: true);

            migrationBuilder.AddPrimaryKey(
                name: "PK_UserLogins",
                table: "UserLogins",
                columns: new[] { "ProviderId", "ExternalKey", "TenantId" });

            migrationBuilder.AddColumn<DateTime?>(
                            name: "ReuseReportedAt",
                            table: "RefreshTokens",
                            type: "TEXT",
                            nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_RefreshTokens_UserId",
                table: "RefreshTokens",
                column: "UserId");

            migrationBuilder.Sql(
                            "CREATE TABLE \"UserRoles_new\" (" +
                            "\"UserId\" INTEGER NOT NULL, " +
                            "\"RoleId\" INTEGER NOT NULL, " +
                            "\"TenantId\" TEXT NOT NULL DEFAULT '', " +
                            "CONSTRAINT \"PK_UserRoles\" PRIMARY KEY (\"UserId\", \"RoleId\", \"TenantId\"));");
            migrationBuilder.Sql(
                "INSERT INTO \"UserRoles_new\" (\"UserId\", \"RoleId\", \"TenantId\") " +
                "SELECT \"UserId\", \"RoleId\", COALESCE(\"TenantId\", '') FROM \"UserRoles\";");
            migrationBuilder.Sql("DROP TABLE \"UserRoles\";");
            migrationBuilder.Sql("ALTER TABLE \"UserRoles_new\" RENAME TO \"UserRoles\";");

            migrationBuilder.AddColumn<DateTime>(
                            name: "AbsoluteExpiresAt",
                            table: "RefreshTokens",
                            type: "TEXT",
                            nullable: false,
                            defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));
            migrationBuilder.Sql("UPDATE \"RefreshTokens\" SET \"AbsoluteExpiresAt\" = \"ExpiresAt\";");

            migrationBuilder.AddColumn<int>(
                        name: "AccessFailedCount",
                        table: "Users",
                        type: "INTEGER",
                        nullable: false,
                        defaultValue: 0);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "LockoutEnd",
                table: "Users",
                type: "TEXT",
                nullable: true);

        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "AuthAudits");
            migrationBuilder.DropTable(name: "RefreshTokens");
            migrationBuilder.DropTable(name: "UserLogins");
            migrationBuilder.DropTable(name: "UserRoles");
            migrationBuilder.DropTable(name: "RolePermissions");
            migrationBuilder.DropTable(name: "Users");
            migrationBuilder.DropTable(name: "Roles");
        }
    }
}
