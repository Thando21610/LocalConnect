# LocalConnect + BizAssist

Community discovery and small-business management for local customers and businesses.

## Product vision
LocalConnect helps people discover local businesses, services and opportunities. BizAssist gives business owners practical tools to manage their public presence, products/services, customer enquiries, quotations and invoices.

- Customer/community access is free.
- Businesses can start with a free listing, with optional paid tools and visibility planned as configurable subscriptions.
- Android is the first target, followed by iOS and Web.
- The platform is designed for English and isiXhosa-friendly experiences, accessibility and low-friction use.

## Technology
- Flutter + Dart, Material 3, Riverpod, GoRouter and Dio
- ASP.NET Core Web API + C# using Clean Architecture
- PostgreSQL + Entity Framework Core
- Railway for API/database hosting and deployed Flutter Web

## Repository status
This repository is at the foundation and architecture-planning stage. The architecture blueprint defines the product use cases, domain model, API direction, responsive UX requirements, Railway deployment contract and end-to-end acceptance journeys.

See [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) for the implementation blueprint.

## Important implementation rules
- The API is authoritative for authentication, validation, authorization and business rules.
- Business data is tenant-scoped and every request is authorized server-side.
- No secrets, database credentials or AI keys are committed to source control or embedded in Flutter.
- Demo/mock authentication must never be used as production authentication.
- A feature is only considered complete after its deployed end-to-end journey is verified.

## Licence
Project-specific code and assets will receive an explicit licence before public commercial distribution. Third-party components retain their original licences and required notices. The selected Flutter starter is MIT-licensed; retain its copyright and permission notice for any substantial reused portions.

## Delivery
1. Repository foundation and CI
2. ASP.NET Core API, PostgreSQL schema and migrations
3. Flutter app foundation, design system and responsive navigation
4. Authentication, profiles and role-based access
5. LocalConnect discovery and customer enquiries
6. BizAssist business workspace and documents
7. Administration and moderation
8. AI-assisted capabilities
9. Railway deployment and end-to-end acceptance