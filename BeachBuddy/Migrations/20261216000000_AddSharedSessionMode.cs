using BeachBuddy.DbContexts;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace BeachBuddy.Migrations;

[DbContext(typeof(BeachBuddyContext))]
[Migration("20261216000000_AddSharedSessionMode")]
public sealed class AddSharedSessionMode : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // All sessions created before this release were personal.
        migrationBuilder.AddColumn<bool>(
            name: "IsShared", table: "MemberSessions", nullable: false, defaultValue: false);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Never let an older API treat a shared proof as a personal one after rollback.
        migrationBuilder.Sql("UPDATE MemberSessions SET RevokedAt = CURRENT_TIMESTAMP WHERE IsShared = 1 AND RevokedAt IS NULL");
        migrationBuilder.DropColumn(name: "IsShared", table: "MemberSessions");
    }
}
