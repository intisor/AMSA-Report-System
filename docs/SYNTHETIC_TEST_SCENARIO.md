# Synthetic Test Scenario

This scenario is for local development and presentation testing only. It uses the Docker PostgreSQL container `tajneed-test-postgres` and the reporting application's configured development database. It does not use a production database or real member accounts.

## Start the API

Build and run the Tajneed API image from the sibling backend repository:

```powershell
Push-Location ..\Tajneed_Backend
docker build -t tajneed-api-test:local .
$testDbPassword = (docker inspect tajneed-test-postgres --format '{{range .Config.Env}}{{println .}}{{end}}' | Where-Object { $_ -like 'POSTGRES_PASSWORD=*' } | Select-Object -First 1).Substring(18)
docker rm -f tajneed-api-test 2>$null
docker run --name tajneed-api-test -p 5158:8080 -e ASPNETCORE_ENVIRONMENT=Development -e DB_HOST=host.docker.internal -e DB_PORT=5433 -e DB_USERNAME=postgres -e DB_PASSWORD=$testDbPassword -e DB_NAME=tajneed_reporting_test tajneed-api-test:local
Pop-Location
```

Development startup seeds the synthetic Tajneed accounts when `SyntheticTestData:Enabled` is true.

## Demo credentials

All accounts use the password `DemoPass123!`.

| Member number | Scope | Unit / state |
|---|---|---|
| `demo-unit-ilorin` | Unit president | UNILORIN / Kwara |
| `demo-unit-lagos` | Unit president | UNILAG / Lagos |
| `demo-unit-oyo` | Unit president | UI / Oyo |
| `demo-unit-ogun` | Unit president | FUNAAB / Ogun |
| `demo-unit-kaduna` | Unit president | ABU / Kaduna |
| `demo-unit-abuja` | Unit president | UNIABUJA / FCT |
| `demo-state-oyo-gs` | State general secretary | UI / Oyo |
| `demo-state-oyo-president` | State president | UI / Oyo |
| `demo-state-lagos-gs` | State general secretary | UNILAG / Lagos |
| `demo-national-gs` | National general secretary | UNILORIN / Kwara |
| `demo-national-vp` | National vice president | UNILORIN / Kwara |

## Start the reporting site

Run the reporting site with the local HTTP API override:

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:ASPNETCORE_URLS = 'http://localhost:5132'
$env:TajneedApi__BaseUrl = 'http://localhost:5158'
$env:SyntheticReportingData__Enabled = 'true'
dotnet run --project .\AMSAReportingSystem\AMSAReportingSystem.csproj --no-restore --no-launch-profile
```

Development startup seeds the current cycle with unit reports for six units and state reports for four states. The seeded workflow stages include draft, awaiting unit president, awaiting state review, awaiting national acknowledgment, and acknowledged.

Open `http://localhost:5132/login`, then use the accounts above to inspect each role's permitted view. The unit, state, and national scopes are enforced by the existing reporting workflow service.