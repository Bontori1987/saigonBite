using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SaigonBite.Data.Migrations
{
    /// <summary>
    /// Brings the schema in line with M1's data layer (NFR6a, A-06, FR44):
    /// money is decimal(18,2); the snapshot stores the hub load as two integers instead of a percentage;
    /// ORDERS gets IsCashCollected; three snapshot columns take M1's names.
    /// Existing rows are kept: columns are renamed, not dropped, and the two new integers are back-filled.
    /// </summary>
    public partial class AlignWithM1Schema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // SQL Server will not alter a column that a CHECK constraint reads, so drop those two and put them back at the end.
            migrationBuilder.DropCheckConstraint(name: "CK_MENU_ITEM_Price", table: "MENU_ITEM");
            migrationBuilder.DropCheckConstraint(name: "CK_VOUCHER_Percent", table: "VOUCHER");

            // ---- money: bigint -> decimal(18,2) (NFR6a)
            migrationBuilder.AlterColumn<decimal>(name: "Price", table: "MENU_ITEM", type: "decimal(18,2)", precision: 18, scale: 2, nullable: false,
                oldClrType: typeof(long), oldType: "bigint");
            migrationBuilder.AlterColumn<decimal>(name: "UnitPrice", table: "ORDER_LINE", type: "decimal(18,2)", precision: 18, scale: 2, nullable: false,
                oldClrType: typeof(long), oldType: "bigint");
            migrationBuilder.AlterColumn<decimal>(name: "Amount", table: "PAYMENT", type: "decimal(18,2)", precision: 18, scale: 2, nullable: false,
                oldClrType: typeof(long), oldType: "bigint");
            migrationBuilder.AlterColumn<decimal>(name: "MinSubtotal", table: "VOUCHER", type: "decimal(18,2)", precision: 18, scale: 2, nullable: false,
                oldClrType: typeof(long), oldType: "bigint");
            migrationBuilder.AlterColumn<decimal>(name: "MaxDiscount", table: "VOUCHER", type: "decimal(18,2)", precision: 18, scale: 2, nullable: true,
                oldClrType: typeof(long), oldType: "bigint", oldNullable: true);

            // ---- Total -> RoundedTotal on ORDERS and PRICE_SNAPSHOT (rename keeps the data)
            migrationBuilder.RenameColumn(name: "Total", table: "ORDERS", newName: "RoundedTotal");
            migrationBuilder.AlterColumn<decimal>(name: "RoundedTotal", table: "ORDERS", type: "decimal(18,2)", precision: 18, scale: 2, nullable: false,
                oldClrType: typeof(long), oldType: "bigint");
            migrationBuilder.RenameColumn(name: "Total", table: "PRICE_SNAPSHOT", newName: "RoundedTotal");
            migrationBuilder.AlterColumn<decimal>(name: "RoundedTotal", table: "PRICE_SNAPSHOT", type: "decimal(18,2)", precision: 18, scale: 2, nullable: false,
                oldClrType: typeof(long), oldType: "bigint");

            // ---- M1's names for two snapshot columns
            migrationBuilder.RenameColumn(name: "RushHourSurcharge", table: "PRICE_SNAPSHOT", newName: "RushSurcharge");
            migrationBuilder.RenameColumn(name: "HeavyRain", table: "PRICE_SNAPSHOT", newName: "IsHeavyRain");

            // ---- FR44: the BR14 cash guard reads this flag
            migrationBuilder.AddColumn<bool>(name: "IsCashCollected", table: "ORDERS", type: "bit", nullable: false, defaultValue: false);
            // The Sql() calls in this migration run inside EXEC so they also work in the idempotent script (db/SaigonBite_schema.sql),
            // where SQL Server would otherwise reject the new column names while compiling the whole batch.
            migrationBuilder.Sql("EXEC(N'UPDATE ORDERS SET IsCashCollected = 1 WHERE PaymentMethod = ''COD'' AND Status = ''Delivered'';');");

            // ---- A-06: hub load as two integers
            migrationBuilder.AddColumn<int>(name: "ActiveOrdersAtHub", table: "PRICE_SNAPSHOT", type: "int", nullable: false, defaultValue: 0);
            migrationBuilder.AddColumn<int>(name: "HubCapacity", table: "PRICE_SNAPSHOT", type: "int", nullable: false, defaultValue: 0);
            // Old rows only stored a percentage. The capacity at placement is not known, so the hub's current capacity is used and
            // the order count is rebuilt from the percentage. The count is then nudged by at most a few orders so that the Quiet rule
            // (active x 100 < 30 x capacity, A-06) gives the same answer the order was really priced with (BR17).
            // For rows written by the real system this adjustment changes nothing; it only fixes inconsistent demo data.
            migrationBuilder.Sql(@"EXEC(N'
UPDATE s SET
    s.HubCapacity = h.KitchenCapacity,
    s.ActiveOrdersAtHub = CASE
        WHEN s.QuietDiscount > 0 AND x.a >= x.t THEN x.t - 1
        WHEN s.QuietDiscount = 0 AND x.a < x.t THEN x.t
        ELSE x.a END
FROM PRICE_SNAPSHOT s
JOIN ORDERS o ON o.Id = s.OrderId
JOIN HUB h ON h.Id = o.HubId
CROSS APPLY (SELECT CAST(ROUND(s.HubLoadPercent * h.KitchenCapacity / 100.0, 0) AS int) AS a,
                    (30 * h.KitchenCapacity + 99) / 100 AS t) x;');");
            migrationBuilder.DropColumn(name: "HubLoadPercent", table: "PRICE_SNAPSHOT");
            migrationBuilder.AddCheckConstraint(name: "CK_PRICE_SNAPSHOT_Capacity", table: "PRICE_SNAPSHOT", sql: "[HubCapacity] BETWEEN 1 AND 200");

            migrationBuilder.AddCheckConstraint(name: "CK_MENU_ITEM_Price", table: "MENU_ITEM", sql: "[Price] > 0");
            migrationBuilder.AddCheckConstraint(name: "CK_VOUCHER_Percent", table: "VOUCHER",
                sql: "[Type] <> 'Percent' OR ([Value] BETWEEN 1 AND 100 AND [MaxDiscount] IS NOT NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(name: "CK_MENU_ITEM_Price", table: "MENU_ITEM");
            migrationBuilder.DropCheckConstraint(name: "CK_VOUCHER_Percent", table: "VOUCHER");
            migrationBuilder.DropCheckConstraint(name: "CK_PRICE_SNAPSHOT_Capacity", table: "PRICE_SNAPSHOT");
            migrationBuilder.AddColumn<decimal>(name: "HubLoadPercent", table: "PRICE_SNAPSHOT", type: "decimal(5,2)", precision: 5, scale: 2, nullable: false, defaultValue: 0m);
            migrationBuilder.Sql("EXEC(N'UPDATE PRICE_SNAPSHOT SET HubLoadPercent = CASE WHEN HubCapacity > 0 THEN ActiveOrdersAtHub * 100.0 / HubCapacity ELSE 0 END;');");
            migrationBuilder.DropColumn(name: "ActiveOrdersAtHub", table: "PRICE_SNAPSHOT");
            migrationBuilder.DropColumn(name: "HubCapacity", table: "PRICE_SNAPSHOT");
            migrationBuilder.DropColumn(name: "IsCashCollected", table: "ORDERS");

            migrationBuilder.RenameColumn(name: "IsHeavyRain", table: "PRICE_SNAPSHOT", newName: "HeavyRain");
            migrationBuilder.RenameColumn(name: "RushSurcharge", table: "PRICE_SNAPSHOT", newName: "RushHourSurcharge");

            migrationBuilder.AlterColumn<long>(name: "RoundedTotal", table: "PRICE_SNAPSHOT", type: "bigint", nullable: false,
                oldClrType: typeof(decimal), oldType: "decimal(18,2)", oldPrecision: 18, oldScale: 2);
            migrationBuilder.RenameColumn(name: "RoundedTotal", table: "PRICE_SNAPSHOT", newName: "Total");
            migrationBuilder.AlterColumn<long>(name: "RoundedTotal", table: "ORDERS", type: "bigint", nullable: false,
                oldClrType: typeof(decimal), oldType: "decimal(18,2)", oldPrecision: 18, oldScale: 2);
            migrationBuilder.RenameColumn(name: "RoundedTotal", table: "ORDERS", newName: "Total");

            migrationBuilder.AlterColumn<long>(name: "MaxDiscount", table: "VOUCHER", type: "bigint", nullable: true,
                oldClrType: typeof(decimal), oldType: "decimal(18,2)", oldPrecision: 18, oldScale: 2, oldNullable: true);
            migrationBuilder.AlterColumn<long>(name: "MinSubtotal", table: "VOUCHER", type: "bigint", nullable: false,
                oldClrType: typeof(decimal), oldType: "decimal(18,2)", oldPrecision: 18, oldScale: 2);
            migrationBuilder.AlterColumn<long>(name: "Amount", table: "PAYMENT", type: "bigint", nullable: false,
                oldClrType: typeof(decimal), oldType: "decimal(18,2)", oldPrecision: 18, oldScale: 2);
            migrationBuilder.AlterColumn<long>(name: "UnitPrice", table: "ORDER_LINE", type: "bigint", nullable: false,
                oldClrType: typeof(decimal), oldType: "decimal(18,2)", oldPrecision: 18, oldScale: 2);
            migrationBuilder.AlterColumn<long>(name: "Price", table: "MENU_ITEM", type: "bigint", nullable: false,
                oldClrType: typeof(decimal), oldType: "decimal(18,2)", oldPrecision: 18, oldScale: 2);

            migrationBuilder.AddCheckConstraint(name: "CK_MENU_ITEM_Price", table: "MENU_ITEM", sql: "[Price] > 0");
            migrationBuilder.AddCheckConstraint(name: "CK_VOUCHER_Percent", table: "VOUCHER",
                sql: "[Type] <> 'Percent' OR ([Value] BETWEEN 1 AND 100 AND [MaxDiscount] IS NOT NULL)");
        }
    }
}
