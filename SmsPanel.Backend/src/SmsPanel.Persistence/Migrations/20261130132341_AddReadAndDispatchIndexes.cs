using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmsPanel.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddReadAndDispatchIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_ML_Messages_DepartmentId_Phone_Id",
                table: "ML_Messages",
                columns: new[] { "DepartmentId", "Phone", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_ML_Messages_Status_StartedAt",
                table: "ML_Messages",
                columns: new[] { "Status", "StartedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ML_Activities_DepartmentId_Operation_Id",
                table: "ML_Activities",
                columns: new[] { "DepartmentId", "Operation", "Id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ML_Messages_DepartmentId_Phone_Id",
                table: "ML_Messages");

            migrationBuilder.DropIndex(
                name: "IX_ML_Messages_Status_StartedAt",
                table: "ML_Messages");

            migrationBuilder.DropIndex(
                name: "IX_ML_Activities_DepartmentId_Operation_Id",
                table: "ML_Activities");
        }
    }
}
