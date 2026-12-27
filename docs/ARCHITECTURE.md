# LocalConnect + BizAssist — Architecture and Delivery Blueprint

## Product objective
Build a commercial, multi-platform community discovery and small-business operations platform. Public/customer access is free. Businesses can start with a free listing and upgrade to paid tools and visibility. Monetisation and subscription prices must be configurable; no illustrative price is treated as a confirmed market price.

## Target architecture
- Client: Flutter (Dart), Android first, then iOS and Flutter Web.
- Client architecture: feature-first Clean Architecture; presentation, domain, data and dependency-injection boundaries; Riverpod state management; GoRouter navigation; Dio HTTP client.
- Backend: ASP.NET Core Web API on the current supported .NET LTS, C#; Clean Architecture with API, Application, Domain and Infrastructure boundaries.
- Persistence: PostgreSQL with EF Core migrations. The API is the authority for validation, permissions and business rules.
- Hosting: Railway services for API and PostgreSQL; Flutter Web served as a separately deployed web artifact/service. Mobile builds are distributed separately.
- Integrations: email/notification and AI providers behind interfaces and configuration. No API secrets in Flutter or source control.

## Product areas and use cases
### Visitor and customer — LocalConnect
1. Browse public categories and local businesses without an account.
2. Search by business name, category, service and location.
3. View a business profile, opening information, products/services and contact options.
4. Register, sign in, manage profile and save favourites.
5. Send an enquiry and view its status/history.
6. Report inaccurate or inappropriate listings.

### Business owner/staff — BizAssist
1. Register a business and submit verification details.
2. Create and maintain business profile, locations, hours and categories.
3. Publish, edit, pause and archive products/services.
4. Receive and manage customer enquiries.
5. Prepare and send quotations; track draft, sent, accepted, declined and expired states.
6. Create invoices and record payment status (payment-provider integration is a later, separately secured milestone).
7. View basic activity and enquiry analytics.
8. Manage team members and permissions where enabled.
9. Manage subscription plan and listing visibility.

### Platform administrator
1. Review and approve/reject business verification.
2. Moderate business listings, products and reports.
3. Suspend/reactivate accounts and listings with an audit trail.
4. Manage categories, service areas and configurable plans.
5. View operational and platform-level reporting.

### AI-assisted capabilities (phased, provider-independent)
- Natural-language search over published listings.
- Listing/profile and promotional copy suggestions with user review before publishing.
- Enquiry summarisation and suggested replies.
- English and isiXhosa-friendly interaction design; language support must be tested rather than assumed.
- Voice input as an enhancement, never the only way to use a feature.
- AI calls are server-side, rate-limited, observable and subject to cost controls. Never send secrets or unnecessary personal data to an AI provider.

## Core domain model (initial)
- User, Role, UserRole, RefreshToken/Session
- Business, BusinessMember, BusinessVerification, BusinessLocation
- Category, ServiceArea, Listing
- Product, Service, MediaAsset
- Favourite, Enquiry, EnquiryMessage
- Quote, QuoteLine, Invoice, InvoiceLine, PaymentRecord
- SubscriptionPlan, BusinessSubscription
- Notification, ModerationReport, AuditEvent

All tenant-owned business records must be scoped by BusinessId and checked on the server. A client-supplied BusinessId is never proof of access. Use UTC timestamps, decimal monetary values with explicit currency, soft-delete only where justified, and audit sensitive administrative changes.

## API contract direction
Version endpoints under /api/v1. Initial endpoint groups:
- /auth/register, /auth/login, /auth/refresh, /auth/logout, /auth/me
- /categories, /businesses, /businesses/{id}, /businesses/{id}/listings
- /favourites
- /enquiries, /business/enquiries
- /business/profile, /business/products, /business/services
- /business/quotes, /business/invoices
- /admin/verifications, /admin/reports, /admin/categories
- /health/live, /health/ready

