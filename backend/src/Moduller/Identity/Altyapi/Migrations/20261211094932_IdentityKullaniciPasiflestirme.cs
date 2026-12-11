using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TupBayiProje.Moduller.Identity.Altyapi.Migrations
{
    /// <inheritdoc />
    public partial class IdentityKullaniciPasiflestirme : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "pasiflestirme_zamani",
                schema: "master",
                table: "kullanici",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "pasiflestirme_zamani",
                schema: "master",
                table: "kullanici");
        }
    }
}
