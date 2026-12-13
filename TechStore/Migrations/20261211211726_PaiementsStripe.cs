using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TechStore.Migrations
{
    /// <inheritdoc />
    public partial class PaiementsStripe : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "StripePaymentIntentId",
                table: "Paiements",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "StripeSessionId",
                table: "Paiements",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "TransactionsPaiement",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PaiementId = table.Column<int>(type: "int", nullable: false),
                    Type = table.Column<int>(type: "int", nullable: false),
                    Montant = table.Column<decimal>(type: "decimal(12,2)", precision: 12, scale: 2, nullable: false),
                    Devise = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false),
                    ReferenceStripe = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    EvenementStripeId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    Detail = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Origine = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Date = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TransactionsPaiement", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TransactionsPaiement_Paiements_PaiementId",
                        column: x => x.PaiementId,
                        principalTable: "Paiements",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Paiements_StripeSessionId",
                table: "Paiements",
                column: "StripeSessionId",
                unique: true,
                filter: "[StripeSessionId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_TransactionsPaiement_Date",
                table: "TransactionsPaiement",
                column: "Date");

            migrationBuilder.CreateIndex(
                name: "IX_TransactionsPaiement_EvenementStripeId",
                table: "TransactionsPaiement",
                column: "EvenementStripeId",
                unique: true,
                filter: "[EvenementStripeId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_TransactionsPaiement_PaiementId",
                table: "TransactionsPaiement",
                column: "PaiementId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TransactionsPaiement");

            migrationBuilder.DropIndex(
                name: "IX_Paiements_StripeSessionId",
                table: "Paiements");

            migrationBuilder.DropColumn(
                name: "StripePaymentIntentId",
                table: "Paiements");

            migrationBuilder.DropColumn(
                name: "StripeSessionId",
                table: "Paiements");
        }
    }
}
