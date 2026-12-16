namespace AMSAReportingSystem.Services;

public class TajneedApiClientOptions
{
    public const string SectionName = "TajneedApi";

    public required string BaseUrl { get; set; }

    public string ApiVersion { get; set; } = "1.0";

    public int RequestTimeoutSeconds { get; set; } = 30;
}
