using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TupBayiProje.Moduller.Tenancy.Altyapi.Migrations
{
    /// <inheritdoc />
    public partial class TenantVeritabaniBaglantiMetadatasi : Migration
    {
        private static readonly string[] BaglantiHedefiKolonlari = new[] { "sunucu", "port", "veritabani_adi" };

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Mevcut satirlar korunur; yeni kolonlar NULL (bos metadata) baslar ve tum kisitlari gecer.
            migrationBuilder.AddColumn<string>(
                name: "kullanici_adi",
                schema: "master",
                table: "tenant_veritabani",
                type: "character varying(63)",
                maxLength: 63,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "port",
                schema: "master",
                table: "tenant_veritabani",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "secret_referansi",
                schema: "master",
                table: "tenant_veritabani",
                type: "character varying(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "sunucu",
                schema: "master",
                table: "tenant_veritabani",
                type: "character varying(253)",
                maxLength: 253,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "veritabani_adi",
                schema: "master",
                table: "tenant_veritabani",
                type: "character varying(63)",
                maxLength: 63,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_tenant_veritabani_sunucu_port_veritabani_adi",
                schema: "master",
                table: "tenant_veritabani",
                columns: BaglantiHedefiKolonlari,
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_tenant_veritabani_kullanici_adi",
                schema: "master",
                table: "tenant_veritabani",
                sql: "kullanici_adi ~ '^[a-z_][a-z0-9_]*$'");

            migrationBuilder.AddCheckConstraint(
                name: "ck_tenant_veritabani_metadata_butunlugu",
                schema: "master",
                table: "tenant_veritabani",
                sql: "num_nulls(sunucu, port, veritabani_adi, kullanici_adi, secret_referansi) IN (0, 5)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_tenant_veritabani_port",
                schema: "master",
                table: "tenant_veritabani",
                sql: "port >= 1 AND port <= 65535");

            migrationBuilder.AddCheckConstraint(
                name: "ck_tenant_veritabani_secret_referansi",
                schema: "master",
                table: "tenant_veritabani",
                sql: "secret_referansi = 'tenants/' || tenant_id::text || '/db'");

            migrationBuilder.AddCheckConstraint(
                name: "ck_tenant_veritabani_sunucu",
                schema: "master",
                table: "tenant_veritabani",
                sql: "sunucu !~ '^[[:space:]]*$' AND sunucu !~ '[[:cntrl:]]'");

            migrationBuilder.AddCheckConstraint(
                name: "ck_tenant_veritabani_veritabani_adi",
                schema: "master",
                table: "tenant_veritabani",
                sql: "veritabani_adi ~ '^[a-z_][a-z0-9_]*$'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Guvenlik degismezi: Down dolu baglanti metadata'sini DROP COLUMN ile sessizce silemez.
            // Tablo once kilitlenir, boylece kontrol ile DROP arasinda eszamanli metadata yazimi araya giremez.
            // Dolu metadata varsa DROP'tan once hata verilir; migration transaction'i geri alinir, sema ve gecmis korunur.
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    LOCK TABLE master.tenant_veritabani IN ACCESS EXCLUSIVE MODE;
                    IF EXISTS (
                        SELECT 1 FROM master.tenant_veritabani
                        WHERE num_nonnulls(sunucu, port, veritabani_adi, kullanici_adi, secret_referansi) > 0) THEN
                        RAISE EXCEPTION 'TBP-60: tenant_veritabani baglanti metadata''si dolu; TenantVeritabaniBaglantiMetadatasi geri alinamaz.'
                            USING ERRCODE = 'object_not_in_prerequisite_state';
                    END IF;
                END
                $$;
                """);

            migrationBuilder.DropIndex(
                name: "ix_tenant_veritabani_sunucu_port_veritabani_adi",
                schema: "master",
                table: "tenant_veritabani");

            migrationBuilder.DropCheckConstraint(
                name: "ck_tenant_veritabani_kullanici_adi",
                schema: "master",
                table: "tenant_veritabani");

            migrationBuilder.DropCheckConstraint(
                name: "ck_tenant_veritabani_metadata_butunlugu",
                schema: "master",
                table: "tenant_veritabani");

            migrationBuilder.DropCheckConstraint(
                name: "ck_tenant_veritabani_port",
                schema: "master",
                table: "tenant_veritabani");

            migrationBuilder.DropCheckConstraint(
                name: "ck_tenant_veritabani_secret_referansi",
                schema: "master",
                table: "tenant_veritabani");

            migrationBuilder.DropCheckConstraint(
                name: "ck_tenant_veritabani_sunucu",
                schema: "master",
                table: "tenant_veritabani");

            migrationBuilder.DropCheckConstraint(
                name: "ck_tenant_veritabani_veritabani_adi",
                schema: "master",
                table: "tenant_veritabani");

            migrationBuilder.DropColumn(
                name: "kullanici_adi",
                schema: "master",
                table: "tenant_veritabani");

            migrationBuilder.DropColumn(
                name: "port",
                schema: "master",
                table: "tenant_veritabani");

            migrationBuilder.DropColumn(
                name: "secret_referansi",
                schema: "master",
                table: "tenant_veritabani");

            migrationBuilder.DropColumn(
                name: "sunucu",
                schema: "master",
                table: "tenant_veritabani");

            migrationBuilder.DropColumn(
                name: "veritabani_adi",
                schema: "master",
                table: "tenant_veritabani");
        }
    }
}
