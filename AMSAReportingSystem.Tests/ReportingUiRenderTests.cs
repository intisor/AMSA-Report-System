using AMSAReportingSystem.Components.Pages;
using AMSAReportingSystem.Data;
using AMSAReportingSystem.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace AMSAReportingSystem.Tests;

public class ReportingUiRenderTests
{
    [Fact]
    public async Task LoginPageRendersTajneedMemberNumberAndPasswordFields()
    {
        var services = CreateServices();
        await using var serviceProvider = services.BuildServiceProvider();
        await using var renderer = new HtmlRenderer(
            serviceProvider,
            serviceProvider.GetRequiredService<Microsoft.Extensions.Logging.ILoggerFactory>());

        var component = await renderer.Dispatcher.InvokeAsync(
            () => renderer.RenderComponentAsync<Login>());
        var markup = await renderer.Dispatcher.InvokeAsync(component.ToHtmlString);

        Assert.Contains("Member number", markup);
        Assert.Contains("type=\"password\"", markup);
        Assert.Contains("Use your Tajneed member number and password.", markup);
    }

    [Fact]
    public async Task ReportsPageShowsAutomaticCyclesWithoutManualCycleControls()
    {
        var apiClient = new StubTajneedApiClient();
        var authProvider = new AmsaAuthStateProvider(
            new TajneedAuthService(apiClient, NullLogger<TajneedAuthService>.Instance),
            NullLogger<AmsaAuthStateProvider>.Instance);
        await authProvider.LoginAsync("10001", "test-password");

        var factory = new TestDbContextFactory();
        await using (var setup = factory.CreateDbContext())
        {
            await setup.Database.EnsureCreatedAsync();
        }

        var services = CreateServices();
        services.AddSingleton<AuthenticationStateProvider>(authProvider);
        services.AddSingleton(new ReportWorkflowService(factory));
        services.AddSingleton<IDbContextFactory<AmsaReportingDbContext>>(factory);
        services.AddSingleton<IWebHostEnvironment>(new TestWebHostEnvironment());
        services.AddSingleton<IOptions<ReportAttachmentOptions>>(
            Options.Create(new ReportAttachmentOptions()));
        services.AddSingleton<ReportAttachmentService>();
        await using var serviceProvider = services.BuildServiceProvider();
        await using var renderer = new HtmlRenderer(
            serviceProvider,
            serviceProvider.GetRequiredService<Microsoft.Extensions.Logging.ILoggerFactory>());

        var component = await renderer.Dispatcher.InvokeAsync(
            () => renderer.RenderComponentAsync<Reports>());
        var markup = await renderer.Dispatcher.InvokeAsync(component.ToHtmlString);
        var today = DateTime.UtcNow.Date;
        var currentMonth = today.ToString("MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture);
        var nextMonth = today.AddMonths(1).ToString("MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture);

        Assert.Contains("Reporting cycles and deadlines are generated automatically", markup);
        Assert.Contains(currentMonth, markup);
        Assert.Contains(nextMonth, markup);
        Assert.DoesNotContain("Create cycle", markup);
        Assert.DoesNotContain("Lock cycle", markup);
    }

    [Fact]
    public async Task DashboardShowsCycleOverviewAndScopedReportSummary()
    {
        var apiClient = new StubTajneedApiClient();
        var authProvider = new AmsaAuthStateProvider(
            new TajneedAuthService(apiClient, NullLogger<TajneedAuthService>.Instance),
            NullLogger<AmsaAuthStateProvider>.Instance);
        await authProvider.LoginAsync("10001", "test-password");

        var factory = new TestDbContextFactory();
        await using (var setup = factory.CreateDbContext())
        {
            await setup.Database.EnsureCreatedAsync();
        }

        var services = CreateServices();
        services.AddSingleton<AuthenticationStateProvider>(authProvider);
        services.AddSingleton(new ReportWorkflowService(factory));
        await using var serviceProvider = services.BuildServiceProvider();
        await using var renderer = new HtmlRenderer(
            serviceProvider,
            serviceProvider.GetRequiredService<Microsoft.Extensions.Logging.ILoggerFactory>());

        var component = await renderer.Dispatcher.InvokeAsync(
            () => renderer.RenderComponentAsync<Dashboard>());
        var markup = await renderer.Dispatcher.InvokeAsync(component.ToHtmlString);

        Assert.Contains("Welcome, Test", markup);
        Assert.Contains("National scope", markup);
        Assert.Contains("Recent unit reports", markup);
        Assert.Contains("No unit reports yet", markup);
    }

    private static ServiceCollection CreateServices()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<AuthenticationStateProvider>(new AmsaAuthStateProvider(
            new TajneedAuthService(
                new StubTajneedApiClient(),
                NullLogger<TajneedAuthService>.Instance),
            NullLogger<AmsaAuthStateProvider>.Instance));
        services.AddSingleton<NavigationManager, TestNavigationManager>();
        return services;
    }

    private sealed class StubTajneedApiClient : ITajneedApiClient
    {
        public Task<Result<AuthenticationTokenResponse>> AuthenticateAsync(
            string memberNo,
            string password,
            CancellationToken ct = default) =>
            Task.FromResult(Result<AuthenticationTokenResponse>.Success(new AuthenticationTokenResponse
            {
                ChandaNo = memberNo,
                AccessToken = "test-access-token",
                RefreshToken = "test-refresh-token",
                ExpiresIn = DateTimeOffset.UtcNow.AddMinutes(30).ToUnixTimeSeconds(),
                Permissions = ["CanViewUsers"]
            }));

        public Task<Result<RefreshTokenResponse>> RefreshTokenAsync(
            string refreshToken,
            CancellationToken ct = default) =>
            Task.FromResult(Result<RefreshTokenResponse>.Failure("Refresh is not used in this test."));

        public Task<Result<UserProfileResponse>> GetCurrentUserProfileAsync(
            string accessToken,
            CancellationToken ct = default) =>
            Task.FromResult(Result<UserProfileResponse>.Success(new UserProfileResponse
            {
                Id = Guid.Parse("41bab57c-81fc-43f0-a6c7-ef9a0ff0dd88"),
                MemberNo = "10001",
                FirstName = "Test",
                LastName = "National",
                Email = "test@example.test",
                Unit = "ILR",
                State = "Kwara",
                UserRoles =
                [
                    new UserRoleResponse
                    {
                        Role = new RoleResponse { Name = "General Secretary" },
                        PermissionLevel = "national"
                    }
                ]
            }));

        public Task<Result<PaginatedList<UserListItemResponse>>> GetUsersAsync(
            string accessToken,
            GetUsersRequest request,
            CancellationToken ct = default) =>
            Task.FromResult(Result<PaginatedList<UserListItemResponse>>.Failure("Not used in this test."));

        public Task<Result<StatesResponse>> GetStatesAsync(CancellationToken ct = default) =>
            Task.FromResult(Result<StatesResponse>.Failure("Not used in this test."));

        public Task<Result<List<UnitResponse>>> GetUnitsAsync(CancellationToken ct = default) =>
            Task.FromResult(Result<List<UnitResponse>>.Failure("Not used in this test."));
    }

    private sealed class TestNavigationManager : NavigationManager
    {
        public TestNavigationManager() => Initialize("http://localhost/", "http://localhost/");

        protected override void NavigateToCore(string uri, bool forceLoad)
        {
        }

        protected override void NavigateToCore(string uri, NavigationOptions options)
        {
        }
    }

    private sealed class TestWebHostEnvironment : IWebHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Development";
        public string ApplicationName { get; set; } = typeof(ReportingUiRenderTests).Assembly.GetName().Name!;
        public string WebRootPath { get; set; } = Path.GetTempPath();
        public Microsoft.Extensions.FileProviders.IFileProvider WebRootFileProvider { get; set; } =
            new Microsoft.Extensions.FileProviders.NullFileProvider();
        public string ContentRootPath { get; set; } = Path.GetTempPath();
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } =
            new Microsoft.Extensions.FileProviders.NullFileProvider();
    }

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