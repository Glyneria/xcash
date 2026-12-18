# Xcash MVP

An original Philippine peso wallet MVP built with React, TypeScript, ASP.NET Core 10, Entity Framework Core, Identity, and SQL Server.

## Features

- Registration, password login, and secure authentication cookies
- Wallet balances in integer centavos and balanced double-entry journals
- Transfer quote, review, recipient lookup, idempotency, and concurrent transfer handling
- Transaction history showing whether money was sent or received, the other user's name, reference number, date, amount, and status
- Authenticator-app TOTP MFA and WebAuthn passkeys
- Responsive desktop and mobile interface

Each newly registered account receives **₱1,000.00 in development funds** through a balanced development clearing journal. This is a demo wallet and does not connect to real payments or hold real customer funds.

## Run locally with Docker

Requirements: Docker Desktop running its Linux engine. Docker Compose starts the SQL Server database, ASP.NET API, and React UI together.

Create the local environment file once, if it does not already exist:

```powershell
Copy-Item .env.example .env
notepad .env
```

Set `MSSQL_SA_PASSWORD` in `.env` to a strong, development-only SQL Server password. Keep `.env` private; it is ignored by Git.

From the project root, build and run the full app with one command:

```powershell
docker compose up --build
```

Open <http://localhost:8080>. The API applies EF Core migrations at startup. The database is also available to local database tools at `localhost,14330`.

Press **Ctrl+C** to stop the foreground Compose run. `docker compose down` stops the stack while preserving the database volume; `docker compose down -v` also deletes the local database data.

The containerized API runs in Development mode so local passkey defaults work. Azure App Service uses Production mode and its separately configured passkey and SQL settings.

If Docker reports that it cannot open `//./pipe/dockerDesktopLinuxEngine`, start Docker Desktop, wait for its Linux engine, and retry the command from the project root.

## Azure App Service deployment

Azure uses one Linux ASP.NET Core Web App for the API and React static files, with Azure SQL as the database. The app serves React at `/` and API routes under `/api/v1` on the same origin.

Configure the Web App connection string named `SqlServer` (type `SQLAzure`) and production settings for `ASPNETCORE_ENVIRONMENT`, forwarded headers, and passkey RP ID/origin. Allow the Web App's outbound addresses in the Azure SQL firewall. Do not commit connection strings, SQL passwords, or publishing credentials.

Deployment details and the manual ZIP publishing script are in [AZURE_DEPLOYMENT.md](AZURE_DEPLOYMENT.md). GitHub Actions CI/CD is configured in `.github/workflows/deploy-azure.yml`; it builds on pushes to the `azure-deploy` branch and deploys to the Web App. The current workflow uses `AZURE_WEBAPP_PUBLISH_PROFILE` as a GitHub Actions secret, so SCM Basic Auth Publishing Credentials must be enabled in App Service for that authentication method. OpenID Connect is the more secure alternative.

## Verification results

Results below distinguish current checks from the saved SQL Server concurrency run. The SQL Server race tests were last recorded on **December 17, 2026**; they were not rerun on December 18 because the Docker engine was unavailable in this environment.

| Check | Result | Notes |
| --- | --- | --- |
| ASP.NET API build (Dec 18, 2026) | Passed | `dotnet build ... --no-restore`; 0 warnings, 0 errors |
| React production build (Dec 18, 2026) | Passed | `npm run build` (`tsc -b` and Vite build) |
| Non-SQL automated tests (Dec 18, 2026; before test reorganization) | Passed: 8/8 | Historical run of the previous xUnit unit suite; the current NUnit suite was not rerun after reorganization |
| SQL Server concurrency tests (Dec 17, 2026) | Passed: 4/4 | All scenarios reported zero observed SQL deadlocks; journals were balanced |

SQL Server concurrency run details from `backend/PhilippineWallet.Tests/Results-20261217-193454-505/round-1.trx`:

| Scenario | Concurrent requests | Successful transfers | Other outcomes | Deadlocks |
| --- | ---: | ---: | --- | ---: |
| Opposite-direction transfers | 20 | 20 | 0 conflicts, 0 errors; both wallets ended at ₱100.00 | 0 |
| Same quote confirmed repeatedly | 20 | 1 | 19 `QUOTE_ALREADY_USED` conflicts | 0 |
| Distinct quotes, sender balance ₱100.00 | 10 | 1 | 9 insufficient-funds responses | 0 |
| Distinct quotes, sender balance ₱100.00 | 20 | 1 | 19 insufficient-funds responses | 0 |

The integration scenarios asserted nonnegative balances, one transfer per accepted quote, matching debit/credit journal lines, and zero observed SQL error 1205 deadlocks. They ran against SQL Server and are separate from the 8 tests that ran without SQL Server on December 18.

To rerun the SQL Server integration suite, start a disposable local SQL Server, set `XCASH_TEST_SQL` to its connection string, then run:

```powershell
dotnet test backend/PhilippineWallet.Tests/PhilippineWallet.Tests.csproj --filter "Database=SqlServer"
```

## Build without Docker

```powershell
dotnet build PhilippineWallet.slnx
cd frontend
npm ci
npm run build
```

## Backend tests in Visual Studio

The solution groups both test projects under **backend/tests**. Test Explorer shows the NUnit **MoneyParsingTests** unit suite separately from the xUnit **TransferConcurrencyTests** SQL Server integration suite. The old empty placeholder and duplicate money tests have been removed.

For the integration suite, select the repository-level `xcash-tests.runsettings` as the solution-wide runsettings file in **Test → Configure Run Settings**. It supplies a local `(localdb)\MSSQLLocalDB` connection. The integration tests create a uniquely named database and remove it when complete. Without LocalDB, run the NUnit project by itself or set `XCASH_TEST_SQL` to a disposable local SQL Server before running the xUnit project.

Run the unit suite with:

```powershell
dotnet test backend/PhilippineWallet.NUnitTests/PhilippineWallet.NUnitTests.csproj
```

Run only the SQL Server integration cases with:

```powershell
dotnet test backend/PhilippineWallet.Tests/PhilippineWallet.Tests.csproj --filter "Database=SqlServer"
```

## Security and scope

This is an MVP, not a production payment service. It has not undergone independent security review, penetration testing, licensing analysis, or regulatory approval. Do not use it for real funds or customer data without payment-provider authorization, KYC and AML/CFT controls, legal review, and a production security assessment.
