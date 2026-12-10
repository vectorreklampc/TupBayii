using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TupBayiProje.Moduller.Identity.Altyapi.Migrations
{
    /// <inheritdoc />
    public partial class IdentityGirisKilidi : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "basarisiz_giris_sayisi",
                schema: "master",
                table: "kullanici",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "giris_kilidi_bitis_zamani",
                schema: "master",
                table: "kullanici",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_kullanici_basarisiz_giris_sayisi",
                schema: "master",
                table: "kullanici",
                sql: "basarisiz_giris_sayisi BETWEEN 0 AND 5");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_kullanici_basarisiz_giris_sayisi",
                schema: "master",
                table: "kullanici");

            migrationBuilder.DropColumn(
                name: "basarisiz_giris_sayisi",
                schema: "master",
                table: "kullanici");

            migrationBuilder.DropColumn(
                name: "giris_kilidi_bitis_zamani",
                schema: "master",
                table: "kullanici");
        }
    }
}
