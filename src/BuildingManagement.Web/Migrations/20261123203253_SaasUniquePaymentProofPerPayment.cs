using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BuildingManagementMvc.Migrations
{
    /// <inheritdoc />
    public partial class SaasUniquePaymentProofPerPayment : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_PaymentProofs_Payment",
                table: "PaymentProofs");

            migrationBuilder.CreateIndex(
                name: "UX_PaymentProofs_Payment",
                table: "PaymentProofs",
                column: "PaymentId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "UX_PaymentProofs_Payment",
                table: "PaymentProofs");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentProofs_Payment",
                table: "PaymentProofs",
                column: "PaymentId");
        }
    }
}
