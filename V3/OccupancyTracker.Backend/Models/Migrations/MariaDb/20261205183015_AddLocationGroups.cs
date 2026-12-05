using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace OccupancyTracker.Backend.Models.Migrations.MariaDb
{
    /// <inheritdoc />
    public partial class AddLocationGroups : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "LocationGroupId",
                table: "Locations",
                type: "char(36)",
                nullable: true,
                collation: "ascii_general_ci");

            migrationBuilder.CreateTable(
                name: "LocationGroups",
                columns: table => new
                {
                    LocationGroupId = table.Column<Guid>(type: "char(36)", nullable: false, collation: "ascii_general_ci"),
                    OrganizationId = table.Column<long>(type: "bigint", nullable: false),
                    Name = table.Column<string>(type: "varchar(256)", maxLength: 256, nullable: false)
                        .Annotation("MySql:CharSet", "utf8mb4"),
                    ParentId = table.Column<Guid>(type: "char(36)", nullable: true, collation: "ascii_general_ci")
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LocationGroups", x => x.LocationGroupId);
                    table.UniqueConstraint("AK_LocationGroups_LocationGroupId_OrganizationId", x => new { x.LocationGroupId, x.OrganizationId });
                    table.ForeignKey(
                        name: "FK_LocationGroups_LocationGroups_ParentId_OrganizationId",
                        columns: x => new { x.ParentId, x.OrganizationId },
                        principalTable: "LocationGroups",
                        principalColumns: new[] { "LocationGroupId", "OrganizationId" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LocationGroups_Organizations_OrganizationId",
                        column: x => x.OrganizationId,
                        principalTable: "Organizations",
                        principalColumn: "OrganizationId",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySql:CharSet", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_Locations_LocationGroupId_OrganizationId",
                table: "Locations",
                columns: new[] { "LocationGroupId", "OrganizationId" });

            migrationBuilder.CreateIndex(
                name: "IX_LocationGroups_OrganizationId",
                table: "LocationGroups",
                column: "OrganizationId");

            migrationBuilder.CreateIndex(
                name: "IX_LocationGroups_ParentId_OrganizationId",
                table: "LocationGroups",
                columns: new[] { "ParentId", "OrganizationId" });

            migrationBuilder.AddForeignKey(
                name: "FK_Locations_LocationGroups_LocationGroupId_OrganizationId",
                table: "Locations",
                columns: new[] { "LocationGroupId", "OrganizationId" },
                principalTable: "LocationGroups",
                principalColumns: new[] { "LocationGroupId", "OrganizationId" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Locations_LocationGroups_LocationGroupId_OrganizationId",
                table: "Locations");

            migrationBuilder.DropTable(
                name: "LocationGroups");

            migrationBuilder.DropIndex(
                name: "IX_Locations_LocationGroupId_OrganizationId",
                table: "Locations");

            migrationBuilder.DropColumn(
                name: "LocationGroupId",
                table: "Locations");
        }
    }
}
