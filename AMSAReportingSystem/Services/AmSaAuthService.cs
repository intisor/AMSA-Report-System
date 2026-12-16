using AMSAReportingSystem.Data.Entities;

namespace AMSAReportingSystem.Services;

public class TajneedAuthService
{
    private readonly ITajneedApiClient _apiClient;
    private readonly ILogger<TajneedAuthService> _logger;

    public TajneedAuthService(ITajneedApiClient apiClient, ILogger<TajneedAuthService> logger)
    {
        _apiClient = apiClient;
        _logger = logger;
    }

    public async Task<AuthContext> AuthenticateAsync(
        string memberNo,
        string password,
        CancellationToken ct = default)
    {
        var authentication = RequireSuccess(
            await _apiClient.AuthenticateAsync(memberNo, password, ct),
            "Authentication failed.");

        var profile = RequireSuccess(
            await _apiClient.GetCurrentUserProfileAsync(authentication.AccessToken, ct),
            "Unable to load the authenticated member profile.");

        var tokenExpiry = GetTokenExpiry(authentication.ExpiresIn);
        var roles = profile.UserRoles
            .Select(role => $"{role.Role.Name}:{role.PermissionLevel}")
            .ToList();

        _logger.LogInformation(
            "Authenticated Tajneed member {MemberId} with {RoleCount} role assignments",
            profile.Id,
            roles.Count);

        return new AuthContext
        {
            MemberId = profile.Id,
            MemberNo = profile.MemberNo,
            FirstName = profile.FirstName,
            LastName = profile.LastName,
            Email = profile.Email,
            UnitCode = profile.Unit,
            StateName = profile.State,
            AccessToken = authentication.AccessToken,
            RefreshToken = authentication.RefreshToken,
            TokenExpiry = tokenExpiry,
            Roles = roles,
            Permissions = authentication.Permissions.ToList()
        };
    }

    public async Task<AuthContext> RefreshAsync(AuthContext currentUser, CancellationToken ct = default)
    {
        var refreshedToken = RequireSuccess(
            await _apiClient.RefreshTokenAsync(currentUser.RefreshToken, ct),
            "Unable to refresh the Tajneed access token.");

        var profile = RequireSuccess(
            await _apiClient.GetCurrentUserProfileAsync(refreshedToken.AccessToken, ct),
            "Unable to load the authenticated member profile.");

        return new AuthContext
        {
            MemberId = profile.Id,
            MemberNo = profile.MemberNo,
            FirstName = profile.FirstName,
            LastName = profile.LastName,
            Email = profile.Email,
            UnitCode = profile.Unit,
            StateName = profile.State,
            AccessToken = refreshedToken.AccessToken,
            RefreshToken = refreshedToken.RefreshToken,
            TokenExpiry = GetTokenExpiry(refreshedToken.ExpiresIn),
            Roles = profile.UserRoles
                .Select(role => $"{role.Role.Name}:{role.PermissionLevel}")
                .ToList(),
            Permissions = currentUser.Permissions
        };
    }

    private static T RequireSuccess<T>(Result<T> result, string fallbackMessage)
        where T : class
    {
        if (result.IsSuccess && result.Data is not null)
        {
            return result.Data;
        }

        throw new InvalidOperationException(result.ErrorMessage ?? fallbackMessage);
    }

    private static DateTime GetTokenExpiry(long expiresIn)
    {
        try
        {
            return DateTimeOffset.FromUnixTimeSeconds(expiresIn).UtcDateTime;
        }
        catch (ArgumentOutOfRangeException ex)
        {
            throw new InvalidOperationException("Tajneed API returned an invalid token expiry.", ex);
        }
    }
}

public class AuthContext
{
    private static readonly IReadOnlyDictionary<string, DepartmentType> DepartmentRoleMap =
        new Dictionary<string, DepartmentType>(StringComparer.OrdinalIgnoreCase)
    {
        ["Financial Secretary"] = DepartmentType.Finance,
        ["Health"] = DepartmentType.Health,
        ["Publicity"] = DepartmentType.General,
        ["Secondary School Coordinator"] = DepartmentType.SecondarySchool,
        ["Sport"] = DepartmentType.Sport,
        ["Tabligh"] = DepartmentType.Tabligh,
        ["Tajneed"] = DepartmentType.Tajneed,
        ["Taleem/Tarbiyyah"] = DepartmentType.Taleem,
        ["Welfare Secretary"] = DepartmentType.Welfare
    };

    public Guid MemberId { get; set; }
    public required string MemberNo { get; set; }
    public required string FirstName { get; set; }
    public required string LastName { get; set; }
    public required string Email { get; set; }
    public required string UnitCode { get; set; }
    public required string StateName { get; set; }
    public required string AccessToken { get; set; }
    public required string RefreshToken { get; set; }
    public DateTime TokenExpiry { get; set; }
    public required List<string> Roles { get; set; }
    public required List<string> Permissions { get; set; }

    public bool IsTokenValid => DateTime.UtcNow < TokenExpiry;
    public bool IsAuthenticated => IsTokenValid && !string.IsNullOrWhiteSpace(AccessToken);
    public bool CanViewUsers => Permissions.Any(
        permission => permission.Equals("CanViewUsers", StringComparison.OrdinalIgnoreCase));
    public string FullName => $"{FirstName} {LastName}";

    public bool IsDepartmentOfficer => GetDepartmentAssignments().Count > 0;

    public bool IsUnitPresident => HasAssignment("President", "Unit");
    public bool IsStateGS => HasAssignment("General Secretary", "State");
    public bool IsStatePresident => HasAssignment("President", "State");
    public bool IsNationalGS => HasAssignment("General Secretary", "National");
    public bool IsNationalLeadership =>
        IsNationalGS ||
        HasAssignment("President", "National") ||
        HasAssignment("Vice President", "National") ||
        HasAssignment("Admin", "National");

    public bool HasRole(string role) => Roles.Any(
        assignment => GetRoleName(assignment).Equals(role, StringComparison.OrdinalIgnoreCase));

    public IReadOnlyList<DepartmentType> GetDepartmentAssignments() =>
        Roles
            .Where(role => IsAtLevel(role, "Unit"))
            .Select(role => DepartmentRoleMap.TryGetValue(GetRoleName(role), out var department)
                ? (DepartmentType?)department
                : null)
            .Where(department => department.HasValue)
            .Select(department => department!.Value)
            .Distinct()
            .ToArray();

    public string GetDisplayName() => FullName;

    private bool HasAssignment(string role, string level) =>
        Roles.Any(assignment =>
            GetRoleName(assignment).Equals(role, StringComparison.OrdinalIgnoreCase) &&
            IsAtLevel(assignment, level));

    private static bool IsAtLevel(string assignment, string level)
    {
        var separatorIndex = assignment.LastIndexOf(':');
        return separatorIndex >= 0 &&
               assignment[(separatorIndex + 1)..].Equals(level, StringComparison.OrdinalIgnoreCase);
    }

    private static string GetRoleName(string assignment)
    {
        var separatorIndex = assignment.LastIndexOf(':');
        return separatorIndex >= 0 ? assignment[..separatorIndex] : assignment;
    }
}
