using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SaigonBite.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddVoucherSoftDelete : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_VOUCHER_Code",
                table: "VOUCHER");

            migrationBuilder.AddColumn<DateTime>(
                name: "DeletedAt",
                table: "VOUCHER",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsDeleted",
                table: "VOUCHER",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<decimal>(
                name: "VoucherMaxDiscount",
                table: "PRICE_SNAPSHOT",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "VoucherMinSubtotal",
                table: "PRICE_SNAPSHOT",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "VoucherType",
                table: "PRICE_SNAPSHOT",
                type: "varchar(7)",
                unicode: false,
                maxLength: 7,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "VoucherValue",
                table: "PRICE_SNAPSHOT",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_VOUCHER_Code",
                table: "VOUCHER",
                column: "Code",
                unique: true,
                filter: "[IsDeleted] = 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_VOUCHER_Code",
                table: "VOUCHER");

            migrationBuilder.DropColumn(
                name: "DeletedAt",
                table: "VOUCHER");

            migrationBuilder.DropColumn(
                name: "IsDeleted",
                table: "VOUCHER");

            migrationBuilder.DropColumn(
                name: "VoucherMaxDiscount",
                table: "PRICE_SNAPSHOT");

            migrationBuilder.DropColumn(
                name: "VoucherMinSubtotal",
                table: "PRICE_SNAPSHOT");

            migrationBuilder.DropColumn(
                name: "VoucherType",
                table: "PRICE_SNAPSHOT");

            migrationBuilder.DropColumn(
                name: "VoucherValue",
                table: "PRICE_SNAPSHOT");

            migrationBuilder.CreateIndex(
                name: "IX_VOUCHER_Code",
                table: "VOUCHER",
                column: "Code",
                unique: true);
        }
    }
}
