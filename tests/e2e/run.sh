#!/usr/bin/env bash
# Runs the browser journey against a throwaway database and locally built API and web.
# Needs docker, the .NET SDK, Flutter, uv and Chromium (see docs/TESTING.md).
# Uses ports 5433, 5080 and 8080. Never touches a deployed environment.
set -euo pipefail
cd "$(dirname "$0")/../.."

DB=localconnect-e2e-db
WEB=localconnect-e2e-web
LOGS="${LOGS_DIR:-/tmp/localconnect-e2e}"
mkdir -p "$LOGS"
API_PID=""
cleanup() {
  [ -n "$API_PID" ] && kill "$API_PID" 2>/dev/null || true
  docker rm -f "$DB" "$WEB" >/dev/null 2>&1 || true
}
trap cleanup EXIT

# Fresh secrets every run; nothing here is reused or committed.
DB_PASSWORD="$(openssl rand -hex 16)"
export ADMIN_EMAIL="e2e-admin@example.com"
export ADMIN_PASSWORD="E2e-$(openssl rand -hex 12)-7"
export ConnectionStrings__LocalConnect="Host=127.0.0.1;Port=5433;Database=localconnect;Username=postgres;Password=$DB_PASSWORD"
export DATABASE_URL=""
export Jwt__Key="$(openssl rand -hex 32)"
export Admin__Email="$ADMIN_EMAIL"
export Admin__Password="$ADMIN_PASSWORD"
export Cors__AllowedOrigins__0="http://localhost:8080"
export RateLimits__AuthPerMinute=1000
export RateLimits__RequestsPerMinute=10000
export AI_ENABLED=false
export Logging__LogLevel__Default=Warning
export ASPNETCORE_URLS="http://127.0.0.1:5080"

docker rm -f "$DB" "$WEB" >/dev/null 2>&1 || true
docker run -d --name "$DB" -e POSTGRES_PASSWORD="$DB_PASSWORD" -e POSTGRES_DB=localconnect -p 127.0.0.1:5433:5432 postgres:18-alpine >/dev/null
for _ in $(seq 60); do
  docker exec "$DB" pg_isready -h 127.0.0.1 -U postgres >/dev/null 2>&1 && break
  sleep 1
done

dotnet build src/LocalConnect.Api -c Release --nologo -v quiet
API_DLL="$PWD/src/LocalConnect.Api/bin/Release/net10.0/LocalConnect.Api.dll"
(cd src/LocalConnect.Api && timeout 120 dotnet "$API_DLL" --migrate) >"$LOGS/migrate.log" 2>&1
(cd src/LocalConnect.Api && exec dotnet "$API_DLL") >"$LOGS/api.log" 2>&1 &
API_PID=$!

if [ "${SKIP_WEB_BUILD:-}" != "1" ]; then
  (cd apps/localconnect_app && flutter build web --release --no-wasm-dry-run --no-web-resources-cdn --dart-define=API_BASE_URL=http://localhost:5080)
fi
docker run -d --name "$WEB" -p 127.0.0.1:8080:8080 \
  -v "$PWD/nginx.localconnect.conf:/etc/nginx/conf.d/default.conf:ro" \
  -v "$PWD/apps/localconnect_app/build/web:/usr/share/nginx/html:ro" nginx:alpine >/dev/null

for _ in $(seq 60); do
  curl -fsS -m 2 http://127.0.0.1:5080/health/ready >/dev/null 2>&1 && curl -fsS -m 2 http://127.0.0.1:8080/ >/dev/null 2>&1 && break
  sleep 1
done

WEB_URL=http://localhost:8080 timeout "${JOURNEY_TIMEOUT:-2400}" uv run tests/e2e/journey.py
