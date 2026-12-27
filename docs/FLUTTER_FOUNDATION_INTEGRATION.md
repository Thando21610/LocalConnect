# Flutter foundation and theme integration

## Reference architecture
- Source: https://github.com/ssoad/flutter_riverpod_clean_architecture
- License: MIT; notice retained in `THIRD_PARTY_NOTICES.md`.
- Evaluated: 27 December 2026.

LocalConnect retains Riverpod, GoRouter, Dio, secure token storage and its own feature-first boundaries. The reference template's simulated authentication is excluded. Production authentication must call the LocalConnect ASP.NET Core API.

## Selected Flutter theme
- Source: https://github.com/ColorlibHQ/kite-flutter-admin-dashboard
- Integrated package: `packages/kite_ui`
- License: MIT; exact upstream notice retained in `THIRD_PARTY_NOTICES.md`.
- Pinned commit: `a208119a4fb2adfcf8b3d243c5bd2bc56b09e1e4`.
- Package dependency is pinned to the reviewed commit rather than tracking a moving branch.
- The package's Flutter SDK floor is 3.41 and Dart SDK floor is 3.11; the current Railway web image uses Flutter 3.50.4.

Kite is an admin-oriented component and design-system foundation. It supplies themed UI components and layout tokens; LocalConnect owns the brand adaptation, public discovery experience, navigation and domain workflows. The LocalConnect theme uses the Kite Shad design tokens with the product's green primary palette and light/dark variants.

## Production boundaries
Kite's README describes a mock-data mode and a separate optional Supabase authentication adapter. Neither is used as LocalConnect production authentication or data access. The app must use the LocalConnect API, secure session storage and server-enforced roles. No Kite demo account or mock business record is a production identity or persisted record.

## API client
Dio is centralized through Riverpod. Access tokens are read from platform secure storage and attached as bearer credentials when present. No token is generated or fabricated by the client. The API base URL can be overridden at build time with `API_BASE_URL`.

## Validation
Theme integration is not considered complete until dependency resolution, Flutter analysis, widget tests, Android build and Flutter Web release build pass. The customer marketplace and BizAssist workflows remain separate functional release gates.
