using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Orchestra.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class WorkspaceCascadeDeleteJobs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_AIUsageRecords_Workspaces_WorkspaceId",
                table: "AIUsageRecords");

            migrationBuilder.DropForeignKey(
                name: "FK_Jobs_Workspaces_WorkspaceId",
                table: "Jobs");

            migrationBuilder.AddForeignKey(
                name: "FK_AIUsageRecords_Workspaces_WorkspaceId",
                table: "AIUsageRecords",
                column: "WorkspaceId",
                principalTable: "Workspaces",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_Jobs_Workspaces_WorkspaceId",
                table: "Jobs",
                column: "WorkspaceId",
                principalTable: "Workspaces",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_AIUsageRecords_Workspaces_WorkspaceId",
                table: "AIUsageRecords");

            migrationBuilder.DropForeignKey(
                name: "FK_Jobs_Workspaces_WorkspaceId",
                table: "Jobs");

            migrationBuilder.AddForeignKey(
                name: "FK_AIUsageRecords_Workspaces_WorkspaceId",
                table: "AIUsageRecords",
                column: "WorkspaceId",
                principalTable: "Workspaces",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_Jobs_Workspaces_WorkspaceId",
                table: "Jobs",
                column: "WorkspaceId",
                principalTable: "Workspaces",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
