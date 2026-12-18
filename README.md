# MailFlow

MailFlow is a .NET 8 and React/TypeScript email campaign management application. The repository contains a layered API, a SQL Server data model, JWT authentication, contact/group/template management, scheduled campaign jobs, an SMTP settings screen, and a responsive dashboard.

## Project layout

- `backend/MailFlow.API` — ASP.NET Core API, JWT, Swagger, controllers and Hangfire host.
- `backend/MailFlow.Business` — business layer.
- `backend/MailFlow.Entities` — domain entities and enums.
- `backend/MailFlow.DataAccess` — EF Core SQL Server DbContext and mappings.
- `backend/MailFlow.Core` — shared core layer.
- `backend/MailFlow.Tests` — API controller tests using an isolated in-memory SQLite database.
- `frontend` — React, TypeScript and Vite application.

## Requirements

- .NET 8 SDK
- Node.js 20.19+ and npm
- SQL Server instance with the existing `MailFlow` database

The application does not create, drop, or recreate the application database. Hangfire uses its own SQL Server tables in the configured database and does not delete application data.

## Configure the API (PowerShell)

From the project root:

```powershell
dotnet user-secrets set "Jwt:Key" ([Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(48))) --project .\backend\MailFlow.API
dotnet user-secrets set "ConnectionStrings:MailFlow" "Server=.;Database=MailFlow;Trusted_Connection=True;TrustServerCertificate=True;" --project .\backend\MailFlow.API
```

Replace the connection string with your SQL Server instance and authentication settings. Do not put production signing keys or SMTP credentials in source control. The API refuses to start when the JWT signing key is missing or shorter than 32 bytes.

Configure the frontend origin in `backend/MailFlow.API/appsettings.json` if Vite uses a different port. Set `Frontend:BaseUrl` to the frontend's public URL for unsubscribe links.

## Database migrations

After creating the migration, confirm that the connection string points to the existing `MailFlow` database before applying it.

```powershell
dotnet ef migrations add InitialCreate --project .\backend\MailFlow.DataAccess --startup-project .\backend\MailFlow.API
$env:ConnectionStrings__MailFlow = "Server=.;Database=MailFlow;Trusted_Connection=True;TrustServerCertificate=True;"
dotnet ef migrations list --project .\backend\MailFlow.DataAccess --startup-project .\backend\MailFlow.API
dotnet ef database update --project .\backend\MailFlow.DataAccess --startup-project .\backend\MailFlow.API
```

The API uses migrations; it does not call `EnsureCreated`, `EnsureDeleted`, or `DropDatabase`.

## Run locally

Terminal 1:

```powershell
dotnet run --project .\backend\MailFlow.API --urls http://localhost:5000
```

Open Swagger at `http://localhost:5000/swagger` and health status at `http://localhost:5000/health`.

Terminal 2:

```powershell
Set-Location .\frontend
npm install
npm run dev
```

Vite runs at `http://localhost:5173` by default. Change `VITE_API_URL` in `frontend/.env` if the API runs elsewhere.

## Authentication and API

Register with `POST /api/auth/register`, sign in with `POST /api/auth/login`, and use `GET /api/auth/me` to verify the current user. Send the returned JWT as `Authorization: Bearer <token>`. Protected records are scoped to that user.

Main routes:

- `/api/contacts` — paginated contacts, create/update/delete and CSV export.
- `/api/contact-groups` — list/create groups and add/remove members.
- `/api/email-templates` — list/create/update/delete sanitized HTML templates.
- `/api/campaigns` — create/list/detail and cancel draft or scheduled campaigns.
- `/api/email-accounts` — read/update SMTP configuration and send a test message.
- `/api/email-logs` — paginated delivery logs.
- `/api/dashboard` — database-backed summary, optional `from` and `to` date filters.
- `/api/unsubscribes` — revoke a subscription with an unpredictable one-time token.
- `/hangfire` — Hangfire dashboard, restricted to an authenticated principal.

Campaigns can be saved as drafts, sent immediately, or scheduled. Hangfire stores scheduled jobs in SQL Server. Delivery only targets active, subscribed contacts in the selected group (or all eligible contacts); addresses are checked again at send time. Each recipient is attempted a maximum of twice, and results are recorded. A real SMTP connection is required before actual email can be delivered. Use a group with only the intended test contact to avoid mailing every subscribed contact.

## SMTP

Configure sender name/address, SMTP host, port, username, password and TLS in the authenticated SMTP settings page. The SMTP password is protected with ASP.NET Core Data Protection, never returned by the API, and can be changed without revealing the old value. Use the test-email form to send a real test message to an address you control. No SMTP account is preconfigured.

For Gmail, use `smtp.gmail.com`, port `587`, TLS enabled, and the full Gmail address as both sender and SMTP username. Google may require an app password; create one only after enabling 2-Step Verification, and enter that app password in MailFlow instead of your regular Google password. Google's account policies may restrict app passwords. See [Gmail SMTP settings](https://support.google.com/mail/answer/7104828) and [Google app passwords](https://support.google.com/accounts/answer/185833).

If a local Development machine cannot reach certificate revocation endpoints (CRL/OCSP), first check its clock and try another network. As a local-only diagnostic workaround, set `dotnet user-secrets set "Smtp:SkipCertificateRevocationCheck" "true" --project .\backend\MailFlow.API`. This skips only revocation-status checks; the certificate chain and hostname are still validated. Do not enable this setting in production. Remove it after testing with `dotnet user-secrets remove "Smtp:SkipCertificateRevocationCheck" --project .\backend\MailFlow.API`.

For production, persist and protect ASP.NET Core Data Protection keys across restarts/deployments, restrict access to the key ring, use HTTPS, set a strong private JWT key, and configure SQL Server network and backup policies.

## Tests and builds

From the project root:

```powershell
dotnet test .\MailFlow.slnx
npm --prefix .\frontend run build
```
