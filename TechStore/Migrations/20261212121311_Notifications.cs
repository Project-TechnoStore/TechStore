using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TechStore.Migrations
{
    /// <inheritdoc />
    public partial class Notifications : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "DatePublication",
                table: "Produits",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "NiveauAlerteStock",
                table: "Produits",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<bool>(
                name: "NotifAlertes",
                table: "AspNetUsers",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "NotifNouveautes",
                table: "AspNetUsers",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "NotifPromotions",
                table: "AspNetUsers",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "AbonnesNewsletter",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Email = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    Jeton = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Confirme = table.Column<bool>(type: "bit", nullable: false),
                    DateInscription = table.Column<DateTime>(type: "datetime2", nullable: false),
                    DateConfirmation = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DernierEnvoi = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AbonnesNewsletter", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "AlertesProduit",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UtilisateurId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    ProduitId = table.Column<int>(type: "int", nullable: false),
                    Type = table.Column<int>(type: "int", nullable: false),
                    PrixReference = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                    Date = table.Column<DateTime>(type: "datetime2", nullable: false),
                    DateDeclenchement = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AlertesProduit", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AlertesProduit_AspNetUsers_UtilisateurId",
                        column: x => x.UtilisateurId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_AlertesProduit_Produits_ProduitId",
                        column: x => x.ProduitId,
                        principalTable: "Produits",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "Notifications",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UtilisateurId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                    Categorie = table.Column<int>(type: "int", nullable: false),
                    Titre = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    Message = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: false),
                    Lien = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: true),
                    Icone = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                    Date = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Lue = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Notifications", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Notifications_AspNetUsers_UtilisateurId",
                        column: x => x.UtilisateurId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Produits_DatePublication",
                table: "Produits",
                column: "DatePublication");

            migrationBuilder.CreateIndex(
                name: "IX_AbonnesNewsletter_Email",
                table: "AbonnesNewsletter",
                column: "Email",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AbonnesNewsletter_Jeton",
                table: "AbonnesNewsletter",
                column: "Jeton",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AlertesProduit_DateDeclenchement_Type",
                table: "AlertesProduit",
                columns: new[] { "DateDeclenchement", "Type" });

            migrationBuilder.CreateIndex(
                name: "IX_AlertesProduit_ProduitId",
                table: "AlertesProduit",
                column: "ProduitId");

            migrationBuilder.CreateIndex(
                name: "IX_AlertesProduit_UtilisateurId_ProduitId_Type",
                table: "AlertesProduit",
                columns: new[] { "UtilisateurId", "ProduitId", "Type" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Notifications_UtilisateurId_Lue_Date",
                table: "Notifications",
                columns: new[] { "UtilisateurId", "Lue", "Date" });
                    // Produits déjà en ligne : publiés à leur date de création. Niveaux d'alerte de stock actuels :
            // seuls les franchissements de seuil postérieurs à la migration seront signalés.
            migrationBuilder.Sql("UPDATE Produits SET DatePublication = DateCreation WHERE Actif = 1;");
            migrationBuilder.Sql("UPDATE Produits SET NiveauAlerteStock = CASE WHEN Stock = 0 THEN 2 WHEN Stock <= SeuilAlerte THEN 1 ELSE 0 END;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AbonnesNewsletter");

            migrationBuilder.DropTable(
                name: "AlertesProduit");

            migrationBuilder.DropTable(
                name: "Notifications");

            migrationBuilder.DropIndex(
                name: "IX_Produits_DatePublication",
                table: "Produits");

            migrationBuilder.DropColumn(
                name: "DatePublication",
                table: "Produits");

            migrationBuilder.DropColumn(
                name: "NiveauAlerteStock",
                table: "Produits");

            migrationBuilder.DropColumn(
                name: "NotifAlertes",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "NotifNouveautes",
                table: "AspNetUsers");

            migrationBuilder.DropColumn(
                name: "NotifPromotions",
                table: "AspNetUsers");
        }
    }
}
