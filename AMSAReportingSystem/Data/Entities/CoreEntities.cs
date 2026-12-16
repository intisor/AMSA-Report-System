namespace AMSAReportingSystem.Data.Entities;

/// <summary>
/// Represents a reporting cycle (monthly reporting period)
/// </summary>
public class ReportingCycle
{
    public int Id { get; set; }
    public string CycleMonth { get; set; } = string.Empty; // "January 2025"
    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }
    public DateTime SubmissionDeadline { get; set; }
    public bool IsLocked { get; set; }
    public DateTime? ReminderSentAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    // Navigation properties
    public ICollection<Report> Reports { get; set; } = new List<Report>();
    public ICollection<StateReport> StateReports { get; set; } = new List<StateReport>();
    public ICollection<Notification> Notifications { get; set; } = new List<Notification>();
}

/// <summary>
/// Represents a Nigerian state
/// </summary>
public class State
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty; // "Kwara", "Lagos", etc.
    public string Abbreviation { get; set; } = string.Empty; // "KWR", "LGS", etc.
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    // Navigation properties
    public ICollection<Unit> Units { get; set; } = new List<Unit>();
    public ICollection<StateReport> StateReports { get; set; } = new List<StateReport>();
}

/// <summary>
/// Represents an AMSA unit (local mosque/center)
/// </summary>
public class Unit
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty; // "Ilorin Unit", "Lagos Unit", etc.
    public int StateId { get; set; }
    public string? TajneedUnitCode { get; set; }
    public int LegacyAmsaDbUnitId { get; set; }
    public string PresidentName { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    // Foreign keys
    public State State { get; set; } = null!;

    // Navigation properties
    public ICollection<Report> Reports { get; set; } = new List<Report>();
}

/// <summary>
/// Represents a unit's monthly report (encompasses all 9 departments)
/// </summary>
public class Report
{
    public int Id { get; set; }
    public int UnitId { get; set; }
    public int CycleId { get; set; }
    public ReportStatus Status { get; set; } = ReportStatus.Draft;
    public bool IsCompliant { get; set; }
    
    // Submission tracking
    public DateTime? SubmittedToPresidentAt { get; set; }
    public int? LegacySubmittedByMemberId { get; set; }
    public Guid? SubmittedByMemberId { get; set; }
    
    // Presidential approval
    public DateTime? ApprovedByPresidentAt { get; set; }
    public int? LegacyApprovedByPresidentMemberId { get; set; }
    public Guid? ApprovedByPresidentMemberId { get; set; }
    public string? PresidentialNotes { get; set; }
    
    // State GS approval
    public DateTime? ApprovedByStateAt { get; set; }
    public int? LegacyApprovedByStateMemberId { get; set; }
    public Guid? ApprovedByStateMemberId { get; set; }
    public string? StateNotes { get; set; }
    
    // National acknowledgment
    public DateTime? AcknowledgedByNationalAt { get; set; }
    public int? LegacyAcknowledgedByNationalMemberId { get; set; }
    public Guid? AcknowledgedByNationalMemberId { get; set; }
    public string? NationalNotes { get; set; }
    
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    // Foreign keys
    public Unit Unit { get; set; } = null!;
    public ReportingCycle Cycle { get; set; } = null!;

    // Navigation properties
    public ICollection<DepartmentReport> DepartmentReports { get; set; } = new List<DepartmentReport>();
    public ICollection<ReportActivityLog> ActivityLogs { get; set; } = new List<ReportActivityLog>();
    public ICollection<Notification> Notifications { get; set; } = new List<Notification>();
}

/// <summary>
/// Tracks submission status and data for each of the 9 departments per unit per cycle
/// </summary>
public class DepartmentReport
{
    public int Id { get; set; }
    public int ReportId { get; set; }
    public DepartmentType Department { get; set; }
    public bool IsSubmitted { get; set; } = false;
    public bool IsCompliant { get; set; } = false;
    public DateTime? SubmittedAt { get; set; }
    public int? LegacySubmittedByMemberId { get; set; }
    public Guid? SubmittedByMemberId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    // Foreign keys
    public Report Report { get; set; } = null!;

    // Navigation properties
    public TaleemReport? TaleemReport { get; set; }
    public TablighReport? TablighReport { get; set; }
    public WelfareReport? WelfareReport { get; set; }
    public SportReport? SportReport { get; set; }
    public FinanceReport? FinanceReport { get; set; }
    public HealthReport? HealthReport { get; set; }
    public SecondarySchoolReport? SecondarySchoolReport { get; set; }
    public TajneedReport? TajneedReport { get; set; }
    public GeneralReport? GeneralReport { get; set; }
    public ICollection<ReportAttachment> Attachments { get; set; } = new List<ReportAttachment>();
}
