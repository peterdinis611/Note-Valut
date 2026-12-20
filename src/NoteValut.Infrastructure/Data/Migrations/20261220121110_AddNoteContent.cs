using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NoteValut.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddNoteContent : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Content",
                table: "Notes",
                type: "TEXT",
                nullable: false,
                defaultValue: "");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Content",
                table: "Notes");
        }
    }
}
