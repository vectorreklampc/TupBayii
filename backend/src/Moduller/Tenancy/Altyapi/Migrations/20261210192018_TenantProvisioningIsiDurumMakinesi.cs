using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TupBayiProje.Moduller.Tenancy.Altyapi.Migrations
{
    /// <inheritdoc />
    public partial class TenantProvisioningIsiDurumMakinesi : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "tenant_provisioning_isi",
                schema: "master",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    durum = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    deneme_sayisi = table.Column<int>(type: "integer", nullable: false),
                    son_hata_kodu = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    olusturma_zamani = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    guncelleme_zamani = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_tenant_provisioning_isi", x => x.id);
                    table.CheckConstraint("ck_tenant_provisioning_isi_deneme_sayisi", "deneme_sayisi >= 0");
                    table.CheckConstraint("ck_tenant_provisioning_isi_durum", "durum IN ('Kuyrukta', 'Calisiyor', 'Hatali', 'Tamamlandi', 'Basarisiz', 'IptalEdildi')");
                    table.CheckConstraint("ck_tenant_provisioning_isi_son_hata_kodu", "son_hata_kodu IS NULL OR length(btrim(son_hata_kodu)) > 0");
                    table.ForeignKey(
                        name: "fk_tenant_provisioning_isi_tenant",
                        column: x => x.tenant_id,
                        principalSchema: "master",
                        principalTable: "tenant",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_tenant_provisioning_isi_durum",
                schema: "master",
                table: "tenant_provisioning_isi",
                column: "durum");

            migrationBuilder.CreateIndex(
                name: "ix_tenant_provisioning_isi_tenant_id",
                schema: "master",
                table: "tenant_provisioning_isi",
                column: "tenant_id",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Guvenlik degismezi: Down yalniz bos is tablosunda calisir; provisioning job gecmisi DROP ile kaybolamaz.
            // Tablo once kilitlenir, boylece kontrol ile DROP arasinda eszamanli INSERT araya giremez.
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    LOCK TABLE master.tenant_provisioning_isi IN ACCESS EXCLUSIVE MODE;
                    IF EXISTS (SELECT 1 FROM master.tenant_provisioning_isi) THEN
                        RAISE EXCEPTION 'TBP-61: tenant provisioning is tablosu bos degil; TenantProvisioningIsiDurumMakinesi geri alinamaz.'
                            USING ERRCODE = 'object_not_in_prerequisite_state';
                    END IF;
                END
                $$;
                """);

            migrationBuilder.DropTable(
                name: "tenant_provisioning_isi",
                schema: "master");
        }
    }
}
