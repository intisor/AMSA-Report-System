using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AMSAReportingSystem.Data.Migrations
{
    /// <inheritdoc />
    public partial class RemoveSampleReportingCycle : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DELETE FROM [ReportingCycles]
                WHERE [Id] = 1
                  AND [CycleMonth] = N'January 2025'
                  AND NOT EXISTS (SELECT 1 FROM [Reports] WHERE [CycleId] = 1)
                  AND NOT EXISTS (SELECT 1 FROM [StateReports] WHERE [CycleId] = 1)
                  AND NOT EXISTS (SELECT 1 FROM [Notifications] WHERE [CycleId] = 1)
                  AND NOT EXISTS (SELECT 1 FROM [Reminders] WHERE [CycleId] = 1);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                IF NOT EXISTS (SELECT 1 FROM [ReportingCycles] WHERE [Id] = 1)
                BEGIN
                    SET IDENTITY_INSERT [ReportingCycles] ON;
                    INSERT INTO [ReportingCycles]
                        ([Id], [CreatedAt], [CycleMonth], [EndDate], [IsLocked], [ReminderSentAt], [StartDate], [SubmissionDeadline], [UpdatedAt])
                    VALUES
                        (1, '2025-01-01T00:00:00', N'January 2025', '2025-01-31T00:00:00', 0, NULL, '2025-01-01T00:00:00', '2025-02-07T00:00:00', '2025-01-01T00:00:00');
                    SET IDENTITY_INSERT [ReportingCycles] OFF;
                END;
                """);
        }
    }
}
