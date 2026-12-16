# Tajneed Backend Integration Contract

The reporting application uses the official Tajneed backend as the source of member identity and organization data. Reporting cycles and reports remain in the reporting application's own database.

## API configuration

Configure `TajneedApi:BaseUrl` with the HTTPS origin of the Tajneed API. The API version defaults to `1.0`. For local development, start the API project at `..\Tajneed_Backend\src\Api\Api.csproj`; its HTTPS development URL is `https://localhost:7170`.

The API uses member-number/password authentication. No app registration or shared application secret is used.

## Authentication

### Sign in

`POST /api/v1.0/auth/token`

```json
{
  "memberNo": "member-number",
  "password": "member-password"
}
```

The response contains `accessToken`, `refreshToken`, `expiresIn`, `roles`, and `permissions`. `expiresIn` is the token expiry as a Unix timestamp, as produced by the backend.

### Refresh

`POST /api/v1.0/auth/refreshtoken`

```json
{
  "refreshToken": "refresh-token"
}
```

### Current profile

`GET /api/v1.0/users/profile` with `Authorization: Bearer <accessToken>`.

The profile includes the backend's member number, name, email, unit code, state, and role assignments with their permission levels. The reporting app maps those assignments to its dashboard roles.

## Member and organization data

- `GET /api/v1.0/users?page=1&pageSize=20&keyword=...&unit=...&state=...` with a bearer token. Access is controlled by the backend's `CanViewUsers` permission. Results use the backend pagination shape: `items`, `totalItems`, `page`, `pageSize`, and `totalPages`.
- `GET /api/v1.0/utilities/states` returns `{ "states": [...] }`.
- `GET /api/v1.0/utilities/units` returns units with `name`, `code`, and optional `description`. User records store the unit code, so filters must send the code rather than the display name.

The `/users` collection is backed by Tajneed's local account table. The separate `/users/{chandaNo}` lookup calls an external member-profile service; it is not the collection endpoint and does not establish that all upstream members have local accounts. The reporting app's Members page therefore displays local Tajneed accounts. Confirm account synchronization or provide an authorized roster endpoint before treating it as the complete membership list.

The backend's keyword-search path must retain the unit/state restrictions applied for scoped `CanViewUsers` roles. The reporting integration depends on the corresponding backend fix being deployed alongside the app.

The API version is also sent in the `api-version` request header to match the backend's configured version reader.

## Local and deployment setup

For development, start Tajneed and then run the reporting app. Override `TajneedApi:BaseUrl` with `TajneedApi__BaseUrl` when the API is hosted elsewhere. Production deployments must provide the deployed HTTPS URL; member credentials and tokens are never stored in checked-in configuration.

Production must also supply `ConnectionStrings__AmsaReportingDb` for the reporting database and apply its reviewed EF migration script before deploying the app. The Tajneed database connection is configured on the backend deployment and is not required by the reporting app.

Access and refresh tokens are held in the server-side Blazor circuit, not browser storage. A page reload or new circuit requires the member to sign in again; an expired access token is refreshed while the circuit is active. Production hosting must use HTTPS and protect the reporting database/API settings in its secret store.
