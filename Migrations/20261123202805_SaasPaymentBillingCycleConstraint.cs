using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BuildingManagementMvc.Migrations
{
    /// <inheritdoc />
    public partial class SaasPaymentBillingCycleConstraint : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_ManualPayments_Amount",
                table: "ManualPayments");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ManualPayments_Amount",
                table: "ManualPayments",
                sql: "[Amount] > 0 AND LEN([CurrencyCode]) = 3 AND [RequestedBillingCycle] IN (1,2) AND (([Status] IN (0,3) AND [ReviewedAtUtc] IS NULL AND [ReviewedByAccountId] IS NULL) OR ([Status] IN (1,2,4) AND [ReviewedAtUtc] IS NOT NULL AND [ReviewedByAccountId] IS NOT NULL))");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_ManualPayments_Amount",
                table: "ManualPayments");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ManualPayments_Amount",
                table: "ManualPayments",
                sql: "[Amount] > 0 AND LEN([CurrencyCode]) = 3 AND (([Status] IN (0,3) AND [ReviewedAtUtc] IS NULL AND [ReviewedByAccountId] IS NULL) OR ([Status] IN (1,2,4) AND [ReviewedAtUtc] IS NOT NULL AND [ReviewedByAccountId] IS NOT NULL))");
        }
    }
}
