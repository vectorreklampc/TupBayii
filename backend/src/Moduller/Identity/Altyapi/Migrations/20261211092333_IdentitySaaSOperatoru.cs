using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TupBayiProje.Moduller.Identity.Altyapi.Migrations
{
    /// <inheritdoc />
    public partial class IdentitySaaSOperatoru : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "saas_operatoru",
                schema: "master",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    kullanici_adi = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    parola_ozeti = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    basarisiz_giris_sayisi = table.Column<int>(type: "integer", nullable: false),
                    giris_kilidi_bitis_zamani = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    pasiflestirme_zamani = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_saas_operatoru", x => x.id);
                    table.CheckConstraint("ck_saas_operatoru_basarisiz_giris_sayisi", "basarisiz_giris_sayisi BETWEEN 0 AND 5");
                    table.CheckConstraint("ck_saas_operatoru_kullanici_adi", "kullanici_adi ~ '^[a-z0-9._-]{3,64}$'");
                    table.CheckConstraint("ck_saas_operatoru_parola_ozeti", "parola_ozeti ~ '^pbkdf2-sha512\\$[0-9]+\\$[A-Za-z0-9+/=]+\\$[A-Za-z0-9+/=]+$'");
                });

            migrationBuilder.CreateTable(
                name: "saas_operatoru_oturumu",
                schema: "master",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    operator_id = table.Column<Guid>(type: "uuid", nullable: false),
                    belirtec_ozeti = table.Column<byte[]>(type: "bytea", nullable: false),
                    baslangic_zamani = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    sona_erme_zamani = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    iptal_zamani = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_saas_operatoru_oturumu", x => x.id);
                    table.CheckConstraint("ck_saas_operatoru_oturumu_belirtec_ozeti", "octet_length(belirtec_ozeti) = 32");
                    table.CheckConstraint("ck_saas_operatoru_oturumu_iptal", "iptal_zamani IS NULL OR iptal_zamani >= baslangic_zamani");
                    table.CheckConstraint("ck_saas_operatoru_oturumu_sure", "sona_erme_zamani > baslangic_zamani");
                    table.ForeignKey(
                        name: "fk_saas_operatoru_oturumu_operator",
                        column: x => x.operator_id,
                        principalSchema: "master",
                        principalTable: "saas_operatoru",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ux_saas_operatoru_kullanici_adi",
                schema: "master",
                table: "saas_operatoru",
                column: "kullanici_adi",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_saas_operatoru_oturumu_operator_id",
                schema: "master",
                table: "saas_operatoru_oturumu",
                column: "operator_id");

            migrationBuilder.CreateIndex(
                name: "ux_saas_operatoru_oturumu_belirtec_ozeti",
                schema: "master",
                table: "saas_operatoru_oturumu",
                column: "belirtec_ozeti",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "saas_operatoru_oturumu",
                schema: "master");

            migrationBuilder.DropTable(
                name: "saas_operatoru",
                schema: "master");
        }
    }
}
