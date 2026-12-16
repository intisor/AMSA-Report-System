using AMSAReportingSystem.Data;
using AMSAReportingSystem.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace AMSAReportingSystem.Services;

public sealed class SyntheticReportingDataSeeder
{
    private static readonly DemoUnit[] DemoUnits =
    [
        new("UNILORIN", "Kwara", ReportStatus.Acknowledged),
        new("UNILAG", "Lagos", ReportStatus.SubmittedToState),
        new("UI", "Oyo", ReportStatus.SubmittedToPresident),
        new("FUNAAB", "Ogun", ReportStatus.SubmittedToNational),
        new("ABU", "Kaduna", ReportStatus.ApprovedByState),
        new("UNIABUJA", "FCT", ReportStatus.Draft)
    ];

    private readonly IDbContextFactory<AmsaReportingDbContext> _dbContextFactory;
    private readonly ReportWorkflowService _workflow;

    public SyntheticReportingDataSeeder(
        IDbContextFactory<AmsaReportingDbContext> dbContextFactory,
        ReportWorkflowService workflow)
    {
        _dbContextFactory = dbContextFactory;
        _workflow = workflow;
    }

    public async Task SeedAsync(CancellationToken ct = default)
    {
        await _workflow.EnsureAutomaticCyclesAsync(DateTime.UtcNow.Date, ct);
        await using var db = await _dbContextFactory.CreateDbContextAsync(ct);
        var today = DateTime.UtcNow.Date;
        var cycle = await db.ReportingCycles
            .Where(item => !item.IsLocked && item.SubmissionDeadline.Date >= today)
            .OrderBy(item => item.StartDate.Date > today)
            .ThenBy(item => item.StartDate)
            .FirstAsync(ct);

        foreach (var demoUnit in DemoUnits)
        {
            var state = await db.States.SingleAsync(item => item.Name == demoUnit.StateName, ct);
            var unit = await db.Units.SingleOrDefaultAsync(
                item => item.TajneedUnitCode == demoUnit.UnitCode,
                ct);
            if (unit is null)
            {
                unit = new Unit
                {
                    Name = $"Synthetic {demoUnit.UnitCode} Unit",
                    StateId = state.Id,
                    TajneedUnitCode = demoUnit.UnitCode,
                    PresidentName = "Synthetic Demo President"
                };
                db.Units.Add(unit);
                await db.SaveChangesAsync(ct);
            }

            var report = await db.Reports
                .Include(item => item.DepartmentReports)
                .SingleOrDefaultAsync(
                    item => item.UnitId == unit.Id && item.CycleId == cycle.Id,
                    ct);
            if (report is null)
            {
                report = new Report
                {
                    UnitId = unit.Id,
                    CycleId = cycle.Id,
                    Status = demoUnit.Status,
                    IsCompliant = demoUnit.Status != ReportStatus.Draft,
                    DepartmentReports = Enum.GetValues<DepartmentType>()
                        .Select(department => new DepartmentReport
                        {
                            Department = department,
                            IsSubmitted = demoUnit.Status != ReportStatus.Draft,
                            IsCompliant = demoUnit.Status != ReportStatus.Draft,
                            SubmittedAt = demoUnit.Status == ReportStatus.Draft ? null : DateTime.UtcNow
                        })
                        .ToList()
                };
                ApplyUnitWorkflowDates(report, demoUnit.Status);
                db.Reports.Add(report);
            }
        }

        await SeedStateReportsAsync(db, cycle, ct);
        await db.SaveChangesAsync(ct);
    }

    private static async Task SeedStateReportsAsync(
        AmsaReportingDbContext db,
        ReportingCycle cycle,
        CancellationToken ct)
    {
        var stateFixtures = new[]
        {
            (State: "Oyo", Status: ReportStatus.SubmittedToNational, Support: "Synthetic national support request for Oyo state."),
            (State: "Lagos", Status: ReportStatus.Acknowledged, Support: null),
            (State: "Kwara", Status: ReportStatus.Draft, Support: null),
            (State: "Ogun", Status: ReportStatus.SubmittedToNational, Support: "Synthetic request for additional state training resources."),
            (State: "Kaduna", Status: ReportStatus.SubmittedToPresident, Support: "Synthetic report awaiting state president review.")
        };

        foreach (var fixture in stateFixtures)
        {
            var state = await db.States.SingleAsync(item => item.Name == fixture.State, ct);
            var report = await db.StateReports
                .Include(item => item.Activities)
                .SingleOrDefaultAsync(
                    item => item.StateId == state.Id && item.CycleId == cycle.Id,
                    ct);
            if (report is not null)
            {
                continue;
            }

            report = new StateReport
            {
                StateId = state.Id,
                CycleId = cycle.Id,
                Status = fixture.Status,
                UnitPresidentsAttended = fixture.Status == ReportStatus.Draft ? 0 : 4,
                TotalUnitPresidents = 4,
                UnitPerformanceRating = fixture.Status == ReportStatus.Draft ? null : 82,
                UnitImprovementPlan = fixture.Status == ReportStatus.Draft ? null : "Increase monthly unit coaching visits.",
                ChallengesFaced = fixture.Status == ReportStatus.Draft ? null : "Synthetic challenge for workflow review.",
                NationalSupportNeeded = fixture.Support,
                OtherNotes = "Synthetic state report for presentation and workflow testing.",
                SubmittedAt = fixture.Status == ReportStatus.Draft ? null : DateTime.UtcNow,
                AcknowledgedByNationalAt = fixture.Status == ReportStatus.Acknowledged ? DateTime.UtcNow : null,
                NationalNote = fixture.Status == ReportStatus.Acknowledged ? "Synthetic national acknowledgment." : null,
                Activities = fixture.Status == ReportStatus.Draft
                    ? []
                    :
                    [
                        new StateReportActivity
                        {
                            ActivityTitle = "Synthetic state leadership workshop",
                            Objectives = "Exercise state activity reporting.",
                            Outcomes = "Demonstrate activity visibility in the national review.",
                            AttendanceCount = 42,
                            BeneficiaryCount = 120,
                            ActivityDate = DateTime.UtcNow.Date.AddDays(-7)
                        }
                    ]
            };
            db.StateReports.Add(report);
        }
    }

    private static void ApplyUnitWorkflowDates(Report report, ReportStatus status)
    {
        var now = DateTime.UtcNow;
        if (status >= ReportStatus.SubmittedToPresident)
        {
            report.SubmittedToPresidentAt = now;
        }
        if (status >= ReportStatus.SubmittedToState)
        {
            report.ApprovedByPresidentAt = now;
        }
        if (status >= ReportStatus.SubmittedToNational)
        {
            report.ApprovedByStateAt = now;
        }
        if (status == ReportStatus.Acknowledged)
        {
            report.AcknowledgedByNationalAt = now;
        }
    }

    private sealed record DemoUnit(string UnitCode, string StateName, ReportStatus Status);
}