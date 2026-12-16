using AMSAReportingSystem.Data;
using AMSAReportingSystem.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using System.Globalization;

namespace AMSAReportingSystem.Services;

public sealed class ReportWorkflowService
{
    private readonly IDbContextFactory<AmsaReportingDbContext> _dbContextFactory;
    private readonly ReportingCycleAutomationOptions _cycleAutomationOptions;

    public ReportWorkflowService(IDbContextFactory<AmsaReportingDbContext> dbContextFactory)
        : this(dbContextFactory, Options.Create(new ReportingCycleAutomationOptions()))
    {
    }

    public ReportWorkflowService(
        IDbContextFactory<AmsaReportingDbContext> dbContextFactory,
        IOptions<ReportingCycleAutomationOptions> cycleAutomationOptions)
    {
        _dbContextFactory = dbContextFactory;
        _cycleAutomationOptions = cycleAutomationOptions.Value;
    }

    public async Task<IReadOnlyList<ReportingCycle>> GetCyclesAsync(CancellationToken ct = default)
    {
        await EnsureAutomaticCyclesAsync(DateTime.UtcNow.Date, ct);
        await using var db = await _dbContextFactory.CreateDbContextAsync(ct);
        return await db.ReportingCycles
            .AsNoTracking()
            .OrderByDescending(cycle => cycle.StartDate)
            .ToListAsync(ct);
    }

    public async Task EnsureAutomaticCyclesAsync(DateTime utcDate, CancellationToken ct = default)
    {
        if (!_cycleAutomationOptions.Enabled)
        {
            return;
        }

        var today = DateTime.SpecifyKind(utcDate.Date, DateTimeKind.Utc);
        await using var db = await _dbContextFactory.CreateDbContextAsync(ct);

        for (var monthOffset = 0; monthOffset <= _cycleAutomationOptions.MonthsAhead; monthOffset++)
        {
            var startDate = new DateTime(today.Year, today.Month, 1, 0, 0, 0, DateTimeKind.Utc)
                .AddMonths(monthOffset);
            var cycleMonth = startDate.ToString("MMMM yyyy", CultureInfo.InvariantCulture);
            if (await db.ReportingCycles.AnyAsync(cycle => cycle.CycleMonth == cycleMonth, ct))
            {
                continue;
            }

            var endDate = startDate.AddMonths(1).AddDays(-1);
            var cycle = new ReportingCycle
            {
                CycleMonth = cycleMonth,
                StartDate = startDate,
                EndDate = endDate,
                SubmissionDeadline = endDate.AddDays(_cycleAutomationOptions.DeadlineDaysAfterPeriod)
            };
            db.ReportingCycles.Add(cycle);
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException)
            {
                db.Entry(cycle).State = EntityState.Detached;
                if (!await db.ReportingCycles.AnyAsync(item => item.CycleMonth == cycleMonth, ct))
                {
                    throw;
                }
            }
        }

        var expiredCycles = await db.ReportingCycles
            .Where(cycle => !cycle.IsLocked && cycle.SubmissionDeadline < today)
            .ToListAsync(ct);
        foreach (var cycle in expiredCycles)
        {
            cycle.IsLocked = true;
            cycle.UpdatedAt = DateTime.UtcNow;
        }

