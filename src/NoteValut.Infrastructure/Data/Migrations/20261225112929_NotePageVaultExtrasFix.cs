using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NoteValut.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class NotePageVaultExtrasFix : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "DailyOn",
                table: "Notes",
                type: "TEXT",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Notes_UserId_DailyOn",
                table: "Notes",
                columns: new[] { "UserId", "DailyOn" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Notes_UserId_DailyOn",
                table: "Notes");

            migrationBuilder.DropColumn(
                name: "DailyOn",
                table: "Notes");
        }
    }
}
