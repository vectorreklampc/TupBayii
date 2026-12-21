using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TupBayiProje.Moduller.Billing.Altyapi.Migrations
{
    /// <inheritdoc />
    public partial class BillingOlayDenemeReferansi : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "saglayici_deneme_id",
                schema: "master",
                table: "odeme_saglayici_olayi",
                type: "character varying(256)",
                maxLength: 256,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "saglayici_deneme_id",
                schema: "master",
                table: "odeme_saglayici_olayi");
        }
    }
}