        if (expiredCycles.Count > 0)
        {
            await db.SaveChangesAsync(ct);
        }
    }

    public async Task<ReportingCycle> CreateCycleAsync(
        AuthContext user,
        ReportingCycleInput input,
        CancellationToken ct = default)
    {
        RequireNationalLeadership(user);
        var cycleMonth = input.CycleMonth?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(cycleMonth) ||
            input.StartDate.Date > input.EndDate.Date ||
            input.EndDate.Date > input.SubmissionDeadline.Date)
        {
            throw new InvalidOperationException(
                "Choose a cycle name and dates in the order: start, end, submission deadline.");
        }

        await using var db = await _dbContextFactory.CreateDbContextAsync(ct);
        if (await db.ReportingCycles.AnyAsync(cycle => cycle.CycleMonth == cycleMonth, ct))
        {
            throw new InvalidOperationException("A reporting cycle with that name already exists.");
        }

        var cycle = new ReportingCycle
        {
            CycleMonth = cycleMonth,
            StartDate = DateTime.SpecifyKind(input.StartDate.Date, DateTimeKind.Utc),
            EndDate = DateTime.SpecifyKind(input.EndDate.Date, DateTimeKind.Utc),
            SubmissionDeadline = DateTime.SpecifyKind(input.SubmissionDeadline.Date, DateTimeKind.Utc)
        };
        db.ReportingCycles.Add(cycle);
        await db.SaveChangesAsync(ct);
        return cycle;
    }

    public async Task SetCycleLockedAsync(
        AuthContext user,
        int cycleId,
        bool isLocked,
        CancellationToken ct = default)
    {
        RequireNationalLeadership(user);
        await using var db = await _dbContextFactory.CreateDbContextAsync(ct);
        var cycle = await db.ReportingCycles.SingleOrDefaultAsync(item => item.Id == cycleId, ct)
            ?? throw new InvalidOperationException("The selected reporting cycle no longer exists.");

        if (!isLocked && DateTime.UtcNow.Date > cycle.SubmissionDeadline.Date)
        {
            throw new InvalidOperationException(
                "The submission deadline has passed; an expired cycle cannot be reopened.");
        }

        cycle.IsLocked = isLocked;
        cycle.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<Report>> GetReportsAsync(
        AuthContext user,
        int cycleId,
        CancellationToken ct = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(ct);
        var query = WithReportDetails(db.Reports.AsNoTracking())
            .Where(report => report.CycleId == cycleId);

        if (user.IsNationalLeadership)
        {
            return await query.OrderBy(report => report.Unit.Name).ToListAsync(ct);
        }

        if (user.IsStateGS || user.IsStatePresident)
        {
            var stateId = await GetStateIdAsync(db, user.StateName, ct);
            return await query
                .Where(report => report.Unit.StateId == stateId)
                .OrderBy(report => report.Unit.Name)
                .ToListAsync(ct);
        }

        if (user.IsUnitPresident || user.IsDepartmentOfficer)
        {
            RequireUnitCode(user);
            return await query
                .Where(report => report.Unit.TajneedUnitCode == user.UnitCode)
                .ToListAsync(ct);
        }

        throw new UnauthorizedAccessException("Your Tajneed role cannot view reporting data.");
    }

    public async Task<IReadOnlyList<StateReport>> GetStateReportsAsync(
        AuthContext user,
        int cycleId,
        CancellationToken ct = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(ct);
        var query = db.StateReports.AsNoTracking()
            .AsSplitQuery()
            .Include(report => report.State)
            .Include(report => report.Cycle)
            .Include(report => report.Activities)
            .Include(report => report.Attachments)
            .Include(report => report.ActivityLogs)
            .Where(report => report.CycleId == cycleId);

        if (user.IsNationalLeadership)
        {
            return await query.OrderBy(report => report.State.Name).ToListAsync(ct);
        }

        if (user.IsStateGS || user.IsStatePresident)
        {
            var stateId = await GetStateIdAsync(db, user.StateName, ct);
            return await query.Where(report => report.StateId == stateId).ToListAsync(ct);
        }

        throw new UnauthorizedAccessException("Your Tajneed role cannot view state reports.");
    }

    public async Task<StateReport> GetOrCreateStateReportAsync(
        AuthContext user,
        int cycleId,
        CancellationToken ct = default)
    {
        RequireStateGeneralSecretary(user);
        await using var db = await _dbContextFactory.CreateDbContextAsync(ct);
        var cycle = await db.ReportingCycles.SingleOrDefaultAsync(item => item.Id == cycleId, ct)
            ?? throw new InvalidOperationException("The selected reporting cycle no longer exists.");
        var stateId = await GetStateIdAsync(db, user.StateName, ct);
        var report = await db.StateReports
            .Include(item => item.State)
            .Include(item => item.Cycle)
            .Include(item => item.Activities)
            .Include(item => item.Attachments)
            .SingleOrDefaultAsync(item => item.StateId == stateId && item.CycleId == cycleId, ct);
        if (report is not null)
        {
            return report;
        }

        EnsureCycleAcceptsSubmissions(cycle);
        report = new StateReport { StateId = stateId, CycleId = cycleId };
        db.StateReports.Add(report);
        await db.SaveChangesAsync(ct);
        return report;
    }

    public async Task<StateReportInput> GetStateReportInputAsync(
        AuthContext user,
        int stateReportId,
        CancellationToken ct = default)
    {
        RequireStateGeneralSecretary(user);
        await using var db = await _dbContextFactory.CreateDbContextAsync(ct);
        var report = await db.StateReports.AsNoTracking()
            .Include(item => item.State)
            .Include(item => item.Activities)
            .SingleOrDefaultAsync(item => item.Id == stateReportId, ct)
            ?? throw new InvalidOperationException("The selected state report no longer exists.");
        EnsureStateReportScope(user, report.State);
        return StateReportInput.From(report);
    }

    public async Task SaveStateReportAsync(
        AuthContext user,
        StateReportInput input,
        bool submit,
        CancellationToken ct = default)
    {
        RequireStateGeneralSecretary(user);
        ValidateStateReportInput(input);
        await using var db = await _dbContextFactory.CreateDbContextAsync(ct);
        var report = await db.StateReports
            .Include(item => item.State)
            .Include(item => item.Cycle)
            .Include(item => item.Activities)
            .SingleOrDefaultAsync(item => item.Id == input.StateReportId, ct)
            ?? throw new InvalidOperationException("The selected state report no longer exists.");
        EnsureStateReportScope(user, report.State);
        EnsureCycleAcceptsSubmissions(report.Cycle);
        if (report.Status != ReportStatus.Draft)
        {
            throw new InvalidOperationException("This state report is already in the review workflow and cannot be changed.");
        }

        report.UnitPresidentsAttended = input.UnitPresidentsAttended;
        report.TotalUnitPresidents = input.TotalUnitPresidents;
        report.UnitPerformanceRating = input.UnitPerformanceRating;
        report.UnitImprovementPlan = NormalizeNote(input.UnitImprovementPlan);
        report.ChallengesFaced = NormalizeNote(input.ChallengesFaced);
        report.NationalSupportNeeded = NormalizeNote(input.NationalSupportNeeded);
        report.OtherNotes = NormalizeNote(input.OtherNotes);
        report.Activities.Clear();
        foreach (var activity in input.Activities)
        {
            report.Activities.Add(new StateReportActivity
            {
                ActivityTitle = activity.ActivityTitle.Trim(),
                Objectives = NormalizeNote(activity.Objectives),
                Outcomes = NormalizeNote(activity.Outcomes),
                AttendanceCount = activity.AttendanceCount,
                BeneficiaryCount = activity.BeneficiaryCount,
                ActivityDate = activity.ActivityDate
            });
        }

        if (submit)
        {
            report.Status = ReportStatus.SubmittedToPresident;
            report.SubmittedAt = DateTime.UtcNow;
            report.SubmittedByMemberId = user.MemberId;
        }
        report.UpdatedAt = DateTime.UtcNow;
        db.StateReportActivityLogs.Add(new StateReportActivityLog
        {
            StateReport = report,
            ActionByMemberId = user.MemberId,
            Action = submit ? "SubmittedToStatePresident" : "DraftSaved"
        });
        await db.SaveChangesAsync(ct);
    }

    public async Task ReviewStateReportAsync(
        AuthContext user,
        int stateReportId,
        bool approve,
        string? notes,
        CancellationToken ct = default)
    {
        if (!user.IsStatePresident)
        {
            throw new UnauthorizedAccessException("A state president role is required to review state reports.");
        }
        if (notes?.Trim().Length > 1000)
        {
            throw new InvalidOperationException("State president notes cannot exceed 1000 characters.");
        }

        await using var db = await _dbContextFactory.CreateDbContextAsync(ct);
        var report = await db.StateReports.SingleOrDefaultAsync(item => item.Id == stateReportId, ct)
            ?? throw new InvalidOperationException("The selected state report no longer exists.");
        var state = await db.States.SingleAsync(item => item.Id == report.StateId, ct);
        EnsureStateReportScope(user, state);
        if (report.Status != ReportStatus.SubmittedToPresident)
        {
            throw new InvalidOperationException("Only state reports awaiting state president review can be reviewed.");
        }

        var now = DateTime.UtcNow;
        report.PresidentialNote = NormalizeNote(notes);
        report.ApprovedByPresidentAt = approve ? now : null;
        report.ApprovedByPresidentMemberId = approve ? user.MemberId : null;
        report.Status = approve ? ReportStatus.SubmittedToNational : ReportStatus.RejectedByPresident;
        report.UpdatedAt = now;
        db.StateReportActivityLogs.Add(new StateReportActivityLog
        {
            StateReportId = report.Id,
            ActionByMemberId = user.MemberId,
            Action = approve ? "StatePresidentApproved" : "StatePresidentReturned",
            Notes = report.PresidentialNote,
            ActionAt = now
        });
        await db.SaveChangesAsync(ct);
    }

    public async Task AcknowledgeStateReportAsync(
        AuthContext user,
        int stateReportId,
        string? notes,
        CancellationToken ct = default)
    {
        RequireNationalLeadership(user);
        if (notes?.Trim().Length > 1000)
        {
            throw new InvalidOperationException("National notes cannot exceed 1000 characters.");
        }

        await using var db = await _dbContextFactory.CreateDbContextAsync(ct);
        var report = await db.StateReports.SingleOrDefaultAsync(item => item.Id == stateReportId, ct)
            ?? throw new InvalidOperationException("The selected state report no longer exists.");
        if (report.Status != ReportStatus.SubmittedToNational)
        {
            throw new InvalidOperationException("Only submitted state reports can be acknowledged.");
        }

        var now = DateTime.UtcNow;
        report.Status = ReportStatus.Acknowledged;
        report.NationalNote = NormalizeNote(notes);
        report.AcknowledgedByNationalAt = now;
        report.AcknowledgedByNationalMemberId = user.MemberId;
        report.UpdatedAt = now;
        db.StateReportActivityLogs.Add(new StateReportActivityLog
        {
            StateReportId = report.Id,
            ActionByMemberId = user.MemberId,
            Action = "Acknowledged",
            Notes = report.NationalNote,
            ActionAt = now
        });
        await db.SaveChangesAsync(ct);
    }

    public async Task<Report> GetOrCreateUnitReportAsync(
        AuthContext user,
        int cycleId,
        CancellationToken ct = default)
    {
        if (!user.IsDepartmentOfficer && !user.IsUnitPresident)
        {
            throw new UnauthorizedAccessException("A Unit department role is required to open a unit report.");
        }

        RequireUnitCode(user);
        await using var db = await _dbContextFactory.CreateDbContextAsync(ct);
        var cycle = await db.ReportingCycles.SingleOrDefaultAsync(item => item.Id == cycleId, ct)
            ?? throw new InvalidOperationException("The selected reporting cycle no longer exists.");

        var stateId = await GetStateIdAsync(db, user.StateName, ct);
        var unitCode = user.UnitCode.Trim();
        var unit = await db.Units.SingleOrDefaultAsync(item => item.TajneedUnitCode == unitCode, ct);
        if (unit is null)
        {
            EnsureCycleAcceptsSubmissions(cycle);
            unit = new Unit
            {
                TajneedUnitCode = unitCode,
                Name = unitCode,
                StateId = stateId,
                LegacyAmsaDbUnitId = 0,
                PresidentName = string.Empty
            };
            db.Units.Add(unit);
            await db.SaveChangesAsync(ct);
        }
        else if (unit.StateId != stateId)
        {
            throw new UnauthorizedAccessException(
                "The Tajneed unit code is associated with a different state than your profile.");
        }

        var report = await db.Reports.SingleOrDefaultAsync(
            item => item.UnitId == unit.Id && item.CycleId == cycleId,
            ct);
        if (report is null)
        {
            EnsureCycleAcceptsSubmissions(cycle);
            report = new Report
            {
                UnitId = unit.Id,
                CycleId = cycleId,
                DepartmentReports = Enum.GetValues<DepartmentType>()
                    .Select(department => new DepartmentReport { Department = department })
                    .ToList()
            };
            db.Reports.Add(report);
            await db.SaveChangesAsync(ct);
        }

        return report;
    }

    public async Task<DepartmentReportInput> GetDepartmentInputAsync(
        AuthContext user,
        int reportId,
        DepartmentType department,
        CancellationToken ct = default)
    {
        if (!CanEditDepartment(user, department))
        {
            throw new UnauthorizedAccessException("Your Tajneed role cannot edit this department report.");
        }

        await using var db = await _dbContextFactory.CreateDbContextAsync(ct);
        var report = await WithReportDetails(db.Reports.AsNoTracking())
            .SingleOrDefaultAsync(item => item.Id == reportId, ct)
            ?? throw new InvalidOperationException("The selected report no longer exists.");
        EnsureDepartmentEditScope(user, report);
        var item = report.DepartmentReports.SingleOrDefault(entry => entry.Department == department)
            ?? throw new InvalidOperationException("The department report is missing from this reporting cycle.");

        return DepartmentReportInput.From(item);
    }

    public async Task SaveDepartmentAsync(
        AuthContext user,
        DepartmentReportInput input,
        bool submit,
        CancellationToken ct = default)
    {
        if (!CanEditDepartment(user, input.Department))
        {
            throw new UnauthorizedAccessException("Your Tajneed role cannot edit this department report.");
        }

        ValidateDepartmentInput(input, submit);
        await using var db = await _dbContextFactory.CreateDbContextAsync(ct);
        var report = await WithReportDetails(db.Reports)
            .SingleOrDefaultAsync(item => item.Id == input.ReportId, ct)
            ?? throw new InvalidOperationException("The selected report no longer exists.");
        EnsureDepartmentEditScope(user, report);
        EnsureCycleAcceptsSubmissions(report.Cycle);
        if (report.Status is not (ReportStatus.Draft or ReportStatus.RejectedByPresident or ReportStatus.RejectedByState))
        {
            throw new InvalidOperationException("This report is already in the review workflow and cannot be changed.");
        }

        var departmentReport = report.DepartmentReports.SingleOrDefault(
            item => item.Department == input.Department)
            ?? throw new InvalidOperationException("The department report is missing from this reporting cycle.");

        ApplyDepartmentInput(departmentReport, input);
        departmentReport.IsSubmitted = submit;
        departmentReport.SubmittedAt = submit ? DateTime.UtcNow : null;
        departmentReport.SubmittedByMemberId = submit ? user.MemberId : null;
        departmentReport.UpdatedAt = DateTime.UtcNow;
        departmentReport.IsCompliant = IsDepartmentCompliant(departmentReport);

        if (report.DepartmentReports.All(item => item.IsSubmitted))
        {
            report.Status = ReportStatus.SubmittedToPresident;
            report.SubmittedToPresidentAt = DateTime.UtcNow;
            report.SubmittedByMemberId = user.MemberId;
        }

        report.IsCompliant = report.DepartmentReports.All(item => item.IsSubmitted && item.IsCompliant);
        report.UpdatedAt = DateTime.UtcNow;
        db.ReportActivityLogs.Add(new ReportActivityLog
        {
            Report = report,
            ActionByMemberId = user.MemberId,
            Action = submit
                ? $"DepartmentSubmitted:{input.Department}"
                : $"DepartmentDraftSaved:{input.Department}"
        });
        await db.SaveChangesAsync(ct);
    }

    public async Task ReviewReportAsync(
        AuthContext user,
        int reportId,
        bool approve,
        string? notes,
        CancellationToken ct = default)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync(ct);
        var report = await db.Reports
            .Include(item => item.Unit)
            .ThenInclude(unit => unit.State)
            .SingleOrDefaultAsync(item => item.Id == reportId, ct)
            ?? throw new InvalidOperationException("The selected report no longer exists.");

        var action = GetReviewAction(user, report, approve, notes);
        var now = DateTime.UtcNow;
        switch (action)
        {
            case ReviewAction.PresidentApproved:
                report.ApprovedByPresidentAt = now;
                report.ApprovedByPresidentMemberId = user.MemberId;
                report.PresidentialNotes = NormalizeNote(notes);
                report.Status = ReportStatus.SubmittedToState;
                break;
            case ReviewAction.PresidentRejected:
                report.PresidentialNotes = NormalizeNote(notes);
                report.Status = ReportStatus.RejectedByPresident;
                ResetDepartmentSubmissions(report, db);
                break;
            case ReviewAction.StateApproved:
                report.ApprovedByStateAt = now;
                report.ApprovedByStateMemberId = user.MemberId;
                report.StateNotes = NormalizeNote(notes);
                report.Status = ReportStatus.SubmittedToNational;
                break;
            case ReviewAction.StateRejected:
                report.StateNotes = NormalizeNote(notes);
                report.Status = ReportStatus.RejectedByState;
                ResetDepartmentSubmissions(report, db);
                break;
            case ReviewAction.NationalAcknowledged:
                report.AcknowledgedByNationalAt = now;
                report.AcknowledgedByNationalMemberId = user.MemberId;
                report.NationalNotes = NormalizeNote(notes);
                report.Status = ReportStatus.Acknowledged;
                break;
            default:
                throw new InvalidOperationException("The requested review action is not valid.");
        }

        report.UpdatedAt = now;
        db.ReportActivityLogs.Add(new ReportActivityLog
        {
            ReportId = report.Id,
            ActionByMemberId = user.MemberId,
            Action = action.ToString(),
            Notes = NormalizeNote(notes),
            ActionAt = now
        });
        await db.SaveChangesAsync(ct);
    }

    private static IQueryable<Report> WithReportDetails(IQueryable<Report> query) =>
        query.AsSplitQuery()
            .Include(report => report.Unit).ThenInclude(unit => unit.State)
            .Include(report => report.Cycle)
            .Include(report => report.DepartmentReports).ThenInclude(item => item.Attachments)
            .Include(report => report.DepartmentReports).ThenInclude(item => item.TaleemReport)
            .Include(report => report.DepartmentReports).ThenInclude(item => item.TablighReport)
            .Include(report => report.DepartmentReports).ThenInclude(item => item.WelfareReport)
            .Include(report => report.DepartmentReports).ThenInclude(item => item.SportReport)
            .Include(report => report.DepartmentReports).ThenInclude(item => item.FinanceReport)
            .Include(report => report.DepartmentReports).ThenInclude(item => item.HealthReport)
            .Include(report => report.DepartmentReports).ThenInclude(item => item.SecondarySchoolReport)
            .Include(report => report.DepartmentReports).ThenInclude(item => item.TajneedReport)
            .Include(report => report.DepartmentReports).ThenInclude(item => item.GeneralReport)
            .Include(report => report.ActivityLogs);

    private static async Task<int> GetStateIdAsync(
        AmsaReportingDbContext db,
        string stateName,
        CancellationToken ct)
    {
        var normalizedName = NormalizeStateName(stateName);
        var states = await db.States.AsNoTracking().ToListAsync(ct);
        var state = states.FirstOrDefault(item =>
            NormalizeStateName(item.Name) == normalizedName ||
            NormalizeStateName(item.Abbreviation) == normalizedName);
        return state?.Id
            ?? throw new InvalidOperationException(
                $"The Tajneed profile state '{stateName}' is not mapped in the reporting database.");
    }

    private static bool StateMatches(State state, string stateName)
    {
        var normalizedName = NormalizeStateName(stateName);
        return NormalizeStateName(state.Name) == normalizedName ||
               NormalizeStateName(state.Abbreviation) == normalizedName;
    }

    private static string NormalizeStateName(string stateName)
    {
        var normalizedName = new string(stateName.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
        return normalizedName is "ABUJA" or "FEDERALCAPITALTERRITORY"
            ? "FCT"
            : normalizedName;
    }

    private static void EnsureDepartmentEditScope(AuthContext user, Report report)
    {
        RequireUnitCode(user);
        if (!string.Equals(report.Unit.TajneedUnitCode, user.UnitCode, StringComparison.OrdinalIgnoreCase))
        {
            throw new UnauthorizedAccessException("Department reports can only be edited for your Tajneed unit.");
        }
    }

    private static void EnsureCycleAcceptsSubmissions(ReportingCycle cycle)
    {
        var today = DateTime.UtcNow.Date;
        if (cycle.IsLocked || today < cycle.StartDate.Date || today > cycle.SubmissionDeadline.Date)
        {
            throw new InvalidOperationException(
                "This reporting cycle is locked, not yet open, or past its submission deadline.");
        }
    }

    private static bool CanEditDepartment(AuthContext user, DepartmentType department) =>
        user.GetDepartmentAssignments().Contains(department) || user.IsUnitPresident;

    private static void RequireUnitCode(AuthContext user)
    {
        if (string.IsNullOrWhiteSpace(user.UnitCode))
        {
            throw new InvalidOperationException("Your Tajneed profile does not include a unit code.");
        }
    }

    private static void RequireNationalLeadership(AuthContext user)
    {
        if (!user.IsNationalLeadership)
        {
            throw new UnauthorizedAccessException("National leadership access is required for cycle management.");
        }
    }

    private static void RequireStateGeneralSecretary(AuthContext user)
    {
        if (!user.IsStateGS)
        {
            throw new UnauthorizedAccessException("State General Secretary access is required to edit state reports.");
        }
    }

    private static void EnsureStateReportScope(AuthContext user, State state)
    {
        if (!StateMatches(state, user.StateName))
        {
            throw new UnauthorizedAccessException("You can only access state reports for your Tajneed state.");
        }
    }

    private static void ValidateStateReportInput(StateReportInput input)
    {
        if (input.UnitPresidentsAttended < 0 || input.TotalUnitPresidents < 0 ||
            input.UnitPresidentsAttended > input.TotalUnitPresidents)
        {
            throw new InvalidOperationException("Attendance counts must be non-negative and attended cannot exceed total.");
        }
        if (input.UnitPerformanceRating is < 0 or > 100)
        {
            throw new InvalidOperationException("Unit performance rating must be between 0 and 100.");
        }
        if (input.UnitImprovementPlan?.Length > 2000 || input.ChallengesFaced?.Length > 2000 ||
            input.NationalSupportNeeded?.Length > 2000 || input.OtherNotes?.Length > 2000)
        {
            throw new InvalidOperationException("State report notes cannot exceed 2000 characters.");
        }
        if (input.Activities.Any(activity =>
            string.IsNullOrWhiteSpace(activity.ActivityTitle) || activity.ActivityTitle.Trim().Length > 300 ||
            activity.Objectives?.Length > 1000 || activity.Outcomes?.Length > 1000 ||
            activity.AttendanceCount < 0 || activity.BeneficiaryCount < 0))
        {
            throw new InvalidOperationException("Each activity needs a title of 300 characters or fewer and non-negative counts.");
        }
    }

    private static ReviewAction GetReviewAction(
        AuthContext user,
        Report report,
        bool approve,
        string? notes)
    {
        if (notes?.Trim().Length > 1000)
        {
            throw new InvalidOperationException("Review notes cannot exceed 1000 characters.");
        }

        if (!approve && string.IsNullOrWhiteSpace(notes))
        {
            throw new InvalidOperationException("Enter a reason before returning a report for changes.");
        }

        if (user.IsUnitPresident &&
            report.Status == ReportStatus.SubmittedToPresident &&
            string.Equals(
                report.Unit.TajneedUnitCode,
                user.UnitCode,
                StringComparison.OrdinalIgnoreCase))
        {
            return approve ? ReviewAction.PresidentApproved : ReviewAction.PresidentRejected;
        }

        if ((user.IsStateGS || user.IsStatePresident) &&
            report.Status == ReportStatus.SubmittedToState &&
            StateMatches(report.Unit.State, user.StateName))
        {
            return approve ? ReviewAction.StateApproved : ReviewAction.StateRejected;
        }

        if (user.IsNationalLeadership && approve && report.Status == ReportStatus.SubmittedToNational)
        {
            return ReviewAction.NationalAcknowledged;
        }

        throw new UnauthorizedAccessException("Your Tajneed role cannot perform this review action.");
    }

    private static void ResetDepartmentSubmissions(Report report, AmsaReportingDbContext db)
    {
        var departments = db.Entry(report).Collection(item => item.DepartmentReports);
        if (!departments.IsLoaded)
        {
            departments.Load();
        }

        foreach (var department in report.DepartmentReports)
        {
            department.IsSubmitted = false;
            department.SubmittedAt = null;
            department.SubmittedByMemberId = null;
        }

        report.IsCompliant = false;
    }

    private static string? NormalizeNote(string? notes) =>
        string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();

    private static void ValidateDepartmentInput(DepartmentReportInput input, bool submit)
    {
        var counts = new[]
        {
            input.AverageAttendanceCount, input.TotalMemberCount, input.SessionsOrganized,
            input.SessionDurationMinutes, input.MonthlyTestCount, input.AttendanceCount,
            input.ProgramCount, input.ParticipantCount, input.MemberParticipantCount,
            input.NonMemberParticipantCount, input.SportTotalMemberCount,
            input.HealthBeneficiaryCount
        };
        if (counts.Any(value => value < 0) ||
            input.DuesCollected < 0 ||
            input.ExpectedDuesAmount < 0)
        {
            throw new InvalidOperationException("Report counts and amounts cannot be negative.");
        }

        if (!submit)
        {
            return;
        }

        var hasRequiredData = input.Department switch
        {
            DepartmentType.Taleem =>
                input.AverageAttendanceCount.HasValue &&
                input.TotalMemberCount.HasValue &&
                input.SessionsOrganized.HasValue &&
                input.SessionDurationMinutes.HasValue &&
                input.MonthlyTestCount.HasValue &&
                (input.TotalMemberCount == 0 ||                 (long)input.AverageAttendanceCount.Value * 100 / input.TotalMemberCount.Value >= 75 ||
                 !string.IsNullOrWhiteSpace(input.AttendanceBelowThresholdReason)),
            DepartmentType.Tabligh => !string.IsNullOrWhiteSpace(input.ActivitiesDetail),
            DepartmentType.Welfare =>
                input.ProgramCount.HasValue &&
                input.ParticipantCount.HasValue &&
                !string.IsNullOrWhiteSpace(input.ActivitiesWithDates),
            DepartmentType.Sport =>
                input.MemberParticipantCount.HasValue &&
                input.NonMemberParticipantCount.HasValue &&
                input.SportTotalMemberCount.HasValue &&
                !string.IsNullOrWhiteSpace(input.GamesPlayed),
            DepartmentType.Finance =>
                input.DuesCollected.HasValue &&
                input.ExpectedDuesAmount.HasValue &&
                (input.DuesCollected >= input.ExpectedDuesAmount ||
                 !string.IsNullOrWhiteSpace(input.DefaultersReason)),
            DepartmentType.Health => !string.IsNullOrWhiteSpace(input.HealthActivitiesWithDates),
            DepartmentType.SecondarySchool =>
                input.AttendedJamaatMeeting ||
                !string.IsNullOrWhiteSpace(input.ParentSupportEfforts) ||
                !string.IsNullOrWhiteSpace(input.JambiteParticipation),
            DepartmentType.Tajneed =>
                (input.HasAccurateTajneed ||
                 !string.IsNullOrWhiteSpace(input.ImprovementEfforts) ||
                 !string.IsNullOrWhiteSpace(input.AccuracyPlans)),
            DepartmentType.General =>
                !string.IsNullOrWhiteSpace(input.ChallengesFaced) ||
                !string.IsNullOrWhiteSpace(input.OtherActivities) ||
                !string.IsNullOrWhiteSpace(input.Notes),
            _ => false
        };
        if (!hasRequiredData)
        {
            throw new InvalidOperationException(
                $"Complete the required {input.Department} fields before submitting.");
        }
    }

    private static void ApplyDepartmentInput(DepartmentReport target, DepartmentReportInput input)
    {
        switch (input.Department)
        {
            case DepartmentType.Taleem:
                var taleem = target.TaleemReport ??= new TaleemReport();
                taleem.AverageAttendanceCount = input.AverageAttendanceCount ?? 0;
                taleem.TotalMemberCount = input.TotalMemberCount ?? 0;
                taleem.AttendanceBelowThresholdReason = input.AttendanceBelowThresholdReason;
                taleem.SessionsOrganized = input.SessionsOrganized ?? 0;
                taleem.SessionDurationMinutes = input.SessionDurationMinutes ?? 0;
                taleem.MonthlyTestCount = input.MonthlyTestCount ?? 0;
                taleem.Notes = input.Notes;
                taleem.UpdatedAt = DateTime.UtcNow;
                break;
            case DepartmentType.Tabligh:
                var tabligh = target.TablighReport ??= new TablighReport();
                tabligh.ActivitiesDetail = input.ActivitiesDetail;
                tabligh.Purpose = input.Purpose;
                tabligh.AttendanceCount = input.AttendanceCount ?? 0;
                tabligh.Beneficiaries = input.Beneficiaries;
                tabligh.HasOnCampusActivity = input.HasOnCampusActivity;
                tabligh.Notes = input.Notes;
                tabligh.UpdatedAt = DateTime.UtcNow;
                break;
            case DepartmentType.Welfare:
                var welfare = target.WelfareReport ??= new WelfareReport();
                welfare.ProgramCount = input.ProgramCount ?? 0;
                welfare.ParticipantCount = input.ParticipantCount ?? 0;
                welfare.ActivitiesWithDates = input.ActivitiesWithDates;
                welfare.BriefReport = input.BriefReport;
                welfare.Notes = input.Notes;
                welfare.UpdatedAt = DateTime.UtcNow;
                break;
            case DepartmentType.Sport:
                var sport = target.SportReport ??= new SportReport();
                sport.GamesPlayed = input.GamesPlayed;
                sport.MemberParticipantCount = input.MemberParticipantCount ?? 0;
                sport.NonMemberParticipantCount = input.NonMemberParticipantCount ?? 0;
                sport.TotalMemberCount = input.SportTotalMemberCount ?? 0;
                sport.Notes = input.Notes;
                sport.UpdatedAt = DateTime.UtcNow;
                break;
            case DepartmentType.Finance:
                var finance = target.FinanceReport ??= new FinanceReport();
                finance.DuesCollected = input.DuesCollected ?? 0;
                finance.ExpectedDuesAmount = input.ExpectedDuesAmount ?? 0;
                finance.DefaultersReason = input.DefaultersReason;
                finance.Notes = input.Notes;
                finance.UpdatedAt = DateTime.UtcNow;
                break;
            case DepartmentType.Health:
                var health = target.HealthReport ??= new HealthReport();
                health.ActivitiesWithDates = input.HealthActivitiesWithDates;
                health.BeneficiaryCount = input.HealthBeneficiaryCount ?? 0;
                health.Notes = input.Notes;
                health.UpdatedAt = DateTime.UtcNow;
                break;
            case DepartmentType.SecondarySchool:
                var secondarySchool = target.SecondarySchoolReport ??= new SecondarySchoolReport();
                secondarySchool.AttendedJamaatMeeting = input.AttendedJamaatMeeting;
                secondarySchool.ParentSupportEfforts = input.ParentSupportEfforts;
                secondarySchool.JambiteParticipation = input.JambiteParticipation;
                secondarySchool.Notes = input.Notes;
                secondarySchool.UpdatedAt = DateTime.UtcNow;
                break;
            case DepartmentType.Tajneed:
                var tajneed = target.TajneedReport ??= new TajneedReport();
                tajneed.HasAccurateTajneed = input.HasAccurateTajneed;
                tajneed.ImprovementEfforts = input.ImprovementEfforts;
                tajneed.AccuracyPlans = input.AccuracyPlans;
                tajneed.Notes = input.Notes;
                tajneed.UpdatedAt = DateTime.UtcNow;
                break;
            case DepartmentType.General:
                var general = target.GeneralReport ??= new GeneralReport();
                general.ChallengesFaced = input.ChallengesFaced;
                general.OtherActivities = input.OtherActivities;
                general.Notes = input.Notes;
                general.UpdatedAt = DateTime.UtcNow;
                break;
        }
    }

    private static bool IsDepartmentCompliant(DepartmentReport item) =>
        item.Department switch
        {
            DepartmentType.Taleem => item.TaleemReport?.IsOverallCompliant ?? false,
            DepartmentType.Tabligh => item.TablighReport?.IsCompliant ?? false,
            DepartmentType.Welfare => item.WelfareReport?.IsCompliant ?? false,
            DepartmentType.Sport => item.SportReport?.IsAttendanceCompliant ?? false,
            DepartmentType.Finance => item.FinanceReport?.IsFullyCollected ?? false,
            DepartmentType.Health => item.HealthReport is not null,
            DepartmentType.SecondarySchool => item.SecondarySchoolReport is not null,
            DepartmentType.Tajneed => item.TajneedReport is not null,
            DepartmentType.General => item.GeneralReport is not null,
            _ => false
        };

    private enum ReviewAction
    {
        PresidentApproved,
        PresidentRejected,
        StateApproved,
        StateRejected,
        NationalAcknowledged
    }
}

