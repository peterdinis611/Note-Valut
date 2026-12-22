using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NoteValut.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddNoteSearchText : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "SearchText",
                table: "NoteTemplates",
                type: "TEXT",
                maxLength: 120000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "SearchText",
                table: "Notes",
                type: "TEXT",
                maxLength: 120000,
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateIndex(
                name: "IX_Notes_UserId_FolderId",
                table: "Notes",
                columns: new[] { "UserId", "FolderId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Notes_UserId_FolderId",
                table: "Notes");

            migrationBuilder.DropColumn(
                name: "SearchText",
                table: "NoteTemplates");

            migrationBuilder.DropColumn(
                name: "SearchText",
                table: "Notes");
        }
    }
}
