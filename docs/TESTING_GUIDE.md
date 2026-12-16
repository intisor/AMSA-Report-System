# Testing Guide

## Automated tests

From the reporting repository root, run:

```powershell
dotnet test .\AMSAReportingSystem.slnx
```

The tests verify Tajneed API client behavior, role-to-department mapping, state-name normalization, all nine department submission paths, draft reload, rejection/resubmission, approval progression, and cross-unit/state authorization.

## Local API-backed smoke test

1. Start the Tajneed backend from the sibling checkout:
   ```powershell
   dotnet run --project ..\Tajneed_Backend\src\Api\Api.csproj
   ```
2. Start the reporting app:
   ```powershell
   dotnet run --project .\AMSAReportingSystem\AMSAReportingSystem.csproj
   ```
3. Sign in at `/login` with a valid Tajneed member number and password.
4. Confirm the dashboard reflects the member's unit and roles from the authenticated Tajneed profile and links to the reporting workspace.
5. For an account with the backend's `CanViewUsers` permission, open **Members**, search/filter by state or unit, and verify pagination and member fields come from the API.
6. Sign in with an account that lacks `CanViewUsers` and confirm the member directory is not available from navigation and shows an authorization message if opened directly.
7. Confirm the directory identifies itself as Tajneed user accounts, not a verified complete membership roster.
8. With a synthetic National account, create a cycle; use synthetic department accounts to save and submit all nine reports; verify Unit President, State, and National review transitions and audit entries.

The reporting app requires the backend to be running with a valid database configuration. Do not use the historical test member numbers documented in earlier proof-of-concept notes.

The reporting workflow is implemented and covered by service tests, but it has not yet been rehearsed against live Tajneed role accounts or the intended deployment database. Do not present it as production-validated until those checks pass. Track remaining work in [Presentation Readiness](./PRESENTATION_READINESS.md).
