using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmsPanel.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CreateSpreadsheet : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ML_Spreadsheets",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    DepartmentId = table.Column<long>(type: "bigint", nullable: false),
                    Name = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Content = table.Column<byte[]>(type: "varbinary(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ML_Spreadsheets", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ML_Spreadsheets_ML_Departments_DepartmentId",
                        column: x => x.DepartmentId,
                        principalTable: "ML_Departments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ML_Spreadsheets_DepartmentId",
                table: "ML_Spreadsheets",
                column: "DepartmentId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ML_Spreadsheets");
        }
    }
}
