using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HomeImprovements.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddCompletionNote : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Note",
                table: "ActivityCompletions",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Note",
                table: "ActivityCompletions");
        }
    }
}
