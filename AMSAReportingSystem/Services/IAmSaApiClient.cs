namespace AMSAReportingSystem.Services;

public interface ITajneedApiClient
{
    Task<Result<AuthenticationTokenResponse>> AuthenticateAsync(
        string memberNo,
        string password,
        CancellationToken ct = default);

    Task<Result<RefreshTokenResponse>> RefreshTokenAsync(
        string refreshToken,
        CancellationToken ct = default);

    Task<Result<UserProfileResponse>> GetCurrentUserProfileAsync(
        string accessToken,
        CancellationToken ct = default);

    Task<Result<PaginatedList<UserListItemResponse>>> GetUsersAsync(
        string accessToken,
        GetUsersRequest request,
        CancellationToken ct = default);

    Task<Result<StatesResponse>> GetStatesAsync(CancellationToken ct = default);

    Task<Result<List<UnitResponse>>> GetUnitsAsync(CancellationToken ct = default);
}

public sealed record Result<T>(bool IsSuccess, T? Data, string? ErrorMessage, int? ErrorCode)
{
    public static Result<T> Success(T data) => new(true, data, null, null);

    public static Result<T> Failure(string message, int? code = null) =>
        new(false, default, message, code);
}

public sealed class AuthenticationTokenResponse
{
    public string Name { get; init; } = string.Empty;
    public string ChandaNo { get; init; } = string.Empty;
    public string Unit { get; init; } = string.Empty;
    public IReadOnlyList<string> Permissions { get; init; } = [];
    public IReadOnlyList<string> Roles { get; init; } = [];
    public string AccessToken { get; init; } = string.Empty;
    public long ExpiresIn { get; init; }
    public string TokenType { get; init; } = "Bearer";
    public string Scope { get; init; } = string.Empty;
    public string RefreshToken { get; init; } = string.Empty;
}

public sealed class RefreshTokenResponse
{
    public string AccessToken { get; init; } = string.Empty;
    public long ExpiresIn { get; init; }
    public string TokenType { get; init; } = "Bearer";
    public string Scope { get; init; } = string.Empty;
    public string RefreshToken { get; init; } = string.Empty;
}

public sealed class UserProfileResponse
{
    public Guid Id { get; init; }
    public string MemberNo { get; init; } = string.Empty;
    public DateTime Dob { get; init; }
    public string FirstName { get; init; } = string.Empty;
    public string LastName { get; init; } = string.Empty;
    public string Email { get; init; } = string.Empty;
    public string Unit { get; init; } = string.Empty;
    public string Phone { get; init; } = string.Empty;
    public string State { get; init; } = string.Empty;
    public string? Level { get; init; }
    public string Status { get; init; } = string.Empty;
    public decimal? Cgpa { get; init; }
    public string? CourseField { get; init; }
    public bool ExchangeProgramInterest { get; init; }
    public int? GraduationYear { get; init; }
    public IReadOnlyList<UserRoleResponse> UserRoles { get; init; } = [];
}

public sealed class UserRoleResponse
{
    public Guid RoleId { get; init; }
    public RoleResponse Role { get; init; } = new();
    public string PermissionLevel { get; init; } = string.Empty;
}

public sealed class RoleResponse
{
    public string Name { get; init; } = string.Empty;
}

public sealed class UserListItemResponse
{
    public Guid Id { get; init; }
    public string MemberNo { get; init; } = string.Empty;
    public string FirstName { get; init; } = string.Empty;
    public string LastName { get; init; } = string.Empty;
    public string Email { get; init; } = string.Empty;
    public string Unit { get; init; } = string.Empty;
    public string State { get; init; } = string.Empty;
    public string Status { get; init; } = string.Empty;
}

public sealed class PaginatedList<T>
{
    public IReadOnlyList<T> Items { get; init; } = [];
    public long TotalItems { get; init; }
    public int Page { get; init; }
    public int PageSize { get; init; }
    public long TotalPages { get; init; }
}

public sealed class GetUsersRequest
{
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 20;
    public string? Keyword { get; init; }
    public string? Unit { get; init; }
    public string? State { get; init; }
}

public sealed class StatesResponse
{
    public IReadOnlyList<string> States { get; init; } = [];
}

public sealed class UnitResponse
{
    public string Name { get; init; } = string.Empty;
    public string Code { get; init; } = string.Empty;
    public string? Description { get; init; }
}
