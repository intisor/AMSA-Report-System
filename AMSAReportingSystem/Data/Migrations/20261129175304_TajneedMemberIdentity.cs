using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AMSAReportingSystem.Data.Migrations
{
    public partial class TajneedMemberIdentity : Migration
    {
        private static readonly (string Table, string MemberColumn)[] MemberColumns =
        [
            ("StateReports", "SubmittedByMemberId"),
            ("StateReports", "ApprovedByPresidentMemberId"),
            ("StateReports", "AcknowledgedByNationalMemberId"),
            ("StateReportAttachments", "UploadedByMemberId"),
            ("StateReportActivityLogs", "ActionByMemberId"),
            ("Reports", "SubmittedByMemberId"),
            ("Reports", "ApprovedByStateMemberId"),
            ("Reports", "ApprovedByPresidentMemberId"),
            ("Reports", "AcknowledgedByNationalMemberId"),
            ("ReportAttachments", "UploadedByMemberId"),
            ("ReportActivityLogs", "ActionByMemberId"),
            ("Notifications", "RecipientMemberId"),
            ("DepartmentReports", "SubmittedByMemberId")
        ];

        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Units_AmsaDbUnitId",
                table: "Units");

            migrationBuilder.RenameColumn(
                name: "AmsaDbUnitId",
                table: "Units",
                newName: "LegacyAmsaDbUnitId");

            migrationBuilder.AddColumn<string>(
                name: "TajneedUnitCode",
                table: "Units",
                type: "nvarchar(50)",
                maxLength: 50,
                nullable: true);

            foreach (var (table, memberColumn) in MemberColumns)
            {
                migrationBuilder.RenameColumn(
                    name: memberColumn,
                    table: table,
                    newName: $"Legacy{memberColumn}");

                migrationBuilder.AddColumn<Guid>(
                    name: memberColumn,
                    table: table,
                    type: "uniqueidentifier",
                    nullable: true);
            }

            migrationBuilder.CreateIndex(
                name: "IX_Units_TajneedUnitCode",
                table: "Units",
                column: "TajneedUnitCode",
                unique: true,
                filter: "[TajneedUnitCode] IS NOT NULL");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Units_TajneedUnitCode",
                table: "Units");

            migrationBuilder.DropColumn(
                name: "TajneedUnitCode",
                table: "Units");

            foreach (var (table, memberColumn) in MemberColumns)
            {
                migrationBuilder.DropColumn(
                    name: memberColumn,
                    table: table);

                migrationBuilder.RenameColumn(
                    name: $"Legacy{memberColumn}",
                    table: table,
                    newName: memberColumn);
            }

            migrationBuilder.RenameColumn(
                name: "LegacyAmsaDbUnitId",
                table: "Units",
                newName: "AmsaDbUnitId");

            migrationBuilder.CreateIndex(
                name: "IX_Units_AmsaDbUnitId",
                table: "Units",
                column: "AmsaDbUnitId",
                unique: true);
        }
    }
}
