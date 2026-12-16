# AMSA Reporting System

.NET 10 Blazor reporting application for AMSA. Reporting data remains in its own database; member identity, profiles, roles, units, and states come from the official Tajneed backend API.

## Local configuration

Run the sibling Tajneed API project with `dotnet run --project ..\Tajneed_Backend\src\Api\Api.csproj`. Its HTTPS development URL (`https://localhost:7170`) is configured for the reporting app's Development environment.

The reporting app authenticates members through Tajneed's `POST /api/v1.0/auth/token` endpoint using their member number and password. No application secret is required. The API base URL can be overridden with `TajneedApi__BaseUrl`; configure production with the deployed HTTPS API URL.

Reporting cycles are provisioned automatically for the current and next month. By default, submissions are due five days after each month ends, expired cycles are locked, and provisioning checks run every 12 hours. Configure `ReportingCycleAutomation:Enabled`, `MonthsAhead`, `DeadlineDaysAfterPeriod`, and `CheckIntervalHours` in application settings or environment variables.

The Members page lists accounts from Tajneed's local user table; confirm that table is synchronized with the official member roster before treating it as complete. Access and refresh tokens remain in the server-side Blazor circuit, so members sign in again after a page reload or a new circuit.

Development uses LocalDB for reporting data. Production must provide `ConnectionStrings__AmsaReportingDb` through the deployment configuration store.

## Database migrations

The SQL Server schema is versioned under `AMSAReportingSystem/Data/Migrations`. Apply migrations to a local development database with:

```powershell
dotnet tool restore
dotnet ef database update --project .\AMSAReportingSystem\AMSAReportingSystem.csproj --startup-project .\AMSAReportingSystem\AMSAReportingSystem.csproj
```

For production, generate an idempotent SQL script:

```powershell
dotnet ef migrations script --idempotent --project .\AMSAReportingSystem\AMSAReportingSystem.csproj --startup-project .\AMSAReportingSystem\AMSAReportingSystem.csproj --output .\reporting-db.sql
```

Review and apply the script through the database deployment pipeline before deploying the application. The app deliberately does not run schema migrations during startup, avoiding concurrent schema changes when multiple instances start.

## Validation

Run the reporting tests and build the full solution:

```powershell
dotnet test .\AMSAReportingSystem.slnx
dotnet build .\AMSAReportingSystem.slnx --no-restore
```