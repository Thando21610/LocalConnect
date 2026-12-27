# Flutter foundation integration decisions

## Reference inspected
- Source: https://github.com/ssoad/flutter_riverpod_clean_architecture
- License: MIT; notice retained in `THIRD_PARTY_NOTICES.md`.
- Evaluated: 27 December 2026.

## Adopted selectively
LocalConnect keeps its existing Flutter application entry point and responsive navigation. The package foundation is extended with secure token storage, connectivity, caching, localization, functional result types and test mocking. The existing Riverpod, GoRouter and Dio choices are retained.

## Explicitly excluded
The upstream authentication remote data source simulates login and registration and returns mock user records. That implementation is excluded. LocalConnect authentication must call the LocalConnect ASP.NET Core API and must never silently authenticate with demo credentials.

The upstream sample tasks, posts, surveys, chat examples and integration gallery are not copied as product features. LocalConnect will implement its own discovery, business workspace, enquiries and administration use cases.

## Theme
The existing LocalConnect Material 3 theme remains the app theme boundary. The selected visual theme will be customized and integrated there once supplied, without importing upstream demo branding or unrelated screens.

## API client
Dio is centralized through Riverpod. Access tokens are read from platform secure storage and attached as bearer credentials when present. No token is generated or fabricated by the client. The API base URL can be overridden at build time with `API_BASE_URL`.
