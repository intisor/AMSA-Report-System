using Microsoft.AspNetCore.Components.Authorization;
using System.Security.Claims;

namespace AMSAReportingSystem.Services;

/// <summary>
/// Custom auth state provider for the AMSA Reporting System
/// Integrates with AMSA API for real authentication
/// </summary>
public class AmsaAuthStateProvider : AuthenticationStateProvider
{
    private static readonly TimeSpan TokenRefreshThreshold = TimeSpan.FromMinutes(1);

    private readonly TajneedAuthService _authService;
    private readonly ILogger<AmsaAuthStateProvider> _logger;
    private readonly SemaphoreSlim _authLock = new(1, 1);
    private AuthContext? _currentUser;

    public AmsaAuthStateProvider(TajneedAuthService authService, ILogger<AmsaAuthStateProvider> logger)
    {
        _authService = authService;
        _logger = logger;
    }

    public override Task<AuthenticationState> GetAuthenticationStateAsync()
    {
        if (_currentUser?.IsAuthenticated == true)
        {
            return Task.FromResult(new AuthenticationState(CreateClaimsPrincipal(_currentUser)));
        }

        return Task.FromResult(
            new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity())));
    }

    /// <summary>
    /// Authenticate user with AMSA API
    /// </summary>
    public async Task LoginAsync(string memberNo, string password, CancellationToken ct = default)
    {
        await _authLock.WaitAsync(ct);
        try
        {
            _logger.LogInformation("Login attempt through Tajneed");
            _currentUser = await _authService.AuthenticateAsync(memberNo, password, ct);
            _logger.LogInformation("Tajneed member {MemberId} logged in successfully", _currentUser.MemberId);
            NotifyAuthenticationStateChanged(GetAuthenticationStateAsync());
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Tajneed login failed");
            throw;
        }
        finally
        {
            _authLock.Release();
        }
    }

    /// <summary>
    /// Logout current user
    /// </summary>
    public async Task LogoutAsync()
    {
        await _authLock.WaitAsync();
        try
        {
            if (_currentUser != null)
            {
                _logger.LogInformation(
                    "User {MemberId} logged out",
                    _currentUser.MemberId);
            }

            _currentUser = null;
            NotifyAuthenticationStateChanged(GetAuthenticationStateAsync());
        }
        finally
        {
            _authLock.Release();
        }
    }

    /// <summary>
    /// Get current authenticated user context
    /// </summary>
    public AuthContext? GetCurrentUser() =>
        _currentUser?.IsAuthenticated == true ? _currentUser : null;

    public async Task<AuthContext?> GetCurrentUserAsync(
        bool forceRefresh = false,
        CancellationToken ct = default)
    {
        var currentUser = _currentUser;
        if (currentUser is null)
        {
            return null;
        }

        if (!forceRefresh && currentUser.TokenExpiry > DateTime.UtcNow.Add(TokenRefreshThreshold))
        {
            return currentUser;
        }

        await _authLock.WaitAsync(ct);
        try
        {
            if (_currentUser is null)
            {
                return null;
            }

            if (forceRefresh &&
                !string.Equals(_currentUser.AccessToken, currentUser.AccessToken, StringComparison.Ordinal))
            {
                return _currentUser;
            }

            if (!forceRefresh && _currentUser.TokenExpiry > DateTime.UtcNow.Add(TokenRefreshThreshold))
            {
                return _currentUser;
            }

            _currentUser = await _authService.RefreshAsync(_currentUser, ct);
            NotifyAuthenticationStateChanged(GetAuthenticationStateAsync());
            return _currentUser;
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogWarning(ex, "Tajneed session refresh failed; requiring the member to sign in again");
            _currentUser = null;
            NotifyAuthenticationStateChanged(GetAuthenticationStateAsync());
            return null;
        }
        finally
        {
            _authLock.Release();
        }
    }

    /// <summary>
    /// Create claims principal from auth context
    /// Maps member data to .NET claims for authorization
    /// </summary>
    private static ClaimsPrincipal CreateClaimsPrincipal(AuthContext user)
    {
        var claims = new List<Claim>
        {
            new Claim(ClaimTypes.NameIdentifier, user.MemberId.ToString()),
            new Claim(ClaimTypes.Name, user.GetDisplayName()),
            new Claim("memberNo", user.MemberNo),
            new Claim("firstName", user.FirstName),
            new Claim("lastName", user.LastName),
            new Claim("email", user.Email),
            new Claim("unitCode", user.UnitCode),
            new Claim("stateName", user.StateName),
        };

        // Add role claims for each role the user has
        foreach (var role in user.Roles)
        {
            var separatorIndex = role.LastIndexOf(':');
            claims.Add(new Claim(
                ClaimTypes.Role,
                separatorIndex >= 0 ? role[..separatorIndex] : role));
        }

        foreach (var permission in user.Permissions)
        {
            claims.Add(new Claim("permission", permission));
        }

        var identity = new ClaimsIdentity(claims, "amsa-auth");
        return new ClaimsPrincipal(identity);
    }
}

