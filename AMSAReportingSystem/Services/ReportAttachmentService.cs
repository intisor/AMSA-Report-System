using AMSAReportingSystem.Data;
using AMSAReportingSystem.Data.Entities;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AMSAReportingSystem.Services;

public sealed class ReportAttachmentOptions
{
    public const string SectionName = "ReportAttachments";
    public string RootPath { get; set; } = "App_Data/attachments";
    public long MaxFileSizeBytes { get; set; } = 10 * 1024 * 1024;
    public string[] AllowedContentTypes { get; set; } =
    [
        "application/pdf",
        "image/jpeg",
        "image/png",
        "application/msword",
        "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        "application/vnd.ms-excel",
        "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"
    ];
}

public sealed class ReportAttachmentService
{
    private readonly IDbContextFactory<AmsaReportingDbContext> _dbContextFactory;
    private readonly ReportAttachmentOptions _options;
    private readonly IWebHostEnvironment _environment;

    public ReportAttachmentService(
        IDbContextFactory<AmsaReportingDbContext> dbContextFactory,
        IOptions<ReportAttachmentOptions> options,
        IWebHostEnvironment environment)
    {
        _dbContextFactory = dbContextFactory;
        _options = options.Value;
        _environment = environment;
    }

    public Task UploadDepartmentAttachmentAsync(
        AuthContext user,
        int departmentReportId,
        IBrowserFile file,
        CancellationToken ct = default) =>
        UploadAsync(user, file, async db =>
        {
            var department = await db.DepartmentReports
                .Include(item => item.Report).ThenInclude(report => report.Unit)
                .SingleOrDefaultAsync(item => item.Id == departmentReportId, ct)
                ?? throw new InvalidOperationException("The selected department report no longer exists.");
            if (!CanEditUnitReport(user, department.Report))
            {
                throw new UnauthorizedAccessException("You cannot upload attachments to this unit report.");
            }
            return (departmentReportId, (int?)null);
        }, ct);

    public Task UploadStateAttachmentAsync(
        AuthContext user,
        int stateReportId,
        IBrowserFile file,
        CancellationToken ct = default) =>
        UploadAsync(user, file, async db =>
        {
            var stateReport = await db.StateReports.SingleOrDefaultAsync(item => item.Id == stateReportId, ct)
                ?? throw new InvalidOperationException("The selected state report no longer exists.");
            if (!user.IsStateGS || stateReport.Status != ReportStatus.Draft)
            {
                throw new UnauthorizedAccessException("Only the state general secretary can attach files to a draft state report.");
            }
            return ((int?)null, stateReportId);
        }, ct);

    private async Task UploadAsync(
        AuthContext user,
        IBrowserFile file,
        Func<AmsaReportingDbContext, Task<(int? DepartmentReportId, int? StateReportId)>> validate,
        CancellationToken ct)
    {
        if (file.Size <= 0 || file.Size > _options.MaxFileSizeBytes)
        {
            throw new InvalidOperationException($"Attachments must be between 1 byte and {_options.MaxFileSizeBytes / (1024 * 1024)} MB.");
        }
        if (!_options.AllowedContentTypes.Contains(file.ContentType, StringComparer.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("This file type is not allowed. Use PDF, image, Word, or Excel files.");
        }

        await using var db = await _dbContextFactory.CreateDbContextAsync(ct);
        var target = await validate(db);
        var safeName = Path.GetFileName(file.Name);
        var storedName = $"{Guid.NewGuid():N}{Path.GetExtension(safeName)}";
        var relativeDirectory = Path.Combine(_options.RootPath, user.MemberId.ToString("N"));
        var absoluteDirectory = Path.Combine(_environment.ContentRootPath, relativeDirectory);
        Directory.CreateDirectory(absoluteDirectory);
        var relativePath = Path.Combine(relativeDirectory, storedName).Replace(Path.DirectorySeparatorChar, '/');
        var absolutePath = Path.Combine(_environment.ContentRootPath, relativePath.Replace('/', Path.DirectorySeparatorChar));

        try
        {
            await using (var source = file.OpenReadStream(_options.MaxFileSizeBytes))
            await using (var destination = File.Create(absolutePath))
            {
                await source.CopyToAsync(destination, ct);
            }

            if (target.StateReportId.HasValue)
            {
                db.StateReportAttachments.Add(new StateReportAttachment
                {
                    StateReportId = target.StateReportId.Value,
                    FileName = safeName,
                    FilePath = relativePath,
                    FileType = file.ContentType,
                    FileSizeBytes = file.Size,
                    UploadedByMemberId = user.MemberId
                });
            }
            else
            {
                db.ReportAttachments.Add(new ReportAttachment
                {
                    DepartmentReportId = target.DepartmentReportId!.Value,
                    FileName = safeName,
                    FilePath = relativePath,
                    FileType = file.ContentType,
                    FileSizeBytes = file.Size,
                    UploadedByMemberId = user.MemberId
                });
            }
            await db.SaveChangesAsync(ct);
        }
        catch
        {
            if (File.Exists(absolutePath))
            {
                File.Delete(absolutePath);
            }
            throw;
        }
    }

    private static bool CanEditUnitReport(AuthContext user, Report report) =>
        (user.IsUnitPresident || user.IsDepartmentOfficer) &&
        string.Equals(report.Unit.TajneedUnitCode, user.UnitCode, StringComparison.OrdinalIgnoreCase) &&
        report.Status is ReportStatus.Draft or ReportStatus.RejectedByPresident or ReportStatus.RejectedByState;
}