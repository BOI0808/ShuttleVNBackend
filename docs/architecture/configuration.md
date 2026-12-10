# Configuration and secrets

Non-secret defaults stay in API `appsettings.json` and `appsettings.Development.json`.
Secrets live in an ignored `.env` at repository root. Copy `.env.example` for a new checkout, then supply real values
locally. `__` separates configuration sections.

The API loads `.env` before creating its host, searching application parent
directories. This supports IDE launches, `dotnet run`, and EF CLI startup.
Existing process environment variables override `.env`; command-line configuration
keeps normal ASP.NET Core precedence. Variable expansion is disabled to preserve
literal `$` in credentials. Quote secret values with single quotes.

Docker Compose injects `.env` through `env_file`. Dotenv files are excluded from
Docker build context and are not copied to published application output. For
production deployments, inject equivalent environment variables through the
platform's secret store; do not bake credentials into images.

Secret keys:

- `ConnectionStrings__DefaultConnection`
- `ConnectionStrings__Debug` (optional alternate connection)
- `DefaultAdmin__Password`
- `EmailService__ApiKey` (Resend)
- `EmailService__Smtp__Username`
- `EmailService__Smtp__Password`
- `Assistant__ApiKey` (OpenAI-compatible endpoint used by the advisory chatbot)
- `Assistant__BaseUrl` (endpoint base URL, e.g. `https://api.openai.com/v1`)
- `Assistant__Model` (model name)
- `Assistant__ExtraBody` (raw JSON merged into every chat request; use it to disable
  provider-specific reasoning, e.g. `{"reasoning_effort":"none"}`, when the model only
  supports tool calling with reasoning off)

Only selected email provider needs credentials. Choose provider and SMTP endpoint
in appsettings, or override settings using environment variables such as
`EmailService__Provider=Smtp`.

Account setup link (non-secret) is configured under `AccountSetup`:

- `AccountSetup:FrontendBaseUrl` — absolute `http(s)` origin of the frontend used in the password setup email. Empty in
  `appsettings.json`; `http://localhost:3000` in `appsettings.Development.json`. Set `AccountSetup__FrontendBaseUrl` in
  every deployed environment.
- `AccountSetup:SetPasswordPath` — frontend route, default `/set-password`. The link is
  `{FrontendBaseUrl}{SetPasswordPath}?email=…&token=…`.

An invalid or empty value is reported when the first setup email is sent; the create/resend request fails and rolls
back.

## Data Protection key ring

Cookie authentication (`shuttlevn.auth`) and antiforgery tokens are encrypted with the ASP.NET Core Data Protection key
ring. The ring is stored in PostgreSQL, table `DataProtectionKeys`, through `DataProtectionDbContext`, and the application
name is pinned to `ShuttleVNBackend`.

Reasons:

- The API runs on hosts with an ephemeral filesystem (Render, containers). A container-local ring is regenerated on every
  restart or deploy, so retained cookies fail to decrypt: requests return `403` for CSRF, and the auth ticket logs
  `Unprotect ticket failed`.
- A ring in the database survives deploys, restarts, and scale-out, and lets multiple instances share the same keys.

The key ring is a durable store, not a cache: Data Protection caches the ring in memory (`KeyRingRefreshPeriod`, 24 hours
by default), so database access happens on startup and on refresh, not on every cookie decryption.

`DataProtectionDbContext` is separate from `ShuttleVnDbContext` so the framework table stays out of the domain model and
audit log, and can be migrated alone under its own history table `__DataProtectionMigrationsHistory`. Apply both contexts
before deploying code that depends on the schema:

```bash
dotnet ef database update --project ShuttleVNBackend.Infrastructure --startup-project ShuttleVNBackend.Api --context ShuttleVnDbContext
dotnet ef database update --project ShuttleVNBackend.Infrastructure --startup-project ShuttleVNBackend.Api --context DataProtectionDbContext
```

Rotating or losing the key ring invalidates all existing cookies. Clients recover automatically: `CsrfProtectionMiddleware`
deletes rejected antiforgery cookies and the next safe request issues a fresh token pair, and a failed auth ticket only
means the user signs in again.
