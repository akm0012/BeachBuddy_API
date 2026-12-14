using System;
using BeachBuddy.DbContexts;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace BeachBuddy.Migrations;

// Additive only. Do not regenerate the legacy personal seeds or inventory in this migration.
[DbContext(typeof(BeachBuddyContext))]
[Migration("20261214000000_AddPersonalSessions")]
public sealed class AddPersonalSessions : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "MemberIdentities",
            columns: table => new
            {
                MemberId = table.Column<Guid>(nullable: false),
                SubjectHash = table.Column<string>(maxLength: 64, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MemberIdentities", x => x.MemberId);
                table.ForeignKey("FK_MemberIdentities_Users_MemberId", x => x.MemberId, "Users", "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "MemberSessions",
            columns: table => new
            {
                Id = table.Column<Guid>(nullable: false),
                MemberId = table.Column<Guid>(nullable: false),
                AuthenticatedAt = table.Column<long>(nullable: false),
                ProofHash = table.Column<string>(maxLength: 64, nullable: false),
                StartedAt = table.Column<DateTimeOffset>(nullable: false),
                RevokedAt = table.Column<DateTimeOffset>(nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MemberSessions", x => x.Id);
                table.ForeignKey("FK_MemberSessions_MemberIdentities_MemberId", x => x.MemberId, "MemberIdentities",
                    "MemberId", onDelete: ReferentialAction.Cascade);
            });
        migrationBuilder.CreateIndex("IX_MemberIdentities_SubjectHash", "MemberIdentities", "SubjectHash", unique: true);
        migrationBuilder.CreateIndex("IX_MemberSessions_MemberId_AuthenticatedAt", "MemberSessions",
            new[] { "MemberId", "AuthenticatedAt" }, unique: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable("MemberSessions");
        migrationBuilder.DropTable("MemberIdentities");
    }
}
