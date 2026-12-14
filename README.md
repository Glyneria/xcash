# Xcash MVP

An original Philippine Peso wallet MVP built with React, TypeScript, ASP.NET Core 10, Entity Framework Core, Identity, and SQL Server.

## Development MVP scope

- Identity registration and secure cookie login
- HttpOnly SameSite authentication cookie
- PHP wallet with integer-centavo money representation
- Balanced double-entry initial funding and transfer journals
- Transfer quotes, recipient resolution, review confirmation, and idempotency
- Wallet dashboard and transaction history
- Responsive desktop/mobile UI
- Account Profile page with account and security information
- Authenticator-app TOTP MFA setup and verification
- WebAuthn passkey registration, login, listing, and revocation

This MVP uses **clearly labeled development funding**: each newly registered account receives ₱1,000.00 through a balanced development clearing journal. It is not real payment capability and must not be used for real customer funds.

## Run locally

Requirements: .NET 10 SDK, Node.js 22+, and Docker Desktop running its Linux engine.

Create the local environment file if you do not already have one, then set a development-only SQL Server password. Use the same password for the database and API connection below:

```powershell
if (-not (Test-Path .env)) { Copy-Item .env.example .env }
notepad .env
```

Start the Compose database and wait until it reports healthy:

```powershell
docker compose up -d db
docker compose ps
```

The database is exposed to host applications on port `14330`. Set the API connection string to match the `MSSQL_SA_PASSWORD` value in `.env`, then start the API:

```powershell
$env:ConnectionStrings__SqlServer = "Server=localhost,14330;Database=PhilippineWallet;User Id=sa;Password=<MSSQL_SA_PASSWORD from .env>;TrustServerCertificate=True;Encrypt=True"
cd backend/PhilippineWallet.Api
dotnet run --urls http://localhost:5000
```

Start the frontend:

```powershell
cd frontend
npm run dev
```

Open `http://localhost:5173`.

## Run the entire app in Docker

Requirements: Docker Desktop running its Linux engine, with several GB of free disk space. From the repository root, create a local environment file if needed and set a strong development-only SQL Server password in it:

```powershell
if (-not (Test-Path .env)) { Copy-Item .env.example .env }
notepad .env
```

Confirm Docker Desktop has finished starting before running Compose. This command should show server information:

```powershell
docker info
```

Then build and start SQL Server, the API, and the frontend together:

```powershell
docker compose up --build -d
```

Open `http://localhost:8080`. SQL Server is published for host tools on `localhost,14330`. The API applies database migrations automatically at startup. To inspect startup output:

```powershell
docker compose logs -f
```

Stop the app without deleting the database volume:

```powershell
docker compose down
```

The local `.env` file contains the database password and should not be committed.

If Docker reports that it cannot open `//./pipe/dockerDesktopLinuxEngine`, the Docker Desktop Linux engine is not running or ready yet. Start Docker Desktop, wait for the engine to finish starting, confirm `docker info` succeeds, then rerun `docker compose up --build -d` from the repository root. Do not add a trailing backslash to the PowerShell command.

## Build

```powershell
dotnet build PhilippineWallet.slnx
cd frontend
npm run build
```

## Important security note

The implementation is an MVP and has not undergone licensing, independent security review, penetration testing, or production regulatory approval. Before real funds: complete provider authorization, KYC, AML/CFT controls, payment licensing analysis, and Azure security architecture.
