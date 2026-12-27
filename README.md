# LocalConnect + BizAssist

Community discovery and small-business management for local customers and businesses.

## Product vision
LocalConnect helps people discover local businesses, services and opportunities. BizAssist gives business owners practical tools to manage their public presence, products/services, customer enquiries, quotations and invoices.

- Customer/community access is free.
- Businesses can start with a free listing, with optional paid tools and visibility planned as configurable subscriptions.
- Android is the first target, followed by iOS and Web.
- The platform is designed for English and isiXhosa-friendly experiences, accessibility and low-friction use.

## Technology
- Flutter + Dart, Riverpod, GoRouter, Dio and Kite UI components/design tokens
- ASP.NET Core Web API + C# using Clean Architecture
- PostgreSQL + Entity Framework Core
- Railway for API/database hosting and deployed Flutter Web

## Repository status
Implemented against the API and PostgreSQL: registration, sign-in and rotating refresh tokens; customer and business profiles; verified listings with search, category and town filters; saved businesses; enquiries and replies; quotations with accept/decline; the BizAssist dashboard and catalogue; admin verification, moderation and audit history.

Not implemented yet: invoices, payments, subscriptions and AI features.

## Run and test
```bash
# API tests (needs Docker for a throwaway PostgreSQL)
dotnet test --solution LocalConnect.slnx -c Release

# Flutter checks
cd apps/localconnect_app && flutter analyze && flutter test

# Browser journey against a running web app and API (creates and then suspends test accounts)
uv run --with playwright==1.57.0 playwright install --with-deps chromium
WEB_URL=... ADMIN_EMAIL=... ADMIN_PASSWORD=... uv run tests/e2e/journey.py
```
CI builds the solution but does not run the .NET tests yet; add `dotnet test --solution LocalConnect.slnx` to the workflow.

## Configuration (API)
| Variable | Purpose |
| --- | --- |
| `DATABASE_URL` | PostgreSQL connection |
| `Jwt__Key` | Token signing key, at least 32 characters |
| `Cors__AllowedOrigins__0` | Web app origin |
| `Admin__Email`, `Admin__Password` | Create the first administrator; used only while none exists |

Run `dotnet LocalConnect.Api.dll --migrate` before each release. `/health/ready` returns 503 while migrations are pending. The web app takes the API address at build time through `API_BASE_URL`.

See [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) for the product and release blueprint and [docs/FLUTTER_FOUNDATION_INTEGRATION.md](docs/FLUTTER_FOUNDATION_INTEGRATION.md) for the theme and foundation decisions.

## Important implementation rules
- The API is authoritative for authentication, validation, authorization and business rules.
- Business data is tenant-scoped and every request is authorized server-side.
- No secrets, database credentials or AI keys are committed to source control or embedded in Flutter.
- Demo/mock authentication must never be used as production authentication.
- A feature is only considered complete after its deployed end-to-end journey is verified.

## Licence
Project-specific code and assets will receive an explicit licence before public commercial distribution. Third-party components retain their original licences and required notices. Kite's MIT notice is retained in [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).

## Delivery
1. Repository foundation and CI
2. ASP.NET Core API, PostgreSQL schema and migrations
3. Flutter design system and responsive navigation
4. Authentication, profiles and role-based access
5. LocalConnect discovery and customer enquiries
6. BizAssist business workspace, listings and quotations
7. Administration, moderation and audit
8. Railway deployment and end-to-end acceptance
