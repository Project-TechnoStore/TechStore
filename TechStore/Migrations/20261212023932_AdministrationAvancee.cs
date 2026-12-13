using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TechStore.Migrations
{
    /// <inheritdoc />
    public partial class AdministrationAvancee : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "PrixPromo",
                table: "Produits",
                type: "decimal(12,2)",
                precision: 12,
                scale: 2,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "PromoDebut",
                table: "Produits",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "PromoFin",
                table: "Produits",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "SeuilAlerte",
                table: "Produits",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "CodePromo",
                table: "Paniers",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CodePromo",
                table: "Commandes",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "DateExpedition",
                table: "Commandes",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "NumeroSuivi",
                table: "Commandes",
                type: "nvarchar(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "Remise",
                table: "Commandes",
                type: "decimal(12,2)",
                precision: 12,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "Transporteur",
                table: "Commandes",
                type: "nvarchar(60)",
                maxLength: 60,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ImageUrl",
                table: "Categories",
                type: "nvarchar(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Ordre",
                table: "Categories",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "CodesPromo",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Code = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    Type = table.Column<int>(type: "int", nullable: false),
                    Valeur = table.Column<decimal>(type: "decimal(12,2)", precision: 12, scale: 2, nullable: false),
                    MontantMinimum = table.Column<decimal>(type: "decimal(12,2)", precision: 12, scale: 2, nullable: false),
                    DateDebut = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DateFin = table.Column<DateTime>(type: "datetime2", nullable: true),
                    UtilisationsMax = table.Column<int>(type: "int", nullable: true),
                    Utilisations = table.Column<int>(type: "int", nullable: false),
                    Actif = table.Column<bool>(type: "bit", nullable: false),
                    DateCreation = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CodesPromo", x => x.Id);
                    table.CheckConstraint("CK_CodePromo_Utilisations", "[UtilisationsMax] IS NULL OR [Utilisations] <= [UtilisationsMax]");
                    table.CheckConstraint("CK_CodePromo_Valeur", "[Valeur] > 0");
                });

            migrationBuilder.CreateTable(
                name: "Journal",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Date = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UtilisateurId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
                    Auteur = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    Action = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    Cible = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: true),
                    Detail = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Journal", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "MouvementsStock",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ProduitId = table.Column<int>(type: "int", nullable: false),
                    Variation = table.Column<int>(type: "int", nullable: false),
                    StockApres = table.Column<int>(type: "int", nullable: false),
                    Motif = table.Column<int>(type: "int", nullable: false),
                    Detail = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    Auteur = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    Date = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MouvementsStock", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MouvementsStock_Produits_ProduitId",
                        column: x => x.ProduitId,
                        principalTable: "Produits",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "NotesCommande",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CommandeId = table.Column<int>(type: "int", nullable: false),
                    Texte = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    Auteur = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    Date = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NotesCommande", x => x.Id);
                    table.ForeignKey(
                        name: "FK_NotesCommande_Commandes_CommandeId",
                        column: x => x.CommandeId,
                        principalTable: "Commandes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ParametresSite",
                columns: table => new
                {
                    Cle = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    Valeur = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ParametresSite", x => x.Cle);
                });

            migrationBuilder.CreateTable(
                name: "PhotosProduit",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ProduitId = table.Column<int>(type: "int", nullable: false),
                    Url = table.Column<string>(type: "nvarchar(300)", maxLength: 300, nullable: false),
                    Credit = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: true),
                    Source = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: true),
                    Ordre = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PhotosProduit", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PhotosProduit_Produits_ProduitId",
                        column: x => x.ProduitId,
                        principalTable: "Produits",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.AddCheckConstraint(
                name: "CK_Produit_PrixPromo",
                table: "Produits",
                sql: "[PrixPromo] IS NULL OR ([PrixPromo] > 0 AND [PrixPromo] < [Prix])");

            migrationBuilder.CreateIndex(
                name: "IX_CodesPromo_Code",
                table: "CodesPromo",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Journal_Action",
                table: "Journal",
                column: "Action");

            migrationBuilder.CreateIndex(
                name: "IX_Journal_Date",
                table: "Journal",
                column: "Date");

            migrationBuilder.CreateIndex(
                name: "IX_MouvementsStock_Date",
                table: "MouvementsStock",
                column: "Date");

            migrationBuilder.CreateIndex(
                name: "IX_MouvementsStock_ProduitId_Date",
                table: "MouvementsStock",
                columns: new[] { "ProduitId", "Date" });

            migrationBuilder.CreateIndex(
                name: "IX_NotesCommande_CommandeId",
                table: "NotesCommande",
                column: "CommandeId");

            migrationBuilder.CreateIndex(
                name: "IX_PhotosProduit_ProduitId_Ordre",
                table: "PhotosProduit",
                columns: new[] { "ProduitId", "Ordre" });

            // Ordre initial des catégories : alphabétique, comme avant.
            migrationBuilder.Sql("UPDATE c SET Ordre = r.n FROM Categories c JOIN (SELECT Id, ROW_NUMBER() OVER (ORDER BY Nom) AS n FROM Categories) r ON r.Id = c.Id;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CodesPromo");

            migrationBuilder.DropTable(
                name: "Journal");

            migrationBuilder.DropTable(
                name: "MouvementsStock");

            migrationBuilder.DropTable(
                name: "NotesCommande");

            migrationBuilder.DropTable(
                name: "ParametresSite");

            migrationBuilder.DropTable(
                name: "PhotosProduit");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Produit_PrixPromo",
                table: "Produits");

            migrationBuilder.DropColumn(
                name: "PrixPromo",
                table: "Produits");

            migrationBuilder.DropColumn(
                name: "PromoDebut",
                table: "Produits");

            migrationBuilder.DropColumn(
                name: "PromoFin",
                table: "Produits");

            migrationBuilder.DropColumn(
                name: "SeuilAlerte",
                table: "Produits");

            migrationBuilder.DropColumn(
                name: "CodePromo",
                table: "Paniers");

            migrationBuilder.DropColumn(
                name: "CodePromo",
                table: "Commandes");

            migrationBuilder.DropColumn(
                name: "DateExpedition",
                table: "Commandes");

            migrationBuilder.DropColumn(
                name: "NumeroSuivi",
                table: "Commandes");

            migrationBuilder.DropColumn(
                name: "Remise",
                table: "Commandes");

            migrationBuilder.DropColumn(
                name: "Transporteur",
                table: "Commandes");

            migrationBuilder.DropColumn(
                name: "ImageUrl",
                table: "Categories");

            migrationBuilder.DropColumn(
                name: "Ordre",
                table: "Categories");
        }
    }
}
