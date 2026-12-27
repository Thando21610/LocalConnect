# Testing, configuration and release

## Prerequisites
.NET SDK 10, Flutter 3.50.4 (the version `Dockerfile.web` uses), Docker, and `uv` for the browser journeys.

## Checks
```bash
dotnet test --solution LocalConnect.slnx -c Release          # API tests, throwaway PostgreSQL in Docker
cd apps/localconnect_app && flutter analyze && flutter test  # static analysis and widget tests

uv run --with playwright==1.57.0 playwright install --with-deps chromium   # once
tests/e2e/run.sh                                             # browser journeys
```

`tests/e2e/run.sh` starts a PostgreSQL container, the API on port 5080 and the web build on port 8080, runs
`journey.py`, then removes the containers. `SKIP_WEB_BUILD=1` reuses an earlier build made by the script.
Screenshots go to `/tmp/e2e-shots`, logs to `/tmp/localconnect-e2e`.

**Never point tests at a deployed environment.** The journey writes data and refuses any host but localhost.
The web build it leaves in `build/web` points at `http://localhost:5080`; do not ship it.

## Test accounts
There are no stored test accounts or passwords. Each run generates an administrator password and registers
synthetic `@example.com` users. The database is discarded at the end.

## Location
- The app asks for location only when the user taps **Near me**, or **Use my current location as the business location**.
- Coordinates are rounded to 3 decimals (about 100 m) and sent in the body of `POST /api/v1/businesses/nearby`,
  not in the URL. The API does not store or log a searcher's position.
- A business appears in nearby results only if it has coordinates. Owners or administrators enter them.
- There is no geocoder: street addresses are not converted to coordinates. Adding one needs a provider, a key,
  usage limits and a privacy notice.
- Without permission, search by text, category and town still works. Browsers require HTTPS (or localhost).

## Manual EFT subscriptions
Nothing is seeded. Until an administrator fills these in, owners see that EFT payments are not set up.

1. **Admin > Payments > Edit banking details**: account name, bank, account number, branch code, instructions and
   the free catalogue item limit (blank means unlimited).
2. **Add plan**: name, price in rand, duration in days, item limit and whether the listing is featured.

An owner chooses a plan, pays by EFT using the unique reference, and uploads a PDF, PNG or JPEG of at most 5 MB.
The plan starts only when an administrator checks the bank account and approves the payment. No bank is contacted
and no payment is detected automatically. Proofs are stored in PostgreSQL.

## Assistant (Groq)
| Variable | Purpose |
| --- | --- |
| `AI_ENABLED` | `true` to call Groq |
| `GROQ_API_KEY`, `GROQ_MODEL` | Server-side only; never in the web build |
| `RateLimits__AssistantPerMinute` | Per user, default 6 |
| `RateLimits__AssistantPerDay` | Whole service, default 500 |

The model only picks from verified directory listings. When it is off, fails or takes over 10 seconds, the API
answers with a keyword match. The browser journeys cover the keyword path, not a live Groq call.

## Release
1. Merge only with green checks.
2. Back up the production database. The `AdminLocationBilling` migration only adds tables and columns.
3. Deploy the API first: its pre-deploy step runs `dotnet LocalConnect.Api.dll --migrate`.
4. Check `/health/ready`, then deploy the web service (`Dockerfile.web`, build argument `API_BASE_URL`).
5. Read-only smoke check: the home page loads and lists categories. Do not send test enquiries to production.
6. Configure banking details and plans when the real values are known.
