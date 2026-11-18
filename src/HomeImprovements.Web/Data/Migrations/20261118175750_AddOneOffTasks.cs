using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HomeImprovements.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddOneOffTasks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Activities_Name",
                table: "Activities");

            migrationBuilder.AddColumn<string>(
                name: "AssignedUserId",
                table: "Activities",
                type: "nvarchar(450)",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Activities_AssignedUserId",
                table: "Activities",
                column: "AssignedUserId");

            migrationBuilder.CreateIndex(
                name: "IX_Activities_Name",
                table: "Activities",
                column: "Name",
                unique: true,
                filter: "[AssignedUserId] IS NULL");

            migrationBuilder.AddForeignKey(
                name: "FK_Activities_AspNetUsers_AssignedUserId",
                table: "Activities",
                column: "AssignedUserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Activities_AspNetUsers_AssignedUserId",
                table: "Activities");

            migrationBuilder.DropIndex(
                name: "IX_Activities_AssignedUserId",
                table: "Activities");

            migrationBuilder.DropIndex(
                name: "IX_Activities_Name",
                table: "Activities");

            migrationBuilder.DropColumn(
                name: "AssignedUserId",
                table: "Activities");

            migrationBuilder.CreateIndex(
                name: "IX_Activities_Name",
                table: "Activities",
                column: "Name",
                unique: true);
        }
    }
}
