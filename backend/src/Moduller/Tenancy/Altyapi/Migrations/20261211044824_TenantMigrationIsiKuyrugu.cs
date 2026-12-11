using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TupBayiProje.Moduller.Tenancy.Altyapi.Migrations
{
    /// <inheritdoc />
    public partial class TenantMigrationIsiKuyrugu : Migration
    {
        private static readonly string[] KuyrukIndeksiKolonlari = ["durum", "olusturma_zamani"];
        private static readonly string[] TenantHedefIndeksiKolonlari = ["tenant_id", "hedef_surum_id"];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "tenant_migration_isi",
                schema: "master",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    hedef_surum_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    durum = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    deneme_sayisi = table.Column<int>(type: "integer", nullable: false),
                    son_hata_kodu = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: true),
                    olusturma_zamani = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    guncelleme_zamani = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_tenant_migration_isi", x => x.id);
                    table.CheckConstraint("ck_tenant_migration_isi_deneme_sayisi", "deneme_sayisi >= 0");
                    table.CheckConstraint("ck_tenant_migration_isi_durum", "durum in ('Kuyrukta','Calisiyor','Hatali','Tamamlandi','Basarisiz','IptalEdildi')");
                    table.CheckConstraint("ck_tenant_migration_isi_hedef_surum_id", "hedef_surum_id ~ '^[0-9]{14}_[A-Za-z][A-Za-z0-9_]*$'");
                    table.CheckConstraint("ck_tenant_migration_isi_son_hata_kodu", "son_hata_kodu is null or length(btrim(son_hata_kodu)) > 0");
                    table.ForeignKey(
                        name: "fk_tenant_migration_isi_tenant",
                        column: x => x.tenant_id,
                        principalSchema: "master",
                        principalTable: "tenant",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_tenant_migration_isi_kuyruk",
                schema: "master",
                table: "tenant_migration_isi",
                columns: KuyrukIndeksiKolonlari);

            migrationBuilder.CreateIndex(
                name: "ix_tenant_migration_isi_tenant_canli",
                schema: "master",
                table: "tenant_migration_isi",
                column: "tenant_id",
                unique: true,
                filter: "durum in ('Kuyrukta','Calisiyor','Hatali')");

            migrationBuilder.CreateIndex(
                name: "ix_tenant_migration_isi_tenant_hedef",
                schema: "master",
                table: "tenant_migration_isi",
                columns: TenantHedefIndeksiKolonlari,
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Guvenlik degismezi: Down yalniz bos is tablosunda calisir; migration is gecmisi DROP ile kaybolamaz.
            // Tablo once kilitlenir, boylece kontrol ile DROP arasinda eszamanli INSERT araya giremez.
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    LOCK TABLE master.tenant_migration_isi IN ACCESS EXCLUSIVE MODE;
                    IF EXISTS (SELECT 1 FROM master.tenant_migration_isi) THEN
                        RAISE EXCEPTION 'TBP-67: tenant migration isi tablosu bos degil; TenantMigrationIsiKuyrugu geri alinamaz.'
                            USING ERRCODE = 'object_not_in_prerequisite_state';
                    END IF;
                END
                $$;
                """);

            migrationBuilder.DropTable(
                name: "tenant_migration_isi",
                schema: "master");
        }
    }
}
