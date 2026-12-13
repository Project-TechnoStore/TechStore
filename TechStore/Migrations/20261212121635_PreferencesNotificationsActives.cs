using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TechStore.Migrations
{
    /// <inheritdoc />
    public partial class PreferencesNotificationsActives : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Comptes existants : préférences de notification activées, comme pour un nouveau compte (le client peut les couper).
            migrationBuilder.Sql("UPDATE AspNetUsers SET NotifPromotions = 1, NotifAlertes = 1, NotifNouveautes = 1;");

        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
