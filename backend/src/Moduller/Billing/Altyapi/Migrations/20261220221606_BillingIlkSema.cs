using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TupBayiProje.Moduller.Billing.Altyapi.Migrations
{
    /// <inheritdoc />
    public partial class BillingIlkSema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "master");

            migrationBuilder.CreateTable(
                name: "odeme_niyeti",
                schema: "master",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    abonelik_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tutar = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    para_birimi = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    idempotency_key = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    durum = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    deneme_sayisi = table.Column<int>(type: "integer", nullable: false),
                    olusturma_zamani = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    guncelleme_zamani = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_odeme_niyeti", x => x.id);
                    table.CheckConstraint("ck_odeme_niyeti_durum", "durum IN ('Beklemede', 'Islemede', 'Basarili', 'Basarisiz', 'Iptal', 'Iade')");
                    table.CheckConstraint("ck_odeme_niyeti_para_birimi", "para_birimi ~ '^[A-Z]{3}$'");
                    table.CheckConstraint("ck_odeme_niyeti_tutar", "tutar > 0");
                });

            migrationBuilder.CreateTable(
                name: "odeme_denemesi",
                schema: "master",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    odeme_niyeti_id = table.Column<Guid>(type: "uuid", nullable: false),
                    saglayici_deneme_id = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    baslangic_zamani = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    sonuc_zamani = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    sonuc_kodu = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_odeme_denemesi", x => x.id);
                    table.CheckConstraint("ck_odeme_denemesi_sonuc", "sonuc_zamani IS NULL OR sonuc_zamani >= baslangic_zamani");
                    table.ForeignKey(
                        name: "fk_odeme_denemesi_niyet",
                        column: x => x.odeme_niyeti_id,
                        principalSchema: "master",
                        principalTable: "odeme_niyeti",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "odeme_saglayici_olayi",
                schema: "master",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    odeme_niyeti_id = table.Column<Guid>(type: "uuid", nullable: true),
                    saglayici_olay_id = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                    olay_tipi = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    saglayici_olay_zamani = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    isleme_durumu = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    sonuc = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    alinma_zamani = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_odeme_saglayici_olayi", x => x.id);
                    table.CheckConstraint("ck_odeme_saglayici_olayi_isleme", "isleme_durumu IN ('Bekliyor', 'Islendi', 'SirasiBelirsiz')");
                    table.CheckConstraint("ck_odeme_saglayici_olayi_sonuc", "sonuc IN ('Basari', 'Basarisizlik', 'Iade', 'Bilinmiyor')");
                    table.ForeignKey(
                        name: "fk_odeme_saglayici_olayi_niyet",
                        column: x => x.odeme_niyeti_id,
                        principalSchema: "master",
                        principalTable: "odeme_niyeti",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_odeme_denemesi_niyet_id",
                schema: "master",
                table: "odeme_denemesi",
                column: "odeme_niyeti_id");

            migrationBuilder.CreateIndex(
                name: "ix_odeme_niyeti_abonelik_id",
                schema: "master",
                table: "odeme_niyeti",
                column: "abonelik_id");

            migrationBuilder.CreateIndex(
                name: "ix_odeme_niyeti_durum",
                schema: "master",
                table: "odeme_niyeti",
                column: "durum");

            migrationBuilder.CreateIndex(
                name: "ux_odeme_niyeti_idempotency_key",
                schema: "master",
                table: "odeme_niyeti",
                column: "idempotency_key",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_odeme_saglayici_olayi_niyet_id",
                schema: "master",
                table: "odeme_saglayici_olayi",
                column: "odeme_niyeti_id");

            migrationBuilder.CreateIndex(
                name: "ux_odeme_saglayici_olayi_olay_id",
                schema: "master",
                table: "odeme_saglayici_olayi",
                column: "saglayici_olay_id",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "odeme_denemesi",
                schema: "master");

            migrationBuilder.DropTable(
                name: "odeme_saglayici_olayi",
                schema: "master");

            migrationBuilder.DropTable(
                name: "odeme_niyeti",
                schema: "master");
        }
    }
}
