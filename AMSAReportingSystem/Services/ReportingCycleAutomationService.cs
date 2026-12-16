using Microsoft.Extensions.Options;

namespace AMSAReportingSystem.Services;

public sealed class ReportingCycleAutomationOptions
{
    public const string SectionName = "ReportingCycleAutomation";

    public bool Enabled { get; set; } = true;
    public int MonthsAhead { get; set; } = 1;
    public int DeadlineDaysAfterPeriod { get; set; } = 5;
    public int CheckIntervalHours { get; set; } = 12;
}

public sealed class ReportingCycleAutomationService(
    IServiceScopeFactory scopeFactory,
    IOptions<ReportingCycleAutomationOptions> options,
    ILogger<ReportingCycleAutomationService> logger) : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory = scopeFactory;
    private readonly ReportingCycleAutomationOptions _options = options.Value;
    private readonly ILogger<ReportingCycleAutomationService> _logger = logger;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Enabled)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = _scopeFactory.CreateAsyncScope();
                var workflow = scope.ServiceProvider.GetRequiredService<ReportWorkflowService>();
                await workflow.EnsureAutomaticCyclesAsync(DateTime.UtcNow.Date, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Automatic reporting-cycle provisioning failed; it will retry later.");
            }

            try
            {
                await Task.Delay(TimeSpan.FromHours(_options.CheckIntervalHours), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }
}