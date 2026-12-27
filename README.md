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
The repository is progressing from foundation into feature implementation. The Kite UI package is now pinned to a reviewed MIT-licensed upstream commit and adapted to LocalConnect's green brand palette. Authentication, marketplace, BizAssist and administration workflows are still under implementation; the app must not be described as beta-ready until the deployed database-backed acceptance journeys pass.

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
