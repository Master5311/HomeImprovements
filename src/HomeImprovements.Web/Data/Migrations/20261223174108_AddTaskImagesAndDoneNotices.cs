using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HomeImprovements.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddTaskImagesAndDoneNotices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "CompletionSeenAtUtc",
                table: "Activities",
                type: "datetime2",
                nullable: true);

            // Tasks completed before notices existed are taken as seen, so authors aren't flooded with old news.
            migrationBuilder.Sql(
                """
                UPDATE [Activities] SET [CompletionSeenAtUtc] = SYSUTCDATETIME()
                WHERE [AssignedUserId] IS NOT NULL
                  AND EXISTS (SELECT 1 FROM [ActivityCompletions] c WHERE c.[ActivityId] = [Activities].[Id]);
                """);

            migrationBuilder.CreateTable(
                name: "TaskImages",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ActivityId = table.Column<int>(type: "int", nullable: false),
                    ContentType = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    FileName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Data = table.Column<byte[]>(type: "varbinary(max)", nullable: false),
                    SizeBytes = table.Column<int>(type: "int", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TaskImages", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TaskImages_Activities_ActivityId",
                        column: x => x.ActivityId,
                        principalTable: "Activities",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TaskImages_ActivityId",
                table: "TaskImages",
                column: "ActivityId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TaskImages");

            migrationBuilder.DropColumn(
                name: "CompletionSeenAtUtc",
                table: "Activities");
        }
    }
}
