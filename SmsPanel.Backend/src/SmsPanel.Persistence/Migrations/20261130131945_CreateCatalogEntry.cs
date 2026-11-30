using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmsPanel.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CreateCatalogEntry : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ML_Catalog",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    DepartmentId = table.Column<long>(type: "bigint", nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(24)", maxLength: 24, nullable: false),
                    Title = table.Column<string>(type: "nvarchar(160)", maxLength: 160, nullable: false),
                    Nature = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: true),
                    Active = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ML_Catalog", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ML_Catalog_ML_Departments_DepartmentId",
                        column: x => x.DepartmentId,
                        principalTable: "ML_Departments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ML_Catalog_DepartmentId_Id",
                table: "ML_Catalog",
                columns: new[] { "DepartmentId", "Id" },
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "IX_ML_Catalog_Kind_DepartmentId_Id",
                table: "ML_Catalog",
                columns: new[] { "Kind", "DepartmentId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_ML_Catalog_Kind_Id",
                table: "ML_Catalog",
                columns: new[] { "Kind", "Id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ML_Catalog");
        }
    }
}
