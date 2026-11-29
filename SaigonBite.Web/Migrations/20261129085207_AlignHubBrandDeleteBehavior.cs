using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SaigonBite.Web.Migrations
{
    /// <inheritdoc />
    public partial class AlignHubBrandDeleteBehavior : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_HUB_BRAND_BRAND_BrandId",
                table: "HUB_BRAND");

            migrationBuilder.DropForeignKey(
                name: "FK_HUB_BRAND_HUB_HubId",
                table: "HUB_BRAND");

            migrationBuilder.AddForeignKey(
                name: "FK_HUB_BRAND_BRAND_BrandId",
                table: "HUB_BRAND",
                column: "BrandId",
                principalTable: "BRAND",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_HUB_BRAND_HUB_HubId",
                table: "HUB_BRAND",
                column: "HubId",
                principalTable: "HUB",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_HUB_BRAND_BRAND_BrandId",
                table: "HUB_BRAND");

            migrationBuilder.DropForeignKey(
                name: "FK_HUB_BRAND_HUB_HubId",
                table: "HUB_BRAND");

            migrationBuilder.AddForeignKey(
                name: "FK_HUB_BRAND_BRAND_BrandId",
                table: "HUB_BRAND",
                column: "BrandId",
                principalTable: "BRAND",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_HUB_BRAND_HUB_HubId",
                table: "HUB_BRAND",
                column: "HubId",
                principalTable: "HUB",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
