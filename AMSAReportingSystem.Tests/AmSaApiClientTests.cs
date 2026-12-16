using System.Net;
using System.Text;
using System.Text.Json;
using AMSAReportingSystem.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace AMSAReportingSystem.Tests;

public class TajneedApiClientTests
{
    [Fact]
    public async Task Authenticate_SendsTajneedCredentialsAndReadsTokenResponse()
    {
        const string responseBody = """
            {
              "name": "Amina Ibrahim",
              "chandaNo": "10001",
              "unit": "Ilorin",
              "permissions": ["CanViewUsers"],
              "roles": ["Tajneed"],
              "accessToken": "access-token",
              "expiresIn": 1790000000,
              "tokenType": "Bearer",
              "scope": "email,user",
              "refreshToken": "refresh-token"
            }
            """;
        var handler = new StubHttpMessageHandler(responseBody);
        using var httpClient = CreateHttpClient(handler);
        var client = CreateClient(httpClient);

        var result = await client.AuthenticateAsync("10001", "correct-password");

        Assert.True(result.IsSuccess);
        Assert.Equal("access-token", result.Data!.AccessToken);
        Assert.Equal("10001", result.Data.ChandaNo);
        Assert.Equal(HttpMethod.Post, handler.Method);
        Assert.Equal("/api/v1.0/auth/token", handler.RequestUri!.AbsolutePath);
        Assert.Equal("1.0", handler.ApiVersion);

        using var request = JsonDocument.Parse(handler.RequestBody!);
        Assert.Equal("10001", request.RootElement.GetProperty("memberNo").GetString());
        Assert.Equal("correct-password", request.RootElement.GetProperty("password").GetString());
    }

    [Theory]
    [InlineData("", "password")]
    [InlineData("10001", "")]
    [InlineData(" ", "password")]
    public async Task Authenticate_WithMissingCredentialsFailsBeforeSending(string memberNo, string password)
    {
        var handler = new StubHttpMessageHandler("{}");
        using var httpClient = CreateHttpClient(handler);
        var client = CreateClient(httpClient);

        var result = await client.AuthenticateAsync(memberNo, password);

        Assert.False(result.IsSuccess);
        Assert.Null(handler.RequestUri);
    }

    [Fact]
    public async Task GetCurrentUserProfile_SendsBearerToken()
    {
        const string responseBody = """
            {
              "id": "41bab57c-81fc-43f0-a6c7-ef9a0ff0dd88",
              "memberNo": "10001",
              "firstName": "Amina",
              "lastName": "Ibrahim",
              "email": "amina@example.test",
              "unit": "Ilorin",
              "phone": "0000000000",
              "state": "Kwara",
              "status": "active",
              "userRoles": [
                {
                  "role": { "name": "Tajneed" },
                  "permissionLevel": "unit"
                }
              ]
            }
            """;
        var handler = new StubHttpMessageHandler(responseBody);
        using var httpClient = CreateHttpClient(handler);
        var client = CreateClient(httpClient);

        var result = await client.GetCurrentUserProfileAsync("access-token");

        Assert.True(result.IsSuccess);
        Assert.Equal("Kwara", result.Data!.State);
        Assert.Equal("unit", result.Data.UserRoles[0].PermissionLevel);
        Assert.Equal("/api/v1.0/users/profile", handler.RequestUri!.AbsolutePath);
        Assert.Equal("Bearer", handler.AuthorizationScheme);
        Assert.Equal("access-token", handler.AuthorizationParameter);
    }

