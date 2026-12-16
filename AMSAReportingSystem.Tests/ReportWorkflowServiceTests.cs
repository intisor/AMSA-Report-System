using AMSAReportingSystem.Data;
using AMSAReportingSystem.Data.Entities;
using AMSAReportingSystem.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Xunit;

namespace AMSAReportingSystem.Tests;

public class ReportWorkflowServiceTests
{
    [Fact]
    public async Task AutomaticCycleProvisioningCreatesCurrentAndNextMonthWithConfiguredDeadline()
    {
        var factory = new TestDbContextFactory();
        await using (var setup = factory.CreateDbContext())
        {
            await setup.Database.EnsureCreatedAsync();
        }

        var service = new ReportWorkflowService(factory, Options.Create(new ReportingCycleAutomationOptions
        {
            MonthsAhead = 1,
            DeadlineDaysAfterPeriod = 5
        }));
        var today = new DateTime(2026, 11, 30, 0, 0, 0, DateTimeKind.Utc);

        await service.EnsureAutomaticCyclesAsync(today);
        await service.EnsureAutomaticCyclesAsync(today);

        await using var db = factory.CreateDbContext();
        var cycles = await db.ReportingCycles.OrderBy(item => item.StartDate).ToListAsync();
        Assert.Equal(2, cycles.Count);
        Assert.Equal("November 2026", cycles[0].CycleMonth);
        Assert.Equal(new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc), cycles[0].StartDate);
        Assert.Equal(new DateTime(2026, 11, 30, 0, 0, 0, DateTimeKind.Utc), cycles[0].EndDate);
        Assert.Equal(new DateTime(2026, 12, 5, 0, 0, 0, DateTimeKind.Utc), cycles[0].SubmissionDeadline);
        Assert.Equal("December 2026", cycles[1].CycleMonth);
        Assert.Equal(new DateTime(2027, 1, 5, 0, 0, 0, DateTimeKind.Utc), cycles[1].SubmissionDeadline);
    }

    [Fact]
    public async Task AutomaticCycleProvisioningLocksExpiredCyclesAndLeavesDeadlineDayOpen()
    {
        var factory = new TestDbContextFactory();
        await using (var setup = factory.CreateDbContext())
        {
            await setup.Database.EnsureCreatedAsync();
            setup.ReportingCycles.AddRange(
                new ReportingCycle
                {
                    CycleMonth = "October 2026",
                    StartDate = new DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc),
                    EndDate = new DateTime(2026, 10, 31, 0, 0, 0, DateTimeKind.Utc),
                    SubmissionDeadline = new DateTime(2026, 11, 5, 0, 0, 0, DateTimeKind.Utc)
                },
                new ReportingCycle
                {
                    CycleMonth = "November 2026",
                    StartDate = new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc),
                    EndDate = new DateTime(2026, 11, 30, 0, 0, 0, DateTimeKind.Utc),
                    SubmissionDeadline = new DateTime(2026, 12, 5, 0, 0, 0, DateTimeKind.Utc)
                });
            await setup.SaveChangesAsync();
        }

        var service = new ReportWorkflowService(factory);
        var deadlineDay = new DateTime(2026, 11, 5, 0, 0, 0, DateTimeKind.Utc);
        await service.EnsureAutomaticCyclesAsync(deadlineDay);

        await using var db = factory.CreateDbContext();
        var expiredCycle = await db.ReportingCycles.SingleAsync(item => item.CycleMonth == "October 2026");
        var currentCycle = await db.ReportingCycles.SingleAsync(item => item.CycleMonth == "November 2026");
        Assert.False(expiredCycle.IsLocked);
        Assert.False(currentCycle.IsLocked);

        await service.EnsureAutomaticCyclesAsync(deadlineDay.AddDays(1));
        await using var afterDeadlineDb = factory.CreateDbContext();
        expiredCycle = await afterDeadlineDb.ReportingCycles.SingleAsync(item => item.CycleMonth == "October 2026");
        Assert.True(expiredCycle.IsLocked);
    }

    [Fact]
    public async Task AutomaticCycleProvisioningCanBeDisabled()
    {
        var factory = new TestDbContextFactory();
        await using (var setup = factory.CreateDbContext())
        {
            await setup.Database.EnsureCreatedAsync();
        }

        var service = new ReportWorkflowService(factory, Options.Create(new ReportingCycleAutomationOptions
        {
            Enabled = false
        }));
        await service.EnsureAutomaticCyclesAsync(DateTime.UtcNow.Date);

        await using var db = factory.CreateDbContext();
        Assert.Empty(await db.ReportingCycles.ToListAsync());
    }

    [Fact]
    public async Task LoadingCyclesAutomaticallyProvidesCurrentAndNextCycle()
    {
        var factory = new TestDbContextFactory();
        await using (var setup = factory.CreateDbContext())
        {
            await setup.Database.EnsureCreatedAsync();
        }

        var service = new ReportWorkflowService(factory);
        var cycles = await service.GetCyclesAsync();
        var today = DateTime.UtcNow.Date;
        var currentMonth = today.ToString("MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture);
        var nextMonth = today.AddMonths(1).ToString("MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture);

        Assert.Equal(2, cycles.Count);
        Assert.Contains(cycles, cycle => cycle.CycleMonth == currentMonth);
        Assert.Contains(cycles, cycle => cycle.CycleMonth == nextMonth);
    }

    [Fact]
    public async Task StateGeneralSecretaryCanSubmitStateReportAndNationalCanAcknowledgeIt()
    {
        var factory = new TestDbContextFactory();
        await using (var setup = factory.CreateDbContext())
        {
            await setup.Database.EnsureCreatedAsync();
        }

        var service = new ReportWorkflowService(factory);
        var nationalLeader = CreateUser("General Secretary:National");
        var today = DateTime.UtcNow.Date;
        var cycle = await service.CreateCycleAsync(nationalLeader, new ReportingCycleInput
        {
            CycleMonth = "State report workflow",
            StartDate = today,
            EndDate = today,
            SubmissionDeadline = today.AddDays(10)
        });
        var stateGs = CreateUser("General Secretary:State");
        var report = await service.GetOrCreateStateReportAsync(stateGs, cycle.Id);
        var input = await service.GetStateReportInputAsync(stateGs, report.Id);
        input.UnitPresidentsAttended = 8;
        input.TotalUnitPresidents = 10;
        input.UnitPerformanceRating = 80;
        input.NationalSupportNeeded = "Training materials";
        input.Activities.Add(new StateReportActivityInput
        {
            ActivityTitle = "Leadership workshop",
            Objectives = "Build planning skills",
            Outcomes = "Unit plans completed",
            AttendanceCount = 25,
            BeneficiaryCount = 18,
            ActivityDate = today
        });

        await service.SaveStateReportAsync(stateGs, input, submit: true);

        var statePresident = CreateUser("President:State");
        var awaitingStatePresident = Assert.Single(await service.GetStateReportsAsync(statePresident, cycle.Id));
        Assert.Equal(ReportStatus.SubmittedToPresident, awaitingStatePresident.Status);

        await service.ReviewStateReportAsync(statePresident, awaitingStatePresident.Id, approve: true, "Approved by state president.");

        var submitted = Assert.Single(await service.GetStateReportsAsync(nationalLeader, cycle.Id));
        Assert.Equal(ReportStatus.SubmittedToNational, submitted.Status);
        Assert.Equal(8, submitted.UnitPresidentsAttended);
        Assert.Equal("Training materials", submitted.NationalSupportNeeded);
        Assert.Equal("Leadership workshop", Assert.Single(submitted.Activities).ActivityTitle);

        await service.AcknowledgeStateReportAsync(nationalLeader, submitted.Id, "Received.");

        var acknowledged = Assert.Single(await service.GetStateReportsAsync(stateGs, cycle.Id));
        Assert.Equal(ReportStatus.Acknowledged, acknowledged.Status);
        Assert.Equal("Received.", acknowledged.NationalNote);
        Assert.Equal(3, acknowledged.ActivityLogs.Count);
    }

    [Fact]
    public async Task StateReportWritesAreRestrictedToStateGeneralSecretaryAndOwnState()
    {
        var factory = new TestDbContextFactory();
        await using (var setup = factory.CreateDbContext())
        {
            await setup.Database.EnsureCreatedAsync();
        }

        var service = new ReportWorkflowService(factory);
        var today = DateTime.UtcNow.Date;
        var cycle = await service.CreateCycleAsync(CreateUser("Admin:National"), new ReportingCycleInput
        {
            CycleMonth = "State report scope",
            StartDate = today,
            EndDate = today,
            SubmissionDeadline = today.AddDays(10)
        });
        var owner = CreateUser("General Secretary:State");
        var report = await service.GetOrCreateStateReportAsync(owner, cycle.Id);
        var input = await service.GetStateReportInputAsync(owner, report.Id);
        var otherStateGs = CreateUser("General Secretary:State");
        otherStateGs.StateName = "Lagos";

        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => service.GetStateReportInputAsync(otherStateGs, report.Id));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => service.GetOrCreateStateReportAsync(CreateUser("President:State"), cycle.Id));
        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
        {
            input.UnitPresidentsAttended = 11;
            input.TotalUnitPresidents = 10;
            await service.SaveStateReportAsync(owner, input, submit: false);
        });
    }

    [Fact]
    public async Task AllNineDepartmentsCanSubmitAndReportAdvancesThroughScopedReviewChain()
    {
        var factory = new TestDbContextFactory();
        await using (var setup = factory.CreateDbContext())
        {
            await setup.Database.EnsureCreatedAsync();
        }

        var service = new ReportWorkflowService(factory);
        var cycle = await service.CreateCycleAsync(
            CreateUser("General Secretary:National"),
            new ReportingCycleInput
            {
                CycleMonth = "November 2026",
                StartDate = DateTime.UtcNow.Date,
                EndDate = DateTime.UtcNow.Date,
                SubmissionDeadline = DateTime.UtcNow.Date.AddDays(10)
            });
        var unitOfficer = CreateUser("Taleem/Tarbiyyah:Unit");
        var report = await service.GetOrCreateUnitReportAsync(unitOfficer, cycle.Id);

        Assert.Equal(9, report.DepartmentReports.Count);

        foreach (var (role, department) in DepartmentRoles)
        {
            var officer = CreateUser(role);
            var input = await service.GetDepartmentInputAsync(officer, report.Id, department);
            PopulateValidSubmission(input);
            if (department == DepartmentType.Taleem)
            {
                await service.SaveDepartmentAsync(officer, input, submit: false);
                input = await service.GetDepartmentInputAsync(officer, report.Id, department);
                Assert.Equal(80, input.AverageAttendanceCount);
            }

            await service.SaveDepartmentAsync(officer, input, submit: true);
        }

        var submittedReports = await service.GetReportsAsync(unitOfficer, cycle.Id);
        var submitted = Assert.Single(submittedReports);
        Assert.Equal(ReportStatus.SubmittedToPresident, submitted.Status);
        Assert.All(submitted.DepartmentReports, item => Assert.True(item.IsSubmitted));

        var anotherUnitPresident = CreateUser("President:Unit", unitCode: "OTHER-UNIT");
        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => service.ReviewReportAsync(anotherUnitPresident, report.Id, approve: true, notes: null));

        await service.ReviewReportAsync(
            CreateUser("President:Unit"),
            report.Id,
            approve: false,
            notes: "Please correct the submitted figures.");
        var returned = Assert.Single(await service.GetReportsAsync(unitOfficer, cycle.Id));
        Assert.Equal(ReportStatus.RejectedByPresident, returned.Status);
        Assert.All(returned.DepartmentReports, item => Assert.False(item.IsSubmitted));

        foreach (var (role, department) in DepartmentRoles)
        {
            var officer = CreateUser(role);
            var input = await service.GetDepartmentInputAsync(officer, report.Id, department);
            await service.SaveDepartmentAsync(officer, input, submit: true);
        }

        await service.ReviewReportAsync(
            CreateUser("President:Unit"),
            report.Id,
            approve: true,
            notes: "Unit review complete.");
        var outOfStateReviewer = CreateUser("General Secretary:State");
        outOfStateReviewer.StateName = "Lagos";
        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => service.ReviewReportAsync(outOfStateReviewer, report.Id, approve: true, notes: "Out of scope."));
        await service.ReviewReportAsync(
            CreateUser("General Secretary:State"),
            report.Id,
            approve: true,
            notes: "State review complete.");
        await service.ReviewReportAsync(
            CreateUser("General Secretary:National"),
            report.Id,
            approve: true,
            notes: "Received.");

        var acknowledged = Assert.Single(await service.GetReportsAsync(
            CreateUser("General Secretary:National"),
            cycle.Id));
        Assert.Equal(ReportStatus.Acknowledged, acknowledged.Status);
        Assert.Equal(23, acknowledged.ActivityLogs.Count);
    }

    [Fact]
    public async Task DepartmentOfficerCannotEditAnotherDepartment()
    {
        var factory = new TestDbContextFactory();
        await using (var setup = factory.CreateDbContext())
        {
            await setup.Database.EnsureCreatedAsync();
        }

        var service = new ReportWorkflowService(factory);
        var cycle = await service.CreateCycleAsync(
            CreateUser("Admin:National"),
            new ReportingCycleInput
            {
                CycleMonth = "November 2026",
                StartDate = DateTime.UtcNow.Date,
                EndDate = DateTime.UtcNow.Date,
                SubmissionDeadline = DateTime.UtcNow.Date.AddDays(10)
            });
        var officer = CreateUser("Health:Unit");
        var report = await service.GetOrCreateUnitReportAsync(officer, cycle.Id);
        var input = new DepartmentReportInput
        {
            ReportId = report.Id,
            Department = DepartmentType.Finance,
            DuesCollected = 100,
            ExpectedDuesAmount = 100
        };

        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => service.SaveDepartmentAsync(officer, input, submit: false));
    }

    [Fact]
    public async Task StateRoleDoesNotExpandAUnitDepartmentEditorsWriteScope()
    {
        var factory = new TestDbContextFactory();
        await using (var setup = factory.CreateDbContext())
        {
            await setup.Database.EnsureCreatedAsync();
        }

        var service = new ReportWorkflowService(factory);
        var cycle = await service.CreateCycleAsync(
            CreateUser("Admin:National"),
            new ReportingCycleInput
            {
                CycleMonth = "November 2026",
                StartDate = DateTime.UtcNow.Date,
                EndDate = DateTime.UtcNow.Date,
                SubmissionDeadline = DateTime.UtcNow.Date.AddDays(10)
            });
        var owner = CreateUser("Health:Unit");
        var report = await service.GetOrCreateUnitReportAsync(owner, cycle.Id);
        var combinedRoleUser = CreateUser("Health:Unit", unitCode: "OTHER-UNIT");
        combinedRoleUser.Roles.Add("General Secretary:State");

        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => service.GetDepartmentInputAsync(combinedRoleUser, report.Id, DepartmentType.Health));
    }

    [Fact]
    public async Task UnitCannotCreateReportBeforeCycleOpens()
    {
        var factory = new TestDbContextFactory();
        await using (var setup = factory.CreateDbContext())
        {
            await setup.Database.EnsureCreatedAsync();
        }

        var service = new ReportWorkflowService(factory);
        var cycleStart = DateTime.UtcNow.Date.AddDays(1);
        var cycle = await service.CreateCycleAsync(
            CreateUser("Admin:National"),
            new ReportingCycleInput
            {
                CycleMonth = "Future cycle",
                StartDate = cycleStart,
                EndDate = cycleStart.AddDays(5),
                SubmissionDeadline = cycleStart.AddDays(10)
            });

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.GetOrCreateUnitReportAsync(CreateUser("Taleem/Tarbiyyah:Unit"), cycle.Id));
    }

    [Fact]
    public async Task ExpiredCycleCannotBeUnlocked()
    {
        var factory = new TestDbContextFactory();
        await using (var setup = factory.CreateDbContext())
        {
            await setup.Database.EnsureCreatedAsync();
        }

        var service = new ReportWorkflowService(factory);
        var nationalLeader = CreateUser("Admin:National");
        var today = DateTime.UtcNow.Date;
        var cycle = await service.CreateCycleAsync(
            nationalLeader,
            new ReportingCycleInput
            {
                CycleMonth = "Expired cycle",
                StartDate = today.AddDays(-3),
                EndDate = today.AddDays(-2),
                SubmissionDeadline = today.AddDays(-1)
            });
        await service.SetCycleLockedAsync(nationalLeader, cycle.Id, isLocked: true);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.SetCycleLockedAsync(nationalLeader, cycle.Id, isLocked: false));
    }

    [Theory]
    [InlineData("Abuja", "FCT", "UNIABUJA")]
    [InlineData("AkwaIbom", "Akwa Ibom", "AKWA-UNIT")]
    [InlineData("CrossRiver", "Cross River", "CROSS-UNIT")]
    public async Task TajneedStateNamesMapToReportingStateNames(
        string tajneedState,
        string reportingState,
        string unitCode)
    {
        var factory = new TestDbContextFactory();
        await using (var setup = factory.CreateDbContext())
        {
            await setup.Database.EnsureCreatedAsync();
        }

        var service = new ReportWorkflowService(factory);
        var cycle = await service.CreateCycleAsync(
            CreateUser("Admin:National"),
            new ReportingCycleInput
            {
                CycleMonth = "State mapping",
                StartDate = DateTime.UtcNow.Date,
                EndDate = DateTime.UtcNow.Date,
                SubmissionDeadline = DateTime.UtcNow.Date.AddDays(10)
            });
        var unitOfficer = CreateUser("Taleem/Tarbiyyah:Unit", unitCode);
        unitOfficer.StateName = tajneedState;
        var report = await service.GetOrCreateUnitReportAsync(unitOfficer, cycle.Id);

        var reports = await service.GetReportsAsync(unitOfficer, cycle.Id);

        Assert.Equal(reportingState, Assert.Single(reports).Unit.State.Name);

        await using (var update = factory.CreateDbContext())
        {
            var storedReport = await update.Reports.SingleAsync(item => item.Id == report.Id);
            storedReport.Status = ReportStatus.SubmittedToState;
            await update.SaveChangesAsync();
        }

        var stateReviewer = CreateUser("General Secretary:State");
        stateReviewer.StateName = tajneedState;
        await service.ReviewReportAsync(stateReviewer, report.Id, approve: true, notes: "State review complete.");
        var reviewed = Assert.Single(await service.GetReportsAsync(stateReviewer, cycle.Id));
        Assert.Equal(ReportStatus.SubmittedToNational, reviewed.Status);
    }

    private static readonly (string Role, DepartmentType Department)[] DepartmentRoles =
    [
        ("Taleem/Tarbiyyah:Unit", DepartmentType.Taleem),
        ("Tabligh:Unit", DepartmentType.Tabligh),
        ("Welfare Secretary:Unit", DepartmentType.Welfare),
        ("Sport:Unit", DepartmentType.Sport),
        ("Financial Secretary:Unit", DepartmentType.Finance),
        ("Health:Unit", DepartmentType.Health),
        ("Secondary School Coordinator:Unit", DepartmentType.SecondarySchool),
        ("Tajneed:Unit", DepartmentType.Tajneed),
        ("Publicity:Unit", DepartmentType.General)
    ];

    private static void PopulateValidSubmission(DepartmentReportInput input)
    {
        switch (input.Department)
        {
            case DepartmentType.Taleem:
                input.AverageAttendanceCount = 80;
                input.TotalMemberCount = 100;
                input.SessionsOrganized = 4;
                input.SessionDurationMinutes = 30;
                input.MonthlyTestCount = 1;
                break;
            case DepartmentType.Tabligh:
                input.ActivitiesDetail = "On-campus outreach";
                input.HasOnCampusActivity = true;
                break;
            case DepartmentType.Welfare:
                input.ProgramCount = 2;
                input.ParticipantCount = 20;
                input.ActivitiesWithDates = "Community support program";
                break;
            case DepartmentType.Sport:
                input.GamesPlayed = "Football";
                input.MemberParticipantCount = 80;
                input.NonMemberParticipantCount = 5;
                input.SportTotalMemberCount = 100;
                break;
            case DepartmentType.Finance:
                input.DuesCollected = 100;
                input.ExpectedDuesAmount = 100;
                break;
            case DepartmentType.Health:
                input.HealthActivitiesWithDates = "Health awareness event";
                break;
            case DepartmentType.SecondarySchool:
                input.AttendedJamaatMeeting = true;
                break;
            case DepartmentType.Tajneed:
                input.HasAccurateTajneed = true;
                break;
            case DepartmentType.General:
                input.OtherActivities = "Monthly unit activities";
                break;
        }
    }

    private static AuthContext CreateUser(string role, string unitCode = "ALHIKMAH") => new()
    {
        MemberId = Guid.NewGuid(),
        MemberNo = Guid.NewGuid().ToString("N"),
        FirstName = "Test",
        LastName = "Member",
        Email = "test@example.test",
        UnitCode = unitCode,
        StateName = "Kwara",
        AccessToken = "access-token",
        RefreshToken = "refresh-token",
        TokenExpiry = DateTime.UtcNow.AddMinutes(10),
        Roles = [role],
        Permissions = []
    };

    private sealed class TestDbContextFactory : IDbContextFactory<AmsaReportingDbContext>
    {
        private readonly DbContextOptions<AmsaReportingDbContext> _options =
            new DbContextOptionsBuilder<AmsaReportingDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options;

        public AmsaReportingDbContext CreateDbContext() => new(_options);

        public Task<AmsaReportingDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(CreateDbContext());
    }
}
