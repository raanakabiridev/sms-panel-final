using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmsPanel.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CreatePlanTag : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ML_PlanTags",
                columns: table => new
                {
                    PlanId = table.Column<long>(type: "bigint", nullable: false),
                    TagId = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ML_PlanTags", x => new { x.PlanId, x.TagId });
                    table.ForeignKey(
                        name: "FK_ML_PlanTags_ML_Catalog_TagId",
                        column: x => x.TagId,
                        principalTable: "ML_Catalog",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ML_PlanTags_ML_Plans_PlanId",
                        column: x => x.PlanId,
                        principalTable: "ML_Plans",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ML_PlanTags_TagId_PlanId",
                table: "ML_PlanTags",
                columns: new[] { "TagId", "PlanId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ML_PlanTags");
        }
    }
}
