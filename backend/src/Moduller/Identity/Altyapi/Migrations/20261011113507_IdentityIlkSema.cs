using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TupBayiProje.Moduller.Identity.Altyapi.Migrations
{
    /// <inheritdoc />
    public partial class IdentityIlkSema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "master");

            migrationBuilder.CreateTable(
                name: "kullanici",
                schema: "master",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kullanici_adi = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    parola_ozeti = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_kullanici", x => x.id);
                    table.CheckConstraint("ck_kullanici_kullanici_adi", "kullanici_adi ~ '^[a-z0-9._-]{3,64}$'");
                    table.CheckConstraint("ck_kullanici_parola_ozeti", "parola_ozeti ~ '^pbkdf2-sha512\\$[0-9]+\\$[A-Za-z0-9+/=]+\\$[A-Za-z0-9+/=]+$'");
                });

            migrationBuilder.CreateTable(
                name: "kullanici_oturumu",
                schema: "master",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    kullanici_id = table.Column<Guid>(type: "uuid", nullable: false),
                    belirtec_ozeti = table.Column<byte[]>(type: "bytea", nullable: false),
                    baslangic_zamani = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    sona_erme_zamani = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    iptal_zamani = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_kullanici_oturumu", x => x.id);
                    table.CheckConstraint("ck_kullanici_oturumu_belirtec_ozeti", "octet_length(belirtec_ozeti) = 32");
                    table.CheckConstraint("ck_kullanici_oturumu_iptal", "iptal_zamani IS NULL OR iptal_zamani >= baslangic_zamani");
                    table.CheckConstraint("ck_kullanici_oturumu_sure", "sona_erme_zamani > baslangic_zamani");
                    table.ForeignKey(
                        name: "fk_kullanici_oturumu_kullanici",
                        column: x => x.kullanici_id,
                        principalSchema: "master",
                        principalTable: "kullanici",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_kullanici_tenant_id",
                schema: "master",
                table: "kullanici",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ux_kullanici_kullanici_adi",
                schema: "master",
                table: "kullanici",
                column: "kullanici_adi",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_kullanici_oturumu_kullanici_id",
                schema: "master",
                table: "kullanici_oturumu",
                column: "kullanici_id");

            migrationBuilder.CreateIndex(
                name: "ux_kullanici_oturumu_belirtec_ozeti",
                schema: "master",
                table: "kullanici_oturumu",
                column: "belirtec_ozeti",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "kullanici_oturumu",
                schema: "master");

            migrationBuilder.DropTable(
                name: "kullanici",
                schema: "master");
        }
    }
}
