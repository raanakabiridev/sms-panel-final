using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmsPanel.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CreateMessage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ML_Messages",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    DepartmentId = table.Column<long>(type: "bigint", nullable: false),
                    PlanId = table.Column<long>(type: "bigint", nullable: true),
                    ProviderId = table.Column<long>(type: "bigint", nullable: false),
                    Nature = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    Phone = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    Text = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    DedupKey = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(24)", maxLength: 24, nullable: false),
                    ProviderReference = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    StartedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ML_Messages", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ML_Messages_ML_Departments_DepartmentId",
                        column: x => x.DepartmentId,
                        principalTable: "ML_Departments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ML_Messages_ML_Plans_PlanId",
                        column: x => x.PlanId,
                        principalTable: "ML_Plans",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ML_Messages_ML_Providers_ProviderId",
                        column: x => x.ProviderId,
                        principalTable: "ML_Providers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ML_Messages_DepartmentId_DedupKey",
                table: "ML_Messages",
                columns: new[] { "DepartmentId", "DedupKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ML_Messages_DepartmentId_Id",
                table: "ML_Messages",
                columns: new[] { "DepartmentId", "Id" },
                descending: new[] { false, true });

            migrationBuilder.CreateIndex(
                name: "IX_ML_Messages_PlanId_Phone_Status",
                table: "ML_Messages",
                columns: new[] { "PlanId", "Phone", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_ML_Messages_ProviderId",
                table: "ML_Messages",
                column: "ProviderId");

            migrationBuilder.CreateIndex(
                name: "IX_ML_Messages_Status_Id",
                table: "ML_Messages",
                columns: new[] { "Status", "Id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ML_Messages");
        }
    }
}