    [Fact]
    public async Task GetUsers_EncodesFiltersAndUsesPagination()
    {
        const string responseBody = """
            {
              "items": [],
              "totalItems": 0,
              "page": 2,
              "pageSize": 10,
              "totalPages": 0
            }
            """;
        var handler = new StubHttpMessageHandler(responseBody);
        using var httpClient = CreateHttpClient(handler);
        var client = CreateClient(httpClient);

        var result = await client.GetUsersAsync(
            "access-token",
            new GetUsersRequest
            {
                Page = 2,
                PageSize = 10,
                Keyword = "Amina Ibrahim",
                State = "Kwara"
            });

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Data!.Page);
        Assert.Equal(10, result.Data.PageSize);
        Assert.Contains("page=2", handler.RequestUri!.Query);
        Assert.Contains("pageSize=10", handler.RequestUri.Query);
        Assert.Contains("keyword=Amina%20Ibrahim", handler.RequestUri.Query);
        Assert.Contains("state=Kwara", handler.RequestUri.Query);
        Assert.Equal("Bearer", handler.AuthorizationScheme);
    }

    [Fact]
    public async Task GetStatesAndUnits_UseTajneedUtilitiesEndpoints()
    {
        var statesHandler = new StubHttpMessageHandler("""{"states":["Kwara"]}""");
        using var statesHttpClient = CreateHttpClient(statesHandler);
        var statesResult = await CreateClient(statesHttpClient).GetStatesAsync();

        Assert.True(statesResult.IsSuccess);
        Assert.Equal(["Kwara"], statesResult.Data!.States);
        Assert.Equal("/api/v1.0/utilities/states", statesHandler.RequestUri!.AbsolutePath);

        var unitsHandler = new StubHttpMessageHandler(
            """[{"name":"Ilorin","code":"ILR","description":"Ilorin Unit"}]""");
        using var unitsHttpClient = CreateHttpClient(unitsHandler);
        var unitsResult = await CreateClient(unitsHttpClient).GetUnitsAsync();

        Assert.True(unitsResult.IsSuccess);
        Assert.Equal("ILR", unitsResult.Data![0].Code);
        Assert.Equal("/api/v1.0/utilities/units", unitsHandler.RequestUri!.AbsolutePath);
    }

    [Fact]
    public async Task RefreshToken_UsesTajneedRefreshEndpoint()
    {
        var handler = new StubHttpMessageHandler(
            """{"accessToken":"new-access-token","expiresIn":1790000000,"refreshToken":"new-refresh-token"}""");
        using var httpClient = CreateHttpClient(handler);
        var client = CreateClient(httpClient);

        var result = await client.RefreshTokenAsync("old-refresh-token");

        Assert.True(result.IsSuccess);
        Assert.Equal("new-access-token", result.Data!.AccessToken);
        Assert.Equal("/api/v1.0/auth/refreshtoken", handler.RequestUri!.AbsolutePath);
        using var request = JsonDocument.Parse(handler.RequestBody!);
        Assert.Equal("old-refresh-token", request.RootElement.GetProperty("refreshToken").GetString());
    }

    [Fact]
    public async Task Authenticate_WhenUnauthorizedReturnsCredentialError()
    {
        var handler = new StubHttpMessageHandler("{}", HttpStatusCode.Unauthorized);
        using var httpClient = CreateHttpClient(handler);
        var client = CreateClient(httpClient);

        var result = await client.AuthenticateAsync("10001", "wrong-password");

        Assert.False(result.IsSuccess);
        Assert.Equal((int)HttpStatusCode.Unauthorized, result.ErrorCode);
        Assert.Equal("Invalid member number or password.", result.ErrorMessage);
    }

    [Fact]
    public async Task AuthService_MapsTajneedProfileAndPermissionLevel()
    {
        var expiresAt = DateTimeOffset.UtcNow.AddMinutes(20).ToUnixTimeSeconds();
        var apiClient = new StubApiClient(
            Result<AuthenticationTokenResponse>.Success(new AuthenticationTokenResponse
            {
                ChandaNo = "10001",
                AccessToken = "access-token",
                RefreshToken = "refresh-token",
                ExpiresIn = expiresAt,
                Permissions = ["CanViewUsers"]
            }),
            Result<UserProfileResponse>.Success(new UserProfileResponse
            {
                Id = Guid.Parse("41bab57c-81fc-43f0-a6c7-ef9a0ff0dd88"),
                MemberNo = "10001",
                FirstName = "Amina",
                LastName = "Ibrahim",
                Email = "amina@example.test",
                Unit = "ILR",
                State = "Kwara",
                UserRoles =
                [
                    new UserRoleResponse
                    {
                        Role = new RoleResponse { Name = "Tajneed" },
                        PermissionLevel = "unit"
                    }
                ]
            }));
        var service = new TajneedAuthService(
            apiClient,
            NullLogger<TajneedAuthService>.Instance);

        var user = await service.AuthenticateAsync("10001", "correct-password");

        Assert.Equal("10001", user.MemberNo);
        Assert.Equal("ILR", user.UnitCode);
        Assert.Equal("Kwara", user.StateName);
        Assert.Equal(["Tajneed:unit"], user.Roles);
        Assert.True(user.CanViewUsers);
        Assert.True(user.IsDepartmentOfficer);
        Assert.True(user.IsAuthenticated);
        Assert.Equal("10001", apiClient.MemberNo);
        Assert.Equal("correct-password", apiClient.Password);
    }

    [Fact]
    public async Task AuthStateProvider_RefreshesExpiredAccessToken()
    {
        var profile = new UserProfileResponse
        {
            Id = Guid.Parse("41bab57c-81fc-43f0-a6c7-ef9a0ff0dd88"),
            MemberNo = "10001",
            FirstName = "Amina",
            LastName = "Ibrahim",
            Email = "amina@example.test",
            Unit = "ILR",
            State = "Kwara",
            UserRoles =
            [
                new UserRoleResponse
                {
                    Role = new RoleResponse { Name = "Tajneed" },
                    PermissionLevel = "unit"
                }
            ]
        };
        var apiClient = new StubApiClient(
            Result<AuthenticationTokenResponse>.Success(new AuthenticationTokenResponse
            {
                AccessToken = "expired-access-token",
                RefreshToken = "old-refresh-token",
                ExpiresIn = DateTimeOffset.UtcNow.AddMinutes(-1).ToUnixTimeSeconds(),
                Permissions = ["CanViewUsers"]
            }),
            Result<UserProfileResponse>.Success(profile),
            Result<RefreshTokenResponse>.Success(new RefreshTokenResponse
            {
                AccessToken = "new-access-token",
                RefreshToken = "new-refresh-token",
                ExpiresIn = DateTimeOffset.UtcNow.AddMinutes(20).ToUnixTimeSeconds()
            }));
        var provider = new AmsaAuthStateProvider(
            new TajneedAuthService(apiClient, NullLogger<TajneedAuthService>.Instance),
            NullLogger<AmsaAuthStateProvider>.Instance);

        await provider.LoginAsync("10001", "correct-password");
        var user = await provider.GetCurrentUserAsync();

        Assert.NotNull(user);
        Assert.Equal("new-access-token", user.AccessToken);
        Assert.Equal("new-refresh-token", user.RefreshToken);
        Assert.Equal(1, apiClient.RefreshCallCount);
    }

    [Fact]
    public async Task AuthStateProvider_ClearsSessionWhenRefreshFails()
    {
        var apiClient = new StubApiClient(
            Result<AuthenticationTokenResponse>.Success(new AuthenticationTokenResponse
            {
                AccessToken = "access-token",
                RefreshToken = "refresh-token",
                ExpiresIn = DateTimeOffset.UtcNow.AddMinutes(20).ToUnixTimeSeconds()
            }),
            Result<UserProfileResponse>.Success(new UserProfileResponse
            {
                Id = Guid.NewGuid(),
                MemberNo = "10001",
                FirstName = "Amina",
                LastName = "Ibrahim",
                Email = "amina@example.test",
                Unit = "ILR",
                State = "Kwara"
            }),
            Result<RefreshTokenResponse>.Failure("Refresh token expired.", 401));
        var provider = new AmsaAuthStateProvider(
            new TajneedAuthService(apiClient, NullLogger<TajneedAuthService>.Instance),
            NullLogger<AmsaAuthStateProvider>.Instance);

        await provider.LoginAsync("10001", "correct-password");
        var user = await provider.GetCurrentUserAsync(forceRefresh: true);

        Assert.Null(user);
        Assert.Null(provider.GetCurrentUser());
    }

    private static HttpClient CreateHttpClient(StubHttpMessageHandler handler) =>
        new(handler) { BaseAddress = new Uri("https://api.example.test/") };

    private static TajneedApiClient CreateClient(HttpClient httpClient)
    {
        var options = Options.Create(new TajneedApiClientOptions
        {
            BaseUrl = "https://api.example.test",
            ApiVersion = "1.0"
        });

        return new TajneedApiClient(
            httpClient,
            options,
            NullLogger<TajneedApiClient>.Instance);
    }

    private sealed class StubHttpMessageHandler(
        string responseBody,
        HttpStatusCode statusCode = HttpStatusCode.OK) : HttpMessageHandler
    {
        public HttpMethod? Method { get; private set; }
        public Uri? RequestUri { get; private set; }
        public string? RequestBody { get; private set; }
        public string? ApiVersion { get; private set; }
        public string? AuthorizationScheme { get; private set; }
        public string? AuthorizationParameter { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Method = request.Method;
            RequestUri = request.RequestUri;
            ApiVersion = request.Headers.GetValues("api-version").SingleOrDefault();
            AuthorizationScheme = request.Headers.Authorization?.Scheme;
            AuthorizationParameter = request.Headers.Authorization?.Parameter;
            RequestBody = request.Content is null
                ? null
                : await request.Content.ReadAsStringAsync(cancellationToken);

            return new HttpResponseMessage(statusCode)
            {
                Content = new StringContent(responseBody, Encoding.UTF8, "application/json")
            };
        }
    }

    private sealed class StubApiClient(
        Result<AuthenticationTokenResponse> authenticationResult,
        Result<UserProfileResponse> profileResult,
        Result<RefreshTokenResponse>? refreshTokenResult = null) : ITajneedApiClient
    {
        public string? MemberNo { get; private set; }
        public string? Password { get; private set; }
        public int RefreshCallCount { get; private set; }

        public Task<Result<AuthenticationTokenResponse>> AuthenticateAsync(
            string memberNo,
            string password,
            CancellationToken ct = default)
        {
            MemberNo = memberNo;
            Password = password;
            return Task.FromResult(authenticationResult);
        }

        public Task<Result<RefreshTokenResponse>> RefreshTokenAsync(
            string refreshToken,
            CancellationToken ct = default)
        {
            RefreshCallCount++;
            return Task.FromResult(
                refreshTokenResult ?? Result<RefreshTokenResponse>.Failure("No refresh result configured."));
        }

        public Task<Result<UserProfileResponse>> GetCurrentUserProfileAsync(
            string accessToken,
            CancellationToken ct = default) =>
            Task.FromResult(profileResult);

        public Task<Result<PaginatedList<UserListItemResponse>>> GetUsersAsync(
            string accessToken,
            GetUsersRequest request,
            CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<Result<StatesResponse>> GetStatesAsync(CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<Result<List<UnitResponse>>> GetUnitsAsync(CancellationToken ct = default) =>
            throw new NotSupportedException();
    }
}
