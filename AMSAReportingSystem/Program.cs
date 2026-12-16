using AMSAReportingSystem.Client.Pages;
using AMSAReportingSystem.Components;
using AMSAReportingSystem.Data;
using AMSAReportingSystem.Services;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddRazorComponents()
	.AddInteractiveServerComponents()
	.AddInteractiveWebAssemblyComponents();

var reportingConnectionString = builder.Configuration.GetConnectionString("AmsaReportingDb");
if (string.IsNullOrWhiteSpace(reportingConnectionString))
	throw new InvalidOperationException(
		"ConnectionStrings:AmsaReportingDb is required. Configure it for the current environment.");

// Create short-lived contexts for Blazor event handlers and service operations.
builder.Services.AddDbContextFactory<AmsaReportingDbContext>(options =>
	options.UseSqlServer(reportingConnectionString));
builder.Services.AddScoped<ReportWorkflowService>();
builder.Services.AddScoped<ReportAttachmentService>();
builder.Services
	.AddOptions<ReportAttachmentOptions>()
	.Bind(builder.Configuration.GetSection(ReportAttachmentOptions.SectionName))
	.Validate(options => options.MaxFileSizeBytes is > 0 and <= 50 * 1024 * 1024,
		"ReportAttachments:MaxFileSizeBytes must be between 1 byte and 50 MB.")
	.ValidateOnStart();
builder.Services.AddScoped<SyntheticReportingDataSeeder>();
builder.Services
	.AddOptions<ReportingCycleAutomationOptions>()
	.Bind(builder.Configuration.GetSection(ReportingCycleAutomationOptions.SectionName))
	.Validate(options => options.MonthsAhead is >= 0 and <= 12,
		"ReportingCycleAutomation:MonthsAhead must be between 0 and 12.")
	.Validate(options => options.DeadlineDaysAfterPeriod is >= 0 and <= 30,
		"ReportingCycleAutomation:DeadlineDaysAfterPeriod must be between 0 and 30.")
	.Validate(options => options.CheckIntervalHours is >= 1 and <= 24,
		"ReportingCycleAutomation:CheckIntervalHours must be between 1 and 24.")
	.ValidateOnStart();
builder.Services.AddHostedService<ReportingCycleAutomationService>();

// Configure AMSA API client options
builder.Services
	.AddOptions<TajneedApiClientOptions>()
	.Bind(builder.Configuration.GetSection(TajneedApiClientOptions.SectionName))
	.Validate(options => Uri.TryCreate(options.BaseUrl, UriKind.Absolute, out var baseUri) &&
		(baseUri.Scheme == Uri.UriSchemeHttps ||
		 (builder.Environment.IsDevelopment() && baseUri.Scheme == Uri.UriSchemeHttp)),
		"TajneedApi:BaseUrl must be an absolute HTTPS URL, or HTTP for Development only.")
	.Validate(options => !string.IsNullOrWhiteSpace(options.ApiVersion) &&
		!options.ApiVersion.StartsWith('v'),
		"TajneedApi:ApiVersion must be a version number such as 1.0.")
	.Validate(options => options.RequestTimeoutSeconds > 0,
		"TajneedApi:RequestTimeoutSeconds must be greater than zero.")
	.ValidateOnStart();

// Add typed HttpClient for Tajneed API
builder.Services.AddHttpClient<ITajneedApiClient, TajneedApiClient>((serviceProvider, client) =>
	{
		var options = serviceProvider.GetRequiredService<IOptions<TajneedApiClientOptions>>();
	client.BaseAddress = new Uri($"{options.Value.BaseUrl.TrimEnd('/')}/");
		client.Timeout = TimeSpan.FromSeconds(options.Value.RequestTimeoutSeconds);
	});

// Add authentication services
builder.Services.AddScoped<TajneedAuthService>();
builder.Services.AddScoped<AuthenticationStateProvider, AmsaAuthStateProvider>();
builder.Services.AddAuthorizationCore();

var app = builder.Build();

if (app.Environment.IsDevelopment() &&
	app.Configuration.GetValue<bool>("SyntheticReportingData:Enabled"))
{
	using var scope = app.Services.CreateScope();
	await scope.ServiceProvider.GetRequiredService<SyntheticReportingDataSeeder>().SeedAsync();
}

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
	app.UseWebAssemblyDebugging();
}
else
{
	app.UseExceptionHandler("/Error", createScopeForErrors: true);
	// The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
	app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();

app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<App>()
	.AddInteractiveServerRenderMode()
	.AddInteractiveWebAssemblyRenderMode()
	.AddAdditionalAssemblies(typeof(AMSAReportingSystem.Client._Imports).Assembly);

app.Run();
