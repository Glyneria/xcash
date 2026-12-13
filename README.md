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

Requirements: .NET 10 SDK, Node.js 22+, Docker Desktop.

Start SQL Server:

```powershell
docker start xcash-sql
```

Start the API:

```powershell
cd backend/PhilippineWallet.Api
dotnet run --urls http://localhost:5000
```

Start the frontend:

```powershell
cd frontend
npm run dev
```

Open `http://localhost:5173`.

## Build

```powershell
dotnet build PhilippineWallet.slnx
cd frontend
npm run build
```

## Important security note

The implementation is an MVP and has not undergone licensing, independent security review, penetration testing, or production regulatory approval. Before real funds: complete provider authorization, KYC, AML/CFT controls, payment licensing analysis, and Azure security architecture.