public sealed class ReportingCycleInput
{
    public string CycleMonth { get; set; } = string.Empty;
    public DateTime StartDate { get; set; } = DateTime.UtcNow.Date;
    public DateTime EndDate { get; set; } = DateTime.UtcNow.Date;
    public DateTime SubmissionDeadline { get; set; } = DateTime.UtcNow.Date;
}

public sealed class DepartmentReportInput
{
    public int ReportId { get; set; }
    public DepartmentType Department { get; set; }
    public int? AverageAttendanceCount { get; set; }
    public int? TotalMemberCount { get; set; }
    public string? AttendanceBelowThresholdReason { get; set; }
    public int? SessionsOrganized { get; set; }
    public int? SessionDurationMinutes { get; set; }
    public int? MonthlyTestCount { get; set; }
    public string? ActivitiesDetail { get; set; }
    public string? Purpose { get; set; }
    public int? AttendanceCount { get; set; }
    public string? Beneficiaries { get; set; }
    public bool HasOnCampusActivity { get; set; }
    public int? ProgramCount { get; set; }
    public int? ParticipantCount { get; set; }
    public string? ActivitiesWithDates { get; set; }
    public string? BriefReport { get; set; }
    public string? GamesPlayed { get; set; }
    public int? MemberParticipantCount { get; set; }
    public int? NonMemberParticipantCount { get; set; }
    public int? SportTotalMemberCount { get; set; }
    public decimal? DuesCollected { get; set; }
    public decimal? ExpectedDuesAmount { get; set; }
    public string? DefaultersReason { get; set; }
    public string? HealthActivitiesWithDates { get; set; }
    public int? HealthBeneficiaryCount { get; set; }
    public bool AttendedJamaatMeeting { get; set; }
    public string? ParentSupportEfforts { get; set; }
    public string? JambiteParticipation { get; set; }
    public bool HasAccurateTajneed { get; set; }
    public string? ImprovementEfforts { get; set; }
    public string? AccuracyPlans { get; set; }
    public string? ChallengesFaced { get; set; }
    public string? OtherActivities { get; set; }
    public string? Notes { get; set; }

