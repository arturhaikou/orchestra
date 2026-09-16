using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Orchestra.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddWorkspaceIdToAIUsageRecord : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "WorkspaceId",
                table: "AIUsageRecords",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_AIUsageRecords_WorkspaceId_CreatedAt",
                table: "AIUsageRecords",
                columns: new[] { "WorkspaceId", "CreatedAt" });

            migrationBuilder.AddForeignKey(
                name: "FK_AIUsageRecords_Workspaces_WorkspaceId",
                table: "AIUsageRecords",
                column: "WorkspaceId",
                principalTable: "Workspaces",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_AIUsageRecords_Workspaces_WorkspaceId",
                table: "AIUsageRecords");

            migrationBuilder.DropIndex(
                name: "IX_AIUsageRecords_WorkspaceId_CreatedAt",
                table: "AIUsageRecords");

            migrationBuilder.DropColumn(
                name: "WorkspaceId",
                table: "AIUsageRecords");
        }
    }
}
