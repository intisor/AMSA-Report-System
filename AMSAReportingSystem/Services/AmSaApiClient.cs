using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

namespace AMSAReportingSystem.Services;

public class TajneedApiClient : ITajneedApiClient
{
    private readonly HttpClient _httpClient;
    private readonly TajneedApiClientOptions _options;
    private readonly ILogger<TajneedApiClient> _logger;
    private readonly JsonSerializerOptions _jsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    public TajneedApiClient(
        HttpClient httpClient,
        IOptions<TajneedApiClientOptions> options,
        ILogger<TajneedApiClient> logger)
    {
        _httpClient = httpClient;
        _options = options.Value;
        _logger = logger;
    }

    public Task<Result<AuthenticationTokenResponse>> AuthenticateAsync(
        string memberNo,
        string password,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(memberNo) || string.IsNullOrWhiteSpace(password))
        {
            return Task.FromResult(Result<AuthenticationTokenResponse>.Failure(
                "Member number and password are required."));
        }

        var request = new HttpRequestMessage(HttpMethod.Post, ApiPath("auth/token"))
        {
            Content = JsonContent.Create(new { memberNo, password }, options: _jsonOptions)
        };

        return SendAsync<AuthenticationTokenResponse>(request, "Authenticate", ct);
    }

    public Task<Result<RefreshTokenResponse>> RefreshTokenAsync(
        string refreshToken,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            return Task.FromResult(Result<RefreshTokenResponse>.Failure(
                "A refresh token is required."));
        }

        var request = new HttpRequestMessage(HttpMethod.Post, ApiPath("auth/refreshtoken"))
        {
            Content = JsonContent.Create(new { refreshToken }, options: _jsonOptions)
        };

        return SendAsync<RefreshTokenResponse>(request, "RefreshToken", ct);
    }

    public Task<Result<UserProfileResponse>> GetCurrentUserProfileAsync(
        string accessToken,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(accessToken))
        {
            return Task.FromResult(Result<UserProfileResponse>.Failure(
                "An access token is required."));
        }

        var request = AuthorizedGet("users/profile", accessToken);
        return SendAsync<UserProfileResponse>(request, "GetCurrentUserProfile", ct);
    }

    public Task<Result<PaginatedList<UserListItemResponse>>> GetUsersAsync(
        string accessToken,
        GetUsersRequest request,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(accessToken))
        {
            return Task.FromResult(Result<PaginatedList<UserListItemResponse>>.Failure(
                "An access token is required."));
        }

        if (request.Page < 1 || request.PageSize < 1)
        {
            return Task.FromResult(Result<PaginatedList<UserListItemResponse>>.Failure(
                "Page and page size must be greater than zero."));
        }

        var query = new List<string>
        {
            $"page={request.Page.ToString(CultureInfo.InvariantCulture)}",
            $"pageSize={request.PageSize.ToString(CultureInfo.InvariantCulture)}"
        };
        AddQueryParameter(query, "keyword", request.Keyword);
        AddQueryParameter(query, "unit", request.Unit);
        AddQueryParameter(query, "state", request.State);

        var apiRequest = AuthorizedGet($"users?{string.Join("&", query)}", accessToken);
        return SendAsync<PaginatedList<UserListItemResponse>>(
            apiRequest,
            "GetUsers",
            ct);
    }

    public Task<Result<StatesResponse>> GetStatesAsync(CancellationToken ct = default)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, ApiPath("utilities/states"));
        return SendAsync<StatesResponse>(request, "GetStates", ct);
    }

    public Task<Result<List<UnitResponse>>> GetUnitsAsync(CancellationToken ct = default)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, ApiPath("utilities/units"));
        return SendAsync<List<UnitResponse>>(request, "GetUnits", ct);
    }

    private string ApiPath(string path) => $"api/v{_options.ApiVersion}/{path}";

    private HttpRequestMessage AuthorizedGet(string path, string accessToken)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, ApiPath(path));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return request;
    }

    private static void AddQueryParameter(List<string> query, string name, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            query.Add($"{name}={Uri.EscapeDataString(value)}");
        }
    }

    private async Task<Result<T>> SendAsync<T>(
        HttpRequestMessage request,
        string operationName,
        CancellationToken ct)
    {
        request.Headers.TryAddWithoutValidation("api-version", _options.ApiVersion);

        try
        {
            using (request)
            using (var response = await _httpClient.SendAsync(request, ct))
            {
                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogWarning(
                        "Tajneed API operation {OperationName} failed with status {StatusCode}",
                        operationName,
                        (int)response.StatusCode);

                    var message = response.StatusCode == HttpStatusCode.Unauthorized &&
                                  operationName == "Authenticate"
                        ? "Invalid member number or password."
                        : $"Tajneed API request failed with status {(int)response.StatusCode}.";

                    return Result<T>.Failure(message, (int)response.StatusCode);
                }

                var data = await response.Content.ReadFromJsonAsync<T>(_jsonOptions, ct);
                if (data is null)
                {
                    _logger.LogWarning(
                        "Tajneed API operation {OperationName} returned an empty response",
                        operationName);
                    return Result<T>.Failure("Tajneed API returned an empty response.");
                }

                return Result<T>.Success(data);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException ex)
        {
            _logger.LogError(ex, "Tajneed API operation {OperationName} timed out", operationName);
            return Result<T>.Failure("The Tajneed API request timed out.");
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Unable to reach the Tajneed API for {OperationName}", operationName);
            return Result<T>.Failure("Unable to reach the Tajneed API.");
        }
        catch (JsonException ex)
        {
            _logger.LogError(ex, "Invalid response from the Tajneed API for {OperationName}", operationName);
            return Result<T>.Failure("Tajneed API returned an invalid response.");
        }
    }
}
