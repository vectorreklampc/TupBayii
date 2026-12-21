using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TupBayiProje.Moduller.Billing.Altyapi.Migrations
{
    /// <inheritdoc />
    public partial class BillingOlayNiyetBeyani : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "niyet_beyani",
                schema: "master",
                table: "odeme_saglayici_olayi",
                type: "uuid",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "niyet_beyani",
                schema: "master",
                table: "odeme_saglayici_olayi");
        }
    }
}
