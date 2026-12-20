using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TupBayiProje.Moduller.Licensing.Altyapi.Migrations
{
    /// <inheritdoc />
    public partial class LicensingIlkSema : Migration
    {
        private static readonly string[] LisansTenantKimlikKolonlari = ["tenant_id", "id"];
        private static readonly string[] CihazTenantLisansKolonlari = ["tenant_id", "lisans_id"];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "master");

            migrationBuilder.CreateTable(
                name: "abonelik",
                schema: "master",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    durum = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    trial_suresi_gun = table.Column<int>(type: "integer", nullable: false),
                    donem_suresi_gun = table.Column<int>(type: "integer", nullable: false),
                    grace_suresi_gun = table.Column<int>(type: "integer", nullable: false),
                    cihaz_limiti = table.Column<int>(type: "integer", nullable: false),
                    trial_bitis_zamani = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    donem_bitis_zamani = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    grace_bitis_zamani = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    son_odeme_niyeti_id = table.Column<Guid>(type: "uuid", nullable: true),
                    olusturma_zamani = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    guncelleme_zamani = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_abonelik", x => x.id);
                    table.CheckConstraint("ck_abonelik_durum", "durum IN ('Trial', 'Aktif', 'Grace', 'Askida', 'Iptal', 'SuresiDoldu')");
                    table.CheckConstraint("ck_abonelik_plan", "donem_suresi_gun > 0 AND cihaz_limiti > 0 AND trial_suresi_gun >= 0 AND grace_suresi_gun >= 0");
                });

            migrationBuilder.CreateTable(
                name: "lisans",
                schema: "master",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    abonelik_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    durum = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    olusturma_zamani = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    guncelleme_zamani = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lisans", x => x.id);
                    table.UniqueConstraint("ak_lisans_tenant_id", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_lisans_durum", "durum IN ('Beklemede', 'Aktif', 'Askida', 'GeriAlindi')");
                    table.ForeignKey(
                        name: "fk_lisans_abonelik",
                        column: x => x.abonelik_id,
                        principalSchema: "master",
                        principalTable: "abonelik",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "cihaz",
                schema: "master",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    lisans_id = table.Column<Guid>(type: "uuid", nullable: false),
                    ad = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    durum = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    aktivasyon_zamani = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    geri_alma_zamani = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    olusturma_zamani = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    guncelleme_zamani = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cihaz", x => x.id);
                    table.CheckConstraint("ck_cihaz_aktivasyon", "aktivasyon_zamani IS NULL OR aktivasyon_zamani >= olusturma_zamani");
                    table.CheckConstraint("ck_cihaz_durum", "durum IN ('Kayitli', 'Aktif', 'Askida', 'GeriAlindi')");
                    table.CheckConstraint("ck_cihaz_geri_alma", "geri_alma_zamani IS NULL OR geri_alma_zamani >= olusturma_zamani");
                    table.ForeignKey(
                        name: "fk_cihaz_lisans",
                        columns: x => new { x.tenant_id, x.lisans_id },
                        principalSchema: "master",
                        principalTable: "lisans",
                        principalColumns: LisansTenantKimlikKolonlari,
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_abonelik_durum",
                schema: "master",
                table: "abonelik",
                column: "durum");

            migrationBuilder.CreateIndex(
                name: "ix_abonelik_tenant_id",
                schema: "master",
                table: "abonelik",
                column: "tenant_id");

            migrationBuilder.CreateIndex(
                name: "ix_cihaz_durum",
                schema: "master",
                table: "cihaz",
                column: "durum");

            migrationBuilder.CreateIndex(
                name: "ix_cihaz_lisans_id",
                schema: "master",
                table: "cihaz",
                column: "lisans_id");

            migrationBuilder.CreateIndex(
                name: "ix_cihaz_tenant_id_lisans_id",
                schema: "master",
                table: "cihaz",
                columns: CihazTenantLisansKolonlari);

            migrationBuilder.CreateIndex(
                name: "ix_lisans_durum",
                schema: "master",
                table: "lisans",
                column: "durum");

            migrationBuilder.CreateIndex(
                name: "ux_lisans_abonelik_id",
                schema: "master",
                table: "lisans",
                column: "abonelik_id",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "cihaz",
                schema: "master");

            migrationBuilder.DropTable(
                name: "lisans",
                schema: "master");

            migrationBuilder.DropTable(
                name: "abonelik",
                schema: "master");
        }
    }
}
