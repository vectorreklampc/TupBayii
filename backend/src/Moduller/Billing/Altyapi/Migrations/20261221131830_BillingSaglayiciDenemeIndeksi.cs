using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TupBayiProje.Moduller.Billing.Altyapi.Migrations
{
    /// <inheritdoc />
    public partial class BillingSaglayiciDenemeIndeksi : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "ix_odeme_denemesi_saglayici_deneme_id",
                schema: "master",
                table: "odeme_denemesi",
                column: "saglayici_deneme_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_odeme_denemesi_saglayici_deneme_id",
                schema: "master",
                table: "odeme_denemesi");
        }
    }
}
