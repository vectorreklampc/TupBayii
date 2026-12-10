using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TupBayiProje.Moduller.Tenancy.Altyapi.Migrations
{
    /// <inheritdoc />
    public partial class TenantMigrationSurumuKaydi : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "tenant_migration_surumu",
                schema: "master",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    surum_id = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    olusturma_zamani = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    guncelleme_zamani = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_tenant_migration_surumu", x => x.id);
                    table.CheckConstraint("ck_tenant_migration_surumu_surum_id", "surum_id ~ '^[0-9]{14}_[A-Za-z][A-Za-z0-9_]*$'");
                    table.ForeignKey(
                        name: "fk_tenant_migration_surumu_tenant",
                        column: x => x.tenant_id,
                        principalSchema: "master",
                        principalTable: "tenant",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_tenant_migration_surumu_surum_id",
                schema: "master",
                table: "tenant_migration_surumu",
                column: "surum_id");

            migrationBuilder.CreateIndex(
                name: "ix_tenant_migration_surumu_tenant_id",
                schema: "master",
                table: "tenant_migration_surumu",
                column: "tenant_id",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Guvenlik degismezi: Down yalniz bos registry tablosunda calisir; surum gecmisi DROP ile kaybolamaz.
            // Tablo once kilitlenir, boylece kontrol ile DROP arasinda eszamanli INSERT araya giremez.
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                    LOCK TABLE master.tenant_migration_surumu IN ACCESS EXCLUSIVE MODE;
                    IF EXISTS (SELECT 1 FROM master.tenant_migration_surumu) THEN
                        RAISE EXCEPTION 'TBP-66: tenant migration surumu tablosu bos degil; TenantMigrationSurumuKaydi geri alinamaz.'
                            USING ERRCODE = 'object_not_in_prerequisite_state';
                    END IF;
                END
                $$;
                """);

            migrationBuilder.DropTable(
                name: "tenant_migration_surumu",
                schema: "master");
        }
    }
}