    public static DepartmentReportInput From(DepartmentReport item)
    {
        var input = new DepartmentReportInput { ReportId = item.ReportId, Department = item.Department };
        switch (item.Department)
        {
            case DepartmentType.Taleem when item.TaleemReport is { } report:
                input.AverageAttendanceCount = report.AverageAttendanceCount;
                input.TotalMemberCount = report.TotalMemberCount;
                input.AttendanceBelowThresholdReason = report.AttendanceBelowThresholdReason;
                input.SessionsOrganized = report.SessionsOrganized;
                input.SessionDurationMinutes = report.SessionDurationMinutes;
                input.MonthlyTestCount = report.MonthlyTestCount;
                input.Notes = report.Notes;
                break;
            case DepartmentType.Tabligh when item.TablighReport is { } report:
                input.ActivitiesDetail = report.ActivitiesDetail;
                input.Purpose = report.Purpose;
                input.AttendanceCount = report.AttendanceCount;
                input.Beneficiaries = report.Beneficiaries;
                input.HasOnCampusActivity = report.HasOnCampusActivity;
                input.Notes = report.Notes;
                break;
            case DepartmentType.Welfare when item.WelfareReport is { } report:
                input.ProgramCount = report.ProgramCount;
                input.ParticipantCount = report.ParticipantCount;
                input.ActivitiesWithDates = report.ActivitiesWithDates;
                input.BriefReport = report.BriefReport;
                input.Notes = report.Notes;
                break;
            case DepartmentType.Sport when item.SportReport is { } report:
                input.GamesPlayed = report.GamesPlayed;
                input.MemberParticipantCount = report.MemberParticipantCount;
                input.NonMemberParticipantCount = report.NonMemberParticipantCount;
                input.SportTotalMemberCount = report.TotalMemberCount;
                input.Notes = report.Notes;
                break;
            case DepartmentType.Finance when item.FinanceReport is { } report:
                input.DuesCollected = report.DuesCollected;
                input.ExpectedDuesAmount = report.ExpectedDuesAmount;
                input.DefaultersReason = report.DefaultersReason;
                input.Notes = report.Notes;
                break;
            case DepartmentType.Health when item.HealthReport is { } report:
                input.HealthActivitiesWithDates = report.ActivitiesWithDates;
                input.HealthBeneficiaryCount = report.BeneficiaryCount;
                input.Notes = report.Notes;
                break;
            case DepartmentType.SecondarySchool when item.SecondarySchoolReport is { } report:
                input.AttendedJamaatMeeting = report.AttendedJamaatMeeting;
                input.ParentSupportEfforts = report.ParentSupportEfforts;
                input.JambiteParticipation = report.JambiteParticipation;
                input.Notes = report.Notes;
                break;
            case DepartmentType.Tajneed when item.TajneedReport is { } report:
                input.HasAccurateTajneed = report.HasAccurateTajneed;
                input.ImprovementEfforts = report.ImprovementEfforts;
                input.AccuracyPlans = report.AccuracyPlans;
                input.Notes = report.Notes;
                break;
            case DepartmentType.General when item.GeneralReport is { } report:
                input.ChallengesFaced = report.ChallengesFaced;
                input.OtherActivities = report.OtherActivities;
                input.Notes = report.Notes;
                break;
        }

        return input;
    }
}