Use DTOs rather than exposing EF entities. Validate input server-side, return consistent Problem Details errors, paginate/filter list endpoints, and enforce authorization policies for every protected operation. Publish an OpenAPI document and use it to keep Flutter API models aligned.

## Responsive UX and design system
- Material 3 with a single central LocalConnect theme: semantic colour roles, typography scale, spacing, radii, elevation, buttons, inputs, cards, chips, dialogs and status treatments.
- Light and dark themes with contrast/accessibility checks.
- Mobile: bottom navigation for primary customer tasks and compact business navigation.
- Tablet: adaptive navigation rail and two-column content where useful.
- Web/desktop: persistent side navigation, constrained readable content width, responsive data tables and dashboard grids.
- Shared loading, empty, offline, validation, success and error states; never display raw stack traces.
- Forms need labels, keyboard types, validation, focus order and accessible touch targets.
- Support narrow screens without horizontal overflow; test representative phone, tablet and desktop breakpoints.

## End-to-end acceptance journeys
1. Visitor searches a category, opens a business profile and submits an enquiry after registering.
2. Business owner registers, creates a business, submits verification and sees pending status.
3. Administrator approves verification; the business listing becomes publicly discoverable.
4. Business owner publishes a service; customer finds it and sends an enquiry.
5. Business owner responds and creates a quotation; customer can view the quotation status.
6. Business owner updates profile and listing; public view reflects persisted changes after refresh.
7. Unauthorized users cannot access another business's enquiries, quotations or invoices.
8. Administrator suspends a listing; it no longer appears in public search.
9. Logout and expired-session flows return the user to authentication safely.
10. The same critical journeys work on mobile and web against the deployed API.

## Railway deployment contract
Required service separation:
- localconnect-api: ASP.NET Core service, listens on Railway's injected PORT (or configured ASP.NET Core URL), exposes health endpoints.
- localconnect-db: managed PostgreSQL service; connection string injected as a Railway variable, never committed.
- localconnect-web: Flutter Web build served by a static web server/container. Configure the API base URL at build time and use HTTPS.
- Apply EF Core migrations as a controlled release/deployment step; do not run destructive migrations automatically on every app start.
- Configure CORS for the deployed web origin, secure cookies/tokens as appropriate, HTTPS, rate limits, structured logs and readiness checks.
- Provide separate development/staging/production variables. Do not commit credentials, signing keys, database URLs or AI keys.

## Quality gates
- Flutter: format, analyze, unit tests for use cases/repositories, widget tests for responsive states, integration tests for critical journeys.
- .NET: build, unit tests, API integration tests against PostgreSQL, authorization/tenant-isolation tests.
- Deployment: health/live and health/ready, smoke tests, browser E2E, mobile API connectivity and persisted-data verification.
- A workflow is only marked verified after the deployed environment has passed the corresponding test. GitHub source inspection alone is not runtime verification.

## Delivery sequence
1. Repository foundation, licence notices, project structure and CI.
2. Backend foundation, database, migrations, health and OpenAPI.
3. Flutter foundation, app identity, design system, responsive shell and API configuration.
4. Authentication, profiles and role-based navigation.
5. LocalConnect discovery, business profiles and enquiries.
6. BizAssist business workspace, listings, quotations and invoices.
7. Administration, moderation and audit.
8. AI-assisted features behind server-side interfaces and cost controls.
9. Railway deployment, observability, security review and E2E acceptance.

## Starter-template due diligence
The MIT-licensed Flutter Riverpod Clean Architecture template is a possible source of reusable structure and platform configuration. Its current authentication remote data source contains simulated/mock login and registration, and its repository stores the user ID as a placeholder token. Those paths must not be used as production authentication. Reuse is conditional on replacing mock behavior with the LocalConnect API, reviewing all dependencies and notices, and validating Android/iOS/Web builds and tests. Keep the upstream MIT copyright and permission notice when reusing substantial portions.