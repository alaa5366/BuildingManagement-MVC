using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BuildingManagementMvc.Migrations
{
    /// <inheritdoc />
    public partial class SaasQuarterlySemiAnnualBilling : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_SubscriptionPlans_Pricing",
                table: "SubscriptionPlans");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ManualPayments_Amount",
                table: "ManualPayments");

            migrationBuilder.AddColumn<decimal>(
                name: "QuarterlyPrice",
                table: "SubscriptionPlans",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<decimal>(
                name: "SemiAnnualPrice",
                table: "SubscriptionPlans",
                type: "decimal(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddCheckConstraint(
                name: "CK_SubscriptionPlans_Pricing",
                table: "SubscriptionPlans",
                sql: "[MonthlyPrice] >= 0 AND [QuarterlyPrice] >= 0 AND [SemiAnnualPrice] >= 0 AND [AnnualPrice] >= 0 AND LEN([CurrencyCode]) = 3 AND ([MaxBuildings] IS NULL OR [MaxBuildings] > 0) AND ([MaxUsers] IS NULL OR [MaxUsers] > 0)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ManualPayments_Amount",
                table: "ManualPayments",
                sql: "[Amount] > 0 AND LEN([CurrencyCode]) = 3 AND [RequestedBillingCycle] IN (1,2,3,4) AND (([Status] IN (0,3) AND [ReviewedAtUtc] IS NULL AND [ReviewedByAccountId] IS NULL) OR ([Status] IN (1,2,4) AND [ReviewedAtUtc] IS NOT NULL AND [ReviewedByAccountId] IS NOT NULL))");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_SubscriptionPlans_Pricing",
                table: "SubscriptionPlans");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ManualPayments_Amount",
                table: "ManualPayments");

            migrationBuilder.DropColumn(
                name: "QuarterlyPrice",
                table: "SubscriptionPlans");

            migrationBuilder.DropColumn(
                name: "SemiAnnualPrice",
                table: "SubscriptionPlans");

            migrationBuilder.AddCheckConstraint(
                name: "CK_SubscriptionPlans_Pricing",
                table: "SubscriptionPlans",
                sql: "[MonthlyPrice] >= 0 AND [AnnualPrice] >= 0 AND LEN([CurrencyCode]) = 3 AND ([MaxBuildings] IS NULL OR [MaxBuildings] > 0) AND ([MaxUsers] IS NULL OR [MaxUsers] > 0)");

            migrationBuilder.AddCheckConstraint(
                name: "CK_ManualPayments_Amount",
                table: "ManualPayments",
                sql: "[Amount] > 0 AND LEN([CurrencyCode]) = 3 AND [RequestedBillingCycle] IN (1,2) AND (([Status] IN (0,3) AND [ReviewedAtUtc] IS NULL AND [ReviewedByAccountId] IS NULL) OR ([Status] IN (1,2,4) AND [ReviewedAtUtc] IS NOT NULL AND [ReviewedByAccountId] IS NOT NULL))");
        }
    }
}
