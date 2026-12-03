# WarcraftArchive API

[English](README.md) · [Español](README.es.md) · [Web client](https://github.com/David-H-Afonso/WarcraftArchive.Front) · [Actions](https://github.com/David-H-Afonso/WarcraftArchive.Api/actions) · [Releases](https://github.com/David-H-Afonso/WarcraftArchive.Api/releases)

RESTful API for WarcraftArchive — a personal World of Warcraft progress tracker for characters, warbands, content, and weekly routines.

## Features

- **Character Management** — Create and manage your WoW roster with class, race, level, covenant, and warband
- **Warband System** — Group characters into warbands with custom display ordering
- **Content Catalogue** — Track dungeons, raids, and activities per expansion
- **Progress Tracking** — Per-character content tracking with status, frequency, difficulty, and custom motives
- **Dashboard** — Aggregated weekly summary of trackings grouped by status
- **Data Export/Import** — CSV export & import for characters and trackings
- **Admin Panel** — User management for self-hosted multi-user instances
- **JWT Authentication** — Access + refresh token flow with BCrypt password hashing
- **Household Connections** — User-consented PKCE S256 sessions with revocable refresh grants
- **Battle.net Contract Probe** — Development-only OAuth validation without persistence or personal payload exposure
- **Seed Support** — Optional admin user and demo data seeding on first run

## Tech Stack

- **.NET 9.0** — ASP.NET Core Minimal API
- **Entity Framework Core 9.0** — SQLite provider
- **JWT Authentication** — BCrypt password hashing
- **Swagger/OpenAPI** — via Swashbuckle

## Prerequisites

- [.NET 9.0 SDK](https://dotnet.microsoft.com/download/dotnet/9.0)

## Installation

```bash
git clone https://github.com/David-H-Afonso/WarcraftArchive.Api.git
cd WarcraftArchive.Api
cp .env.example .env
dotnet restore WarcraftArchive.Api.sln
```

## Development

On PowerShell, use `Copy-Item .env.example .env`. Set `JWT_SECRET_KEY` to a unique
random signing key, and use a local writable `DATABASE_PATH` rather than the
container's `/data` path. Set `MEDIA_STORAGE_ROOT` to a writable local folder
if you use media or owner exports. Startup applies SQLite migrations.

```bash
dotnet run --project WarcraftArchive.Api.csproj --launch-profile http
```

The HTTP profile listens on **http://localhost:5020**. Open `/health` or `/swagger`.

## Production (Docker)

Use `ghcr.io/david-h-afonso/warcraftarchive-api:<version>` in your existing Compose
project and keep its `/data` volume for SQLite, keys, media and exports. The
container listens on port **8080**. Back up the data before upgrading.

## Build, test and publish

```bash
dotnet build WarcraftArchive.Api.sln --configuration Release
dotnet test WarcraftArchive.Api.sln --configuration Release --no-build
node scripts/versioning/cli.mjs install
```

The tests are in `tests/WarcraftArchive.Api.Tests`. Node.js 22+ is only required
for the [commit versioning tools](scripts/versioning/README.md). Actions validate
the range and publish the tested `master` HEAD and a matching GitHub release.
Pushes to `ci/*` build the amd64/arm64 image without publishing it. See the
[backend architecture](docs/backend/02-backend-architecture-standard.md) for the
service and persistence layout.

If the API fails to start, check `JWT_SECRET_KEY`, the database path and write
access. For blocked browser calls, check `CORS_ALLOWED_ORIGINS`. Report
reproducible problems in [GitHub Issues](https://github.com/David-H-Afonso/WarcraftArchive.Api/issues).

## API Endpoints

### Authentication

| Method | Route            | Description          |
| ------ | ---------------- | -------------------- |
| POST   | `/auth/register` | Register new user    |
| POST   | `/auth/login`    | Login                |
| POST   | `/auth/refresh`  | Refresh JWT token    |
| POST   | `/auth/logout`   | Revoke refresh token |

### Characters

| Method | Route              | Description            |
| ------ | ------------------ | ---------------------- |
| GET    | `/characters`      | List user's characters |
| GET    | `/characters/{id}` | Get character by ID    |
| POST   | `/characters`      | Create a character     |
| PUT    | `/characters/{id}` | Update a character     |
| DELETE | `/characters/{id}` | Delete a character     |

### Warbands

| Method | Route               | Description          |
| ------ | ------------------- | -------------------- |
| GET    | `/warbands`         | List user's warbands |
| GET    | `/warbands/{id}`    | Get warband by ID    |
| POST   | `/warbands`         | Create a warband     |
| PUT    | `/warbands/{id}`    | Update a warband     |
| DELETE | `/warbands/{id}`    | Delete a warband     |
| PUT    | `/warbands/reorder` | Reorder warbands     |

### Content

| Method | Route            | Description                           |
| ------ | ---------------- | ------------------------------------- |
| GET    | `/contents`      | List content (optional `?expansion=`) |
| GET    | `/contents/{id}` | Get content by ID                     |
| POST   | `/contents`      | Create a content entry                |
| PUT    | `/contents/{id}` | Update a content entry                |
| DELETE | `/contents/{id}` | Delete a content entry                |

### Trackings

| Method | Route             | Description                                                                              |
| ------ | ----------------- | ---------------------------------------------------------------------------------------- |
| GET    | `/trackings`      | List trackings (filters: characterId, status, frequency, expansion, motiveId, contentId) |
| GET    | `/trackings/{id}` | Get tracking by ID                                                                       |
| POST   | `/trackings`      | Create a tracking entry                                                                  |
| PUT    | `/trackings/{id}` | Update a tracking entry                                                                  |
| DELETE | `/trackings/{id}` | Delete a tracking entry                                                                  |

### Motives

| Method | Route           | Description         |
| ------ | --------------- | ------------------- |
| GET    | `/motives`      | List user's motives |
| GET    | `/motives/{id}` | Get motive by ID    |
| POST   | `/motives`      | Create a motive     |
| PUT    | `/motives/{id}` | Update a motive     |
| DELETE | `/motives/{id}` | Delete a motive     |

All Character, Content, Tracking, Warband, and Motive list/detail/write routes derive ownership
from the authenticated JWT. Detail, update, and delete requests for another user's ID return the
same `404` as a missing ID. Character create/update also returns `404` for a supplied missing or
foreign `warbandId`. Content create/update validates the complete distinct `motiveIds` list before
writing and returns `404` if any ID is missing or foreign; mixed-owner lists are never partially
attached. Tracking creation applies the same non-enumerating `404` behavior to foreign or missing
character/content IDs.

### Dashboard

| Method | Route               | Description                               |
| ------ | ------------------- | ----------------------------------------- |
| GET    | `/dashboard/weekly` | Weekly tracking summary grouped by status |
| GET    | `/dashboard/quick-status` | Lightweight owner-scoped counts for Household |

Normal JWT callers receive their own status. Household callers use a separate opaque integration
access token and must have the `dashboard.read` scope; the connection's persisted user identity is
the only owner used by the query.

### Household connection protocol v1

| Method | Route | Authentication | Description |
| --- | --- | --- | --- |
| POST | `/api/integrations/household/v1/authorize` | Normal WarcraftArchive JWT | Approve or deny consent and return an allowlisted redirect |
| POST | `/api/integrations/household/v1/token` | PKCE code or valid refresh token | Issue integration-only access/refresh credentials |
| POST | `/api/integrations/household/v1/revoke` | Token in body | Idempotently revoke only the identified connection |
| GET | `/api/integrations/household/v1/me` | Integration access token | Return active connection identity and scopes |
| PATCH | `/api/integrations/household/v1/trackings/{id}/status` | Integration access token with `tracking.status.write` | Update only the status of an owned tracking |

The browser entry point is
`/#/integrations/household/authorize?client_id=household&redirect_uri=...&state=...&code_challenge=...&code_challenge_method=S256&scope=profile.read%20dashboard.read`.
It preserves the complete request through normal login, asks for consent, and receives only a
one-time authorization-code redirect. Access and refresh tokens are returned only by the backend
token exchange. Supported scopes are `profile.read`, `dashboard.read`, and `tracking.status.write`.

The tracking status PATCH derives ownership only from the Household connection and returns `404`
unless both the tracking's character and content belong to that user. Its response includes tracking,
character, and content IDs; labels/details; status and difficulty IDs/labels; and the frequency period.
Allowed status transitions are:

- `NotStarted` -> `Pending`
- `Pending` -> `NotStarted` or `InProgress`
- `InProgress` -> `Pending` or `Finished`
- `Finished` -> `NotStarted`, `InProgress`, `LastDay`, or `LastWeek`
- `LastDay` -> `NotStarted` or `Finished`
- `LastWeek` -> `NotStarted` or `Finished`
- Repeating the current status is idempotent.

`LastDay` is valid only for `Daily` trackings and `LastWeek` only for `Weekly` trackings.

Authorization codes expire after five minutes, are stored only as SHA-256 hashes, require PKCE
S256, and are single-use. Access tokens expire after 15 minutes. Refresh tokens normally
expire after 30 days and rotate, with family revocation on reuse of a replaced token. If
Household requests `persistentRefreshGrant: true` during code exchange or a valid renewal,
a true response flag means the same refresh credential remains usable until revocation.
`refreshExpiresIn` keeps the legacy lifetime for compatibility. Expired and revoked grants
require new consent. All integration credentials are stored as hashes. Redirect URIs use
exact matching without wildcards. Grant renewal does not affect the user's sign-in.

### Battle.net development probe

The Battle.net endpoints below are mapped only when `ASPNETCORE_ENVIRONMENT=Development`. They validate
the Authorization Code and WoW Profile API contracts without writing connections, tokens, identities,
or payloads to SQLite:

| Method | Route | Description |
| --- | --- | --- |
| GET | `/api/integrations/battlenet/probe/start` | Create a single-use in-memory state and redirect to Battle.net |
| GET | `/api/integrations/battlenet/callback` | Validate state, exchange the code, and run the sanitized probe |
| GET | `/api/integrations/battlenet/probe/status` | Return only booleans, statuses, and counts from the latest probe |

Run the HTTPS launch profile so the callback exactly matches the registered local URI:

```bash
dotnet run --launch-profile https
```

Then open `https://localhost:7220/api/integrations/battlenet/probe/start`. The temporary probe callback is
`/api/integrations/battlenet/probe/callback`. Do not expose these routes in production; the persistent
connection uses `/api/integrations/battlenet/callback` below.

### Synchronization foundation

The authenticated synchronization API reads status and history only from local SQLite. The `fixture`
provider is registered only in Development and exercises idempotence, retries, safe failures, leases,
conditional revalidation, and TTL without persisting Battle.net data.

| Method | Route | Description |
| --- | --- | --- |
| GET | `/api/sync/status` | Return local freshness, provider availability, counts, and latest run |
| POST | `/api/sync/runs` | Queue one owner-scoped synchronization batch (`202 Accepted`) |
| POST | `/api/sync/runs/{id}/cancel` | Request cancellation of a queued or running batch |
| GET | `/api/sync/runs` | List owner-scoped run history |
| GET | `/api/sync/runs/{id}` | Get one owner-scoped run |
| GET | `/api/sync/records/{id}/revisions` | List durable revisions for one record |
| GET/POST/PUT/DELETE | `/api/sync/schedules` | Manage scheduled refreshes |
| POST | `/api/sync/maintenance/purge-expired` | Export before purging expired external snapshots |

### Media and owner exports

| Method | Route | Description |
| --- | --- | --- |
| POST | `/api/media/{id}/ingest` | Download an approved HTTPS asset into local content-addressed storage |
| GET/HEAD | `/api/media/{id}` | Serve a non-expired local asset for its owner |
| POST | `/api/data/owner-exports` | Create a private ZIP export without passwords, tokens, or provider snapshots |
| GET | `/api/data/owner-exports/{id}` | Download an unexpired export owned by the current user |

The sync worker processes queued runs, pending media, schedules, lease recovery, TTL cleanup,
orphaned blob cleanup, and expired export cleanup. External purge requires `Confirm=true` and a
fresh `OwnerDataExportId`; active runs are rejected to avoid deleting data while a batch is applying.

### Battle.net connection

The persistent Battle.net integration is optional and owner-scoped. The local JWT starts the flow, while
the callback is anonymous and correlated by a single-use persisted `state`. The backend uses Authorization
Code + PKCE S256, protects the verifier and provider tokens with ASP.NET Data Protection, and never sends
provider credentials to the frontend. Blizzard refresh tokens are optional because the verified EU contract
does not guarantee one; an expired or rejected access token changes the connection to `needs_reconnect`
without deleting the last local roster.

| Method | Route | Description |
| --- | --- | --- |
| POST | `/api/integrations/battlenet/connect/start` | Start an authenticated PKCE connection |
| GET | `/api/integrations/battlenet/callback` | Consume the one-time callback and import the roster |
| GET | `/api/integrations/battlenet/connection` | Read the current user's connection and local roster |
| POST | `/api/integrations/battlenet/connection/sync` | Refresh the roster when the access token is valid |
| DELETE | `/api/integrations/battlenet/connection` | Delete provider credentials and detach external identities |

The callback redirects only to the configured `BattleNet:FrontendUrl` and returns a safe result code in the
hash route. It does not include authorization codes, tokens, account payloads, or provider error details.
External characters are linked by stable provider identifiers, not by display name. Disconnect preserves
the local character row and all `Tracking` data while removing the external connection, accounts, and identities.

### Public catalog

Game Data is configured independently from private Battle.net profile access. For the current setup use
region `us` (`us.api.blizzard.com`), namespace `static-us`, and the user's primary realms `illidan` and
`moon-guard` as roster attributes. Public Client Credentials remain server-side and in-memory only.

| Method | Route | Description |
| --- | --- | --- |
| GET | `/api/catalog/search` | Search stored mounts, factions, and achievements locally |
| GET | `/api/catalog/{id}` | Read one local catalog entry without an external call |
| POST | `/api/catalog/{id}/resolve` | Refresh one public detail and store a revision |
| POST | `/api/catalog/sync/{entityType}` | Sync a bounded public index with `static-us` and locale fallback |

The frontend entry point is `/#/discover`. Search is local-only and preserves `Unknown`/expired states;
an unavailable Blizzard endpoint is never represented as an empty collection or a false negative.

The frontend entry point is `/#/sync`. Production can display stored history and freshness, but
`canStart` is false until a real provider is registered. See `docs/phase-1-progress.md` for invariants,
migration evidence, and remaining Phase 1 work.

### Data (Admin)

| Method | Route                           | Description                     |
| ------ | ------------------------------- | ------------------------------- |
| GET    | `/admin/data/export/characters` | Export characters as CSV        |
| GET    | `/admin/data/export/trackings`  | Export trackings as CSV         |
| POST   | `/admin/data/import`            | Import characters/trackings CSV |

### Admin

| Method | Route               | Description    |
| ------ | ------------------- | -------------- |
| GET    | `/admin/users`      | List all users |
| POST   | `/admin/users`      | Create a user  |
| PUT    | `/admin/users/{id}` | Update a user  |
| DELETE | `/admin/users/{id}` | Delete a user  |

## Project Structure

```
WarcraftArchive.Api/
├── Application/
│   ├── Interfaces/       # Service interfaces
│   └── Services/         # Business logic implementations
├── Common/               # Shared helpers and extensions
├── Configuration/        # Strongly-typed settings (JWT, CORS, DB, Seed)
├── Contracts/            # Request/Response DTOs
├── Domain/
│   ├── Entities/
│   │   ├── Auth/         # User, RefreshToken
│   │   └── Warcraft/     # Character, Warband, Content, Tracking, Motive
│   └── Enums/            # Domain enumerations
├── Endpoints/            # Minimal API endpoint maps
├── Infrastructure/
│   └── Persistence/
│       ├── Configurations/  # IEntityTypeConfiguration classes
│       └── AppDbContext.cs
├── Middleware/            # Exception handling middleware
├── Migrations/            # EF Core migrations
└── Program.cs             # App bootstrap, DI, middleware pipeline
```

## Environment Variables

| Variable                   | Description                       | Default                    |
| -------------------------- | --------------------------------- | -------------------------- |
| `DATABASE_PATH`            | SQLite database file path         | `/data/warcraftarchive.db` |
| `JWT_SECRET_KEY`           | JWT signing key (32+ chars)       | _(required)_               |
| `JWT_ISSUER`               | JWT issuer claim                  | `WarcraftArchive.Api`      |
| `JWT_AUDIENCE`             | JWT audience claim                | `WarcraftArchive.Client`   |
| `JWT_ACCESS_TOKEN_MINUTES` | Access token lifetime (minutes)   | `15`                       |
| `JWT_REFRESH_TOKEN_DAYS`   | Refresh token lifetime (days)     | `30`                       |
| `HOUSEHOLD_CLIENT_ID` | Registered integration client id | `household` |
| `HOUSEHOLD_REDIRECT_URIS` | Comma-separated exact callback allowlist | _(empty; integration disabled)_ |
| `HOUSEHOLD_ACCESS_TOKEN_MINUTES` | Integration access-token lifetime | `15` |
| `HOUSEHOLD_REFRESH_TOKEN_DAYS` | Integration refresh-token lifetime | `30` |
| `HOUSEHOLD_AUTHORIZATION_CODE_MINUTES` | One-time authorization-code lifetime | `5` |
| `BATTLENET_CLIENT_ID` | Battle.net OAuth client ID (server-side config) | _(probe disabled when empty)_ |
| `BATTLENET_CLIENT_SECRET` | Battle.net OAuth client secret | _(required for probe; never expose)_ |
| `BATTLENET_REDIRECT_URI` | Exact registered HTTPS callback | `https://localhost:7220/api/integrations/battlenet/callback` |
| `BATTLENET_REDIRECT_URIS` | Comma-separated exact callback allowlist | _(uses `BATTLENET_REDIRECT_URI` when empty)_ |
| `BATTLENET_PROBE_REDIRECT_URI` | Development-only probe callback | `https://localhost:7220/api/integrations/battlenet/probe/callback` |
| `BATTLENET_PROFILE_REGION` | Private Battle.net profile region | `us` |
| `BATTLENET_LOCALE` | Battle.net API locale | `es_ES` |
| `BATTLENET_STATE_LIFETIME_MINUTES` | Persisted OAuth state lifetime | `10` |
| `BATTLENET_DATA_PROTECTION_KEY_PATH` | Persistent server-side key directory | `/data/keys/battlenet` |
| `FRONTEND_URL` | Safe callback destination origin | `http://localhost:5173` |
| `GAME_DATA_REGION` | Public Game Data region | `us` |
| `GAME_DATA_PRIMARY_LOCALE` | Public catalog primary locale | `es_ES` |
| `GAME_DATA_FALLBACK_LOCALE` | Public catalog fallback locale | `en_GB` |
| `GAME_DATA_TOKEN_SKEW_SECONDS` | Client Credentials renewal margin | `60` |
| `GAME_DATA_MAX_PAGES_PER_SYNC` | Maximum index pages per sync | `1000` |
| `GAME_DATA_PAGE_SIZE` | Public index page size | `1000` |
| `GAME_DATA_MAX_RESPONSE_BYTES` | Maximum public response body | `10485760` |
| `GAME_DATA_RETENTION_DAYS` | Public catalog freshness lifetime | `30` |
| `Sync:MaxAttempts` | Maximum provider attempts per run | `3` |
| `Sync:BaseRetryDelayMilliseconds` | Base delay used by exponential retry with jitter | `100` |
| `Sync:LeaseMinutes` | Active-run lease duration | `5` |
| `Sync:RetentionDays` | External snapshot lifetime after validation | `30` |
| `SYNC_REVALIDATION_INTERVAL_MINUTES` | Automatic cursor revalidation interval | `1440` |
| `SYNC_WORKER_POLL_MS` | Queue worker polling interval | `1000` |
| `SYNC_MAINTENANCE_INTERVAL_MINUTES` | Maintenance pass interval | `5` |
| `SYNC_MAX_DUE_CURSORS` | Maximum scheduled cursors per pass | `20` |
| `SYNC_MEDIA_MAX_BYTES` | Maximum configured media response size | `10485760` |
| `SYNC_EXPORT_RETENTION_DAYS` | Owner export lifetime | `7` |
| `PROVIDER_HTTP_TIMEOUT_SECONDS` | Per-request provider timeout | `30` |
| `PROVIDER_HTTP_MAX_ATTEMPTS` | Maximum HTTP attempts | `3` |
| `PROVIDER_HTTP_BASE_RETRY_DELAY_MS` | HTTP retry backoff base | `100` |
| `PROVIDER_HTTP_MAX_RESPONSE_BYTES` | Maximum provider response body | `10485760` |
| `MEDIA_STORAGE_ROOT` | Root for atomic local media and export files | `/data/storage` |
| `MEDIA_STORAGE_MAX_BYTES` | Maximum one stored media object | `10485760` |
| `CORS_ALLOWED_ORIGINS`     | Comma-separated allowed origins   | _(empty)_                  |
| `SEED_ADMIN_ENABLED`       | Create admin user on first run    | `false`                    |
| `SEED_ADMIN_EMAIL`         | Admin user email                  | `admin@local`              |
| `SEED_ADMIN_USERNAME`      | Admin username                    | `admin`                    |
| `SEED_ADMIN_PASSWORD`      | Admin password                    | _(set in .env)_            |
| `DEMO_IMPORT_ENABLED`      | Import demo CSV data on first run | `false`                    |
| `CSV_DATA_PATH`            | Path to demo CSV files            | `/data/csv`                |

## License

MIT
