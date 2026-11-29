using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SaigonBite.Web.Migrations
{
    /// <inheritdoc />
    public partial class AddSoftDeleteAudit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "CreatedAt",
                table: "MENU_ITEM",
                type: "datetime2",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.AddColumn<DateTime>(
                name: "DeletedAt",
                table: "MENU_ITEM",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DeletedBy",
                table: "MENU_ITEM",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "DeletedAt",
                table: "BRAND",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DeletedBy",
                table: "BRAND",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CreatedAt",
                table: "MENU_ITEM");

            migrationBuilder.DropColumn(
                name: "DeletedAt",
                table: "MENU_ITEM");

            migrationBuilder.DropColumn(
                name: "DeletedBy",
                table: "MENU_ITEM");

            migrationBuilder.DropColumn(
                name: "DeletedAt",
                table: "BRAND");

            migrationBuilder.DropColumn(
                name: "DeletedBy",
                table: "BRAND");
        }
    }
}