public sealed record DepartmentReportSaveRequest(DepartmentReportInput Input, bool Submit);

public sealed class StateReportInput
{
    public int StateReportId { get; set; }
    public int UnitPresidentsAttended { get; set; }
    public int TotalUnitPresidents { get; set; }
    public int? UnitPerformanceRating { get; set; }
    public string? UnitImprovementPlan { get; set; }
    public string? ChallengesFaced { get; set; }
    public string? NationalSupportNeeded { get; set; }
    public string? OtherNotes { get; set; }
    public List<StateReportActivityInput> Activities { get; set; } = [];

    public static StateReportInput From(StateReport report) => new()
    {
        StateReportId = report.Id,
        UnitPresidentsAttended = report.UnitPresidentsAttended,
        TotalUnitPresidents = report.TotalUnitPresidents,
        UnitPerformanceRating = report.UnitPerformanceRating,
        UnitImprovementPlan = report.UnitImprovementPlan,
        ChallengesFaced = report.ChallengesFaced,
        NationalSupportNeeded = report.NationalSupportNeeded,
        OtherNotes = report.OtherNotes,
        Activities = report.Activities.Select(activity => new StateReportActivityInput
        {
            ActivityTitle = activity.ActivityTitle,
            Objectives = activity.Objectives,
            Outcomes = activity.Outcomes,
            AttendanceCount = activity.AttendanceCount,
            BeneficiaryCount = activity.BeneficiaryCount,
            ActivityDate = activity.ActivityDate
        }).ToList()
    };
}

public sealed class StateReportActivityInput
{
    public string ActivityTitle { get; set; } = string.Empty;
    public string? Objectives { get; set; }
    public string? Outcomes { get; set; }
    public int? AttendanceCount { get; set; }
    public int? BeneficiaryCount { get; set; }
    public DateTime? ActivityDate { get; set; }
}
