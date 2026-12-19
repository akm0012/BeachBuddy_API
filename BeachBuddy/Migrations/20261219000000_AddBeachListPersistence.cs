using System;
using BeachBuddy.DbContexts;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace BeachBuddy.Migrations;

[DbContext(typeof(BeachBuddyContext))]
[Migration("20261219000000_AddBeachListPersistence")]
public sealed class AddBeachListPersistence : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>("BeachListVersion", "RequestedItems", nullable: true);
        migrationBuilder.AddColumn<Guid>("CompletedByMemberId", "RequestedItems", nullable: true);
        migrationBuilder.AddColumn<DateTimeOffset>("RemovedAt", "RequestedItems", nullable: true);

        migrationBuilder.CreateTable(
            name: "BeachListEvents",
            columns: table => new
            {
                Revision = table.Column<long>(nullable: false),
                Id = table.Column<Guid>(nullable: false),
                Type = table.Column<string>(maxLength: 32, nullable: false),
                ItemId = table.Column<Guid>(nullable: false),
                ItemVersion = table.Column<int>(nullable: false),
                ActorId = table.Column<Guid>(nullable: false),
                IsShared = table.Column<bool>(nullable: false),
                OccurredAt = table.Column<DateTimeOffset>(nullable: false),
                DispatchedAt = table.Column<DateTimeOffset>(nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_BeachListEvents", x => x.Revision);
                table.ForeignKey("FK_BeachListEvents_RequestedItems_ItemId", x => x.ItemId,
                    "RequestedItems", "Id", onDelete: ReferentialAction.Restrict);
            });
        migrationBuilder.CreateIndex("IX_BeachListEvents_Id", "BeachListEvents", "Id", unique: true);
        migrationBuilder.CreateIndex("IX_BeachListEvents_ItemId", "BeachListEvents", "ItemId");

        migrationBuilder.CreateTable(
            name: "BeachListReceipts",
            columns: table => new
            {
                MemberId = table.Column<Guid>(nullable: false),
                Key = table.Column<Guid>(nullable: false),
                CreatedAt = table.Column<DateTimeOffset>(nullable: false),
                OriginalItem = table.Column<string>(nullable: false)
            },
            constraints: table => table.PrimaryKey("PK_BeachListReceipts", x => new { x.MemberId, x.Key }));
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // An older binary would expose removed rows and lose attribution and retry protection.
        if (ActiveProvider == "Microsoft.EntityFrameworkCore.SqlServer")
            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM RequestedItems WHERE BeachListVersion IS NOT NULL)
                    OR EXISTS (SELECT 1 FROM BeachListEvents) OR EXISTS (SELECT 1 FROM BeachListReceipts)
                    THROW 51000, 'V2 Beach List data exists. Preserve the schema and restore a reviewed backup.', 1;
                """);
        migrationBuilder.DropTable("BeachListReceipts");
        migrationBuilder.DropTable("BeachListEvents");
        migrationBuilder.DropColumn("RemovedAt", "RequestedItems");
        migrationBuilder.DropColumn("CompletedByMemberId", "RequestedItems");
        migrationBuilder.DropColumn("BeachListVersion", "RequestedItems");
    }
}
