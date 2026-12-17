# Deploy Xcash to Azure App Service

This project can run as one ASP.NET Core Web App serving both the React frontend and API. The browser calls the API on the same origin under `/api/v1`.

## Prepare a deployment package

From the project root in PowerShell, run:

```powershell
.\publish-azure.ps1
```

The script installs locked frontend dependencies, builds React, publishes the ASP.NET API, copies the frontend build into the published `wwwroot`, and creates `artifacts/xcash.zip` with Linux-compatible ZIP paths.

Deploy the package with Azure CLI:

```powershell
az webapp deploy --resource-group "YOUR_RESOURCE_GROUP" --name "YOUR_WEB_APP" --src-path ".\artifacts\xcash.zip" --type zip --clean true
```

## App Service configuration

In **App Service → Settings → Environment variables**, configure:

- **Connection string** named `SqlServer`, type `SQLAzure`, with the full Azure SQL connection string. Alternatively, use an app setting named `ConnectionStrings__SqlServer`.
- `ASPNETCORE_ENVIRONMENT` = `Production`
- `ASPNETCORE_FORWARDEDHEADERS_ENABLED` = `true`
- `Passkeys__RpId` = the host name only, such as `your-app.azurewebsites.net`
- `Passkeys__Origins__0` = the full HTTPS origin, such as `https://your-app.azurewebsites.net`

Enable **HTTPS Only** for the Web App. Keep the SQL password in App Service configuration; do not put it in source code or commit it to Git.

In the Azure SQL server networking settings, allow the Web App's outbound IPv4 addresses. The app runs EF Core migrations during startup, so the SQL login must have permission to apply schema migrations.

For local development, keep using the existing Development configuration and Vite proxy. Azure settings are supplied by App Service and do not need to be added to `.env` or committed files.
