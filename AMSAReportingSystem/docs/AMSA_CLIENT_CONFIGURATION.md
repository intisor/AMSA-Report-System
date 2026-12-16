# Tajneed API Client Configuration

The reporting app calls the official Tajneed backend through the typed `ITajneedApiClient` HTTP client. Configure `TajneedApi:BaseUrl` to the backend's HTTPS origin. `TajneedApi:ApiVersion` defaults to `1.0`, and `TajneedApi:RequestTimeoutSeconds` defaults to 30.

For local development, run the sibling Tajneed backend project:

```powershell
dotnet run --project ..\..\Tajneed_Backend\src\Api\Api.csproj
```

The backend's development launch profile listens at `https://localhost:7170`, which is set in `appsettings.Development.json`. To use another deployment, set `TajneedApi__BaseUrl` in the environment. The app validates that the configured URL uses HTTPS when starting.

Members sign in with their Tajneed member number and password. The reporting app requests the member's current profile with the returned bearer token. User-list calls also use that token and require the backend's `CanViewUsers` permission. States and units are read from the backend's utilities endpoints.

No application secret or member password belongs in `appsettings.json`; passwords are only sent to the configured HTTPS API during sign-in, and access/refresh tokens remain in the server-side authenticated circuit.
