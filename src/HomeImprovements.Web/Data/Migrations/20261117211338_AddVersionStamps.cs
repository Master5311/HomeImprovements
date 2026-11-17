using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HomeImprovements.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddVersionStamps : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "Version",
                table: "ActivityCompletions",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "Version",
                table: "Activities",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Version",
                table: "ActivityCompletions");

            migrationBuilder.DropColumn(
                name: "Version",
                table: "Activities");
        }
    }
}
