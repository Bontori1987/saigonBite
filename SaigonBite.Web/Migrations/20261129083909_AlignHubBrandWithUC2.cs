using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SaigonBite.Web.Migrations
{
    /// <inheritdoc />
    public partial class AlignHubBrandWithUC2 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_HUB_BRAND_BRAND_BrandsId",
                table: "HUB_BRAND");

            migrationBuilder.DropForeignKey(
                name: "FK_HUB_BRAND_HUB_HubsId",
                table: "HUB_BRAND");

            migrationBuilder.DropPrimaryKey(
                name: "PK_HUB_BRAND",
                table: "HUB_BRAND");

            migrationBuilder.DropIndex(
                name: "IX_HUB_BRAND_HubsId",
                table: "HUB_BRAND");

            migrationBuilder.RenameColumn(
                name: "HubsId",
                table: "HUB_BRAND",
                newName: "HubId");

            migrationBuilder.RenameColumn(
                name: "BrandsId",
                table: "HUB_BRAND",
                newName: "BrandId");

            migrationBuilder.AddPrimaryKey(
                name: "PK_HUB_BRAND",
                table: "HUB_BRAND",
                columns: new[] { "HubId", "BrandId" });

            migrationBuilder.CreateIndex(
                name: "IX_HUB_BRAND_BrandId",
                table: "HUB_BRAND",
                column: "BrandId");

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

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_HUB_BRAND_BRAND_BrandId",
                table: "HUB_BRAND");

            migrationBuilder.DropForeignKey(
                name: "FK_HUB_BRAND_HUB_HubId",
                table: "HUB_BRAND");

            migrationBuilder.DropPrimaryKey(
                name: "PK_HUB_BRAND",
                table: "HUB_BRAND");

            migrationBuilder.DropIndex(
                name: "IX_HUB_BRAND_BrandId",
                table: "HUB_BRAND");

            migrationBuilder.RenameColumn(
                name: "BrandId",
                table: "HUB_BRAND",
                newName: "BrandsId");

            migrationBuilder.RenameColumn(
                name: "HubId",
                table: "HUB_BRAND",
                newName: "HubsId");

            migrationBuilder.AddPrimaryKey(
                name: "PK_HUB_BRAND",
                table: "HUB_BRAND",
                columns: new[] { "BrandsId", "HubsId" });

            migrationBuilder.CreateIndex(
                name: "IX_HUB_BRAND_HubsId",
                table: "HUB_BRAND",
                column: "HubsId");

            migrationBuilder.AddForeignKey(
                name: "FK_HUB_BRAND_BRAND_BrandsId",
                table: "HUB_BRAND",
                column: "BrandsId",
                principalTable: "BRAND",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_HUB_BRAND_HUB_HubsId",
                table: "HUB_BRAND",
                column: "HubsId",
                principalTable: "HUB",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
