# AWG Ambassador employee portal

Internal employee and operations portal for AWG Ambassador in Las Vegas. Open `AwgPortal.sln` in Visual Studio 2026 with the ASP.NET workload. The solution targets .NET 10. The client uses React, TypeScript, Vite and Tailwind CSS.

## Local development

Prerequisites are the .NET 10 SDK and Node.js 24. From the repository root, run:

```powershell
dotnet restore
dotnet run --project src/AwgPortal.Api
```

In a second terminal run:

```powershell
cd client
npm ci
npm run dev
```

Open http://localhost:5173. Swagger is at http://localhost:5080/swagger. The Development profile seeds fictional accounts and records in a local SQLite file. All four demo accounts use `PortalDemo!2026`.

| Role | Account |
| --- | --- |
| Employee | employee@awg.example |
| Second employee | employee2@awg.example |
| Manager | manager@awg.example |
| Administrator | admin@awg.example |

For SQL Server in Development, set `LocalDatabase=SqlServer` before starting the API. The default SQL development connection targets SQL Server LocalDB. To use another SQL Server instance, set `ConnectionStrings__Portal` to its connection string.

## Workflows and permissions

- Employees can create and cancel their own pending time-off requests. Management can approve or deny them and view the monthly calendar.
- Management drafts, issues and edits disciplinary notices. Employees see their own issued notices and can acknowledge receipt and submit a written response. Editing an issued notice clears its current acknowledgment. The audit history keeps the prior versions, actor IDs and timestamps.
- Payroll inquiries and suggestions are employee-owned. Management can respond and update status. Replies remain in the history.
- Employees volunteer for shift openings, and management confirms one volunteer. The database concurrency token rejects a second competing award.
- Management drafts and publishes announcements, with per-employee acknowledgment tracking when enabled.
- Employees can log and view their own found-property reports. Management can see all reports, access the confidential passenger field and mark items returned. Use the dedicated confidential field for passenger details.
- All users can access the employee directory and resources. Managers and administrators maintain resources and events. Administrators use Company > Accounts to create accounts, edit roles, deactivate or reactivate sign-in, and delete accounts. Deletion removes sign-in access and keeps historical records and the reserved email. Role or access changes invalidate existing sessions.
- Las Vegas events use Pacific dates, optional estimated attendance, and explicit demonstration labels. Event storage carries source metadata and an optional external key for deduplicating records when a provider adapter is connected. The MVP includes manual entry and demo records.

## Tests and deployment

```powershell
dotnet test
dotnet publish src/AwgPortal.Api -c Release -o work/publish
```

Publishing builds and bundles the frontend by default. The included multi-stage Dockerfile also produces a single image that serves both the app and the API on port 8080.

Azure App Service configuration is in `deploy/appservice.bicep`. It targets an existing Linux App Service plan and an existing Azure SQL database. Supply a registry image the App Service can pull, the Azure SQL connection string and a high-entropy JWT key of at least 32 bytes. Set App Service access restrictions or private networking for your internal audience. The app listens on port 8080 and exposes `/health` for the App Service health check. The App Service HTTPS-only setting terminates TLS at the platform.

Production uses SQL Server and initializes the schema with the included EF Core migrations. Set `Bootstrap__Email` and `Bootstrap__Password` to create the initial administrator, then clear the bootstrap settings once the account exists. Keep production configuration values in App Service settings or Key Vault references. Use a shared JWT signing key across instances. Production runs with demo seeding and Swagger off by default.

For controlled migrations, generate and apply an EF migration script with a deployment identity, start the app with role/bootstrap initialization once, then set `Database__Initialize=false` for an application identity with only runtime data permissions.

