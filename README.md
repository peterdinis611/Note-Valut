# Note-Valut

Personal workspace in a Notion-like shell. Pages, databases, calendar, tasks, and daily notes live in one vault. The vault UI is Blazor Server. Administration is a separate Blazor app with its own operator accounts.

## What you can do

- **Dashboard** (`/dashboard`) holds widgets for today, tasks, and recent pages. Widgets can be moved, resized, maximized, and turned off. The layout stays in the browser.
- **Inbox** (`/inbox`) collects mentions and other notices.
- **Notes** (`/notes`) are pages with nested pages, folders, tags, icons, covers, comments, history, locks, pins, and attachments up to 12 MB each. The editor supports `/` commands, `[[wiki links]]`, tables, callouts, columns, synced blocks, images, video, audio, and PDF. Markdown import and export are available, including a zip of the vault.
- **Graph** (`/graph`) draws wiki links between pages. Click a page to select it, double-click to open it, and add or remove a connection from the side panel. The local graph (`/graph/{id}`) can be limited to depth 1–3.
- **Databases** (`/databases`) support table, board, gallery, calendar, list, timeline, form, and chart views, plus saved views, row templates, comments, actions, automations, CSV import and export, and SQL import. A published form is available at `/form/{token}`.
- **Templates** (`/templates`) create reusable page layouts.
- **Tasks** (`/tasks`) use a Kanban board with status, priority, due dates, recurrence, and a running timer.
- **Calendar** (`/calendar`) switches between month and week. **Events** (`/events`) list the same schedule. Google Calendar can be connected from the calendar page.
- **Daily notes** (`/daily` and `/daily/{day}`) open or create the page for a given day.
- **Trips** (`/trips`), **diagrams** (`/diagrams`), and **widgets** (`/widgets`) keep travel plans, diagrams, and custom dashboard widgets. A blank diagram opens an empty sheet. Draw with the pen, erase strokes, and keep the ink with the flowchart.
- **Search** finds pages, tasks, and events. `⌘K` or the search control opens it from anywhere. `/` inside a page opens editor commands.
- **Sharing** can give another vault account access to a page or database, or publish a read-only link at `/read/{token}`.
- **Permissions** (`/permissions`) assign built-in roles `User`, `Admin`, and `SuperAdmin`, custom roles, page grants, and account invites.
- **Settings** (`/settings`) cover profile, password, theme, language, reminders, connected apps, vault backup, and account deletion. The interface is available in English and Slovak.
- **Tickets** (`/tickets`) report that something is not working. Anyone signed in can open a ticket, follow the thread, and close it. Vault admins and the separate admin desk can work the queue, reply, and change status.
- **Trash** (`/trash`) restores or permanently removes deleted items. **Logs** (`/logs`) show the vault activity log.

Connected apps include Jira, Google Calendar, Clockify, and an optional AI assistant. Each connection is configured from Settings.

Offline, the service worker keeps the shell and the last loaded notes, tasks, databases, and search results. The banner checks `GET /health` before it treats the vault as offline. Writes wait until the network returns.

## Why Blazor Server

Identity cookie auth stays on the server, and interactive pages update without a WASM download. Minimal APIs are still exposed for a later mobile client. Access tokens last 15 minutes and refresh tokens last 14 days.

## Stack

- .NET 10 (LTS)
- Blazor Server
- EF Core with SQLite by default, PostgreSQL optional
- ASP.NET Identity
- Tailwind CSS v4
- TypeScript in `wwwroot/js`, compiled to `wwwroot/build`
- Alpine.js CSP build, started from TypeScript
- TipTap for the page editor

## Requirements

- .NET 10 SDK
- Node.js and npm. CI uses Node 24.
- Optional: Docker, for the container image

## Setup

From the repository root:

```bash
./run.sh
```

The script checks for .NET and Node, installs frontend packages when needed, and starts the vault. Useful flags:

```bash
./run.sh --restart      # stop whatever is already listening on port 5269
./run.sh --no-browser   # do not open a browser
./run.sh --help
```

The test environment is a separate Staging run. It keeps its own SQLite files under `artifacts/test-env` and listens on ports 5289 and 5290:

```bash
./scripts/test.sh
./scripts/test.sh --check     # start, verify, then stop
./scripts/test.sh --suite     # also run dotnet test and ./scripts/smoke.sh
./scripts/test.sh --restart
```

`NOTEVALUT_URL` and `NOTEVALUT_PORT` override the default `http://localhost:5269`.

On startup the vault applies EF Core migrations and seeds development data. You do not need to create the initial migration by hand.

Manual setup, if you want each step yourself:

```bash
cd src/NoteValut.Web
npm install
npm run build

cd ../..
dotnet tool install --global dotnet-ef
dotnet ef database update --project src/NoteValut.Infrastructure --startup-project src/NoteValut.Web
dotnet test
dotnet run --project src/NoteValut.Web
```

`dotnet build` and `dotnet run` also rebuild the frontend when `src/NoteValut.Web/node_modules` exists. After a TypeScript or CSS change, a second build can be needed so fingerprinted asset URLs match the files on disk.

Open http://localhost:5269. The public landing page is `/`. `GET /health` returns `{ "status": "ok" }` when the vault database is reachable, or HTTP 503 with `{ "status": "down" }` when it is not.

Other public documents:

| Path | Purpose |
| --- | --- |
| `/robots.txt` | Crawler rules. Private vault routes are disallowed. AI crawlers are asked to stay out. |
| `/sitemap.xml` | Public URLs |
| `/terms` | Proprietary terms. Copying and cloning are not allowed. |
| `/llms.txt` | Rights notice. It is not a product brief. |
| `/llms-full.txt` | The same rights notice |
| `/offline` | Offline fallback page |

## Copying and crawlers

A public website can still be observed, and `robots.txt` is a request that a crawler may ignore. The vault therefore also:

- keeps the repository under the proprietary `LICENSE`
- publishes `/terms`
- asks AI crawlers not to crawl the site
- refuses text and data mining with `TDM-Reservation: 1`
- stops serving TypeScript sources such as `/js/editor.ts`

Search engines may still index `/`, `/login`, `/register`, and `/terms`. Private vault routes stay behind sign-in and send `noindex`.

## Accounts

New accounts stay locked until the person opens the confirmation link from email. In Development, messages land in `src/NoteValut.Web/App_Data/mail` and the link is also written to the app log. `/dev/email-preview` shows the message templates while the vault runs in Development.

For a real inbox, set `Email:SmtpHost`, `Email:From`, and the SMTP credentials. `Email:PublicBaseUrl` should be the public vault URL so confirmation links point at the right host.

Demo login: `hannah.h@example.com` / `NoteValut1!`. Use **Try demo** on the landing page or **Continue as demo** on `/login`. The demo account is already confirmed and has the `SuperAdmin` role. The demo account cannot be deleted.

Microsoft Entra sign-in is available when `Entra:TenantId`, `Entra:ClientId`, and `Entra:ClientSecret` are set. The callback is `/account/entra`.

Password reset starts at `/forgot-password`.

## Administration

Administration is a separate Blazor app. Start the vault first, then:

```bash
dotnet run --project src/NoteValut.Admin
```

Open http://localhost:5270. Administration uses its own operator accounts, cookie, database (`notevalut-admin.db`), and signing key. Vault users, including the demo SuperAdmin, cannot sign in there.

Development seeds `desk@localhost` / `NoteValutAdmin1!`. Desk sessions last 60 minutes. Login is rate-limited and antiforgery-protected. `/security` can change the operator password or revoke desk sessions.

The console covers:

| Path | Purpose |
| --- | --- |
| `/` | Overview |
| `/accounts` | TanStack accounts table and account detail |
| `/vaults` | Vault sizes |
| `/shares` | Shared pages and databases |
| `/access` | Page access |
| `/invites` | Account invites |
| `/integrations` | Connected apps |
| `/logs` | Logs |
| `/system` | Storage and system status |
| `/operators` | Desk operators |
| `/security` | Operator password and sessions |

In Development the admin app reads the vault database from `src/NoteValut.Web/notevalut.db` and vault files from `src/NoteValut.Web/App_Data/files`.

## Configuration

Vault settings live in `src/NoteValut.Web/appsettings.json`. Development overrides live in `appsettings.Development.json`. Environment variables use the usual double-underscore form, for example `Jwt__Key` and `ConnectionStrings__Default`.

| Setting | Default | Notes |
| --- | --- | --- |
| `Database:Provider` | `Sqlite` | Set to `Postgres` to use PostgreSQL |
| `ConnectionStrings:Default` | `Data Source=notevalut.db` | Vault database. For PostgreSQL this should be a `Host=` string |
| `ConnectionStrings:Logs` | `Data Source=notevalut-logs.db` | Application log database. Logs stay in SQLite |
| `ConnectionStrings:Postgres` | local placeholder | Used when the provider is PostgreSQL and `Default` is still a SQLite path |
| `Jwt:Key` | development key only | Required, at least 32 characters. The development placeholder is rejected outside Development. |
| `Jwt:Issuer` / `Jwt:Audience` | `NoteValut` | Token issuer and audience |
| `Email:SmtpHost` | empty | Empty host writes messages to the pickup directory outside Production |
| `Email:PickupDirectory` | `App_Data/mail` | Development mail drop |
| `Email:PublicBaseUrl` | empty | Public vault URL used in email links and discovery files. Production should set this so Host headers cannot rewrite those URLs |
| `ForwardedHeaders:KnownProxies` | empty | Comma-separated proxy IPs. Only these proxies may supply `X-Forwarded-For` |
| `AllowedHosts` | `*` | Set the public host names in production |
| `Email:AlertTo` | empty | Alert mailbox. Empty sends to vault admins and, in the desk app, operators |
| `Email:AlertEnabled` | `true` | Set to `false` to stop automatic alert mail |
| `Email:AlertCooldownMinutes` | `10` | The same failure emails the admin once in this window |
| `Entra:*` | empty | Microsoft sign-in stays off until tenant, client, and secret are set |

Uploaded files are stored under the vault content root. Keep `notevalut.db`, `notevalut-logs.db`, and the files directory when you move a vault.

Production uses PostgreSQL. The vault still applies the same EF Core migration history on startup. SQLite store types in those migrations are mapped to PostgreSQL `uuid`, `boolean`, `integer`, `text`, and `timestamp with time zone`.

```bash
export ASPNETCORE_ENVIRONMENT=Production
export Database__Provider=Postgres
export ConnectionStrings__Default="Host=localhost;Database=notevalut;Username=postgres;Password=postgres"
export Jwt__Key="replace-with-a-long-random-secret"
./scripts/migrate.sh --postgres
dotnet run --project src/NoteValut.Web
```

The administration app must use the same `Database__Provider` and vault connection string. Operator accounts stay in the admin SQLite database.

`./scripts/migrate.sh` runs `dotnet ef database update` when that tool is installed. Otherwise it starts the vault until `/health` succeeds, which applies pending migrations.

## Data and backup

SQLite files are created next to the running vault, usually `src/NoteValut.Web/notevalut.db` and `notevalut-logs.db` during `dotnet run`.

From Settings, a signed-in user can download `note-valut-backup.zip` and restore that zip. The archive contains `vault.json` plus note and vault files. Markdown export is also available per page or as a zip of the vault.

Account deletion removes the account after the user types the account email. The last SuperAdmin cannot delete the account while it is the last one, and the demo account is protected.

## Docker

The image builds the vault frontend, publishes `NoteValut.Web`, and listens on port 8080. SQLite files live in `/data`.

```bash
docker build -t note-valut .
docker run --rm -p 8080:8080 \
  -v note-valut-data:/data \
  -e Jwt__Key="replace-with-a-long-random-secret" \
  note-valut
```

Then open http://localhost:8080/health. The container runs as Production, so `Jwt__Key` must be a real secret of at least 32 characters.

## HTTP API

Browser pages call same-origin JSON endpoints under `/api`. Most of them require the vault auth cookie or a bearer token. Auth endpoints under `/api/auth` are rate-limited.

Useful groups:

| Prefix | Contents |
| --- | --- |
| `/api/auth` | Login, demo login, register, refresh, profile, password reset, account deletion |
| `/api/notes` | Pages, daily notes, wiki graph, backlinks, revisions, comments, Markdown |
| `/api/graph` | Page graph, plus `POST` and `DELETE` `/api/graph/links` |
| `/api/databases` | Databases, rows, views, CSV, forms, charts, automations |
| `/api/tasks`, `/api/events`, `/api/tags` | Planner |
| `/api/search`, `/api/capture` | Search and quick capture |
| `/api/trash`, `/api/reminders`, `/api/inbox` | Trash, reminders, inbox |
| `/api/shares` | Page and database shares |
| `/api/permissions` | Roles, page grants, invites |
| `/api/vault/backup.zip` | Vault backup |
| `/api/jira`, `/api/calendar/google`, `/api/clockify`, `/api/ai` | Connected apps |

Public form endpoints are `/api/public/forms/{token}`. Unknown `/api/*` paths return 404.

## Tests and CI

```bash
dotnet test
dotnet test --filter Category=Smoke
./scripts/smoke.sh
./scripts/test.sh --check
```

`./scripts/smoke.sh` publishes the vault and the admin app, starts them on ports 5279 and 5280, and checks health, public pages, demo login, and a few signed-in routes. `SMOKE_PORT`, `SMOKE_ADMIN_PORT`, and `SMOKE_SKIP_PUBLISH=1` change that run.

GitHub Actions runs the same checks on every push and pull request:

- Node 24 builds the vault and admin frontends
- `dotnet test` runs the full suite, including smoke tests
- `./scripts/smoke.sh` starts the published apps and checks them live
- PostgreSQL migration is applied against a Postgres 16 service during `dotnet test`

On `main` and version tags, CD publishes a tarball, pushes `ghcr.io/<owner>/note-valut`, and deploys over SSH when `DEPLOY_HOST`, `DEPLOY_USER`, `DEPLOY_SSH_KEY`, and `JWT_KEY` are set. `DEPLOY_PATH` defaults to `/opt/note-valut`. A `v*` tag also creates a GitHub Release with the tarball. The deployed container listens on host port 8080 and stores data in `$DEPLOY_PATH/data`.

## Solution

| Project | Role |
| --- | --- |
| `NoteValut.Domain` | Entities and rules, no dependencies |
| `NoteValut.Application` | DTOs, queries, service interfaces |
| `NoteValut.Infrastructure` | EF Core, Identity, migrations, service implementations |
| `NoteValut.Logs` | Shared application log store |
| `NoteValut.Web` | Vault Blazor UI, Tailwind, Minimal APIs |
| `NoteValut.Admin` | Separate administration console |
| `NoteValut.Domain.Tests` | Recurrence and task status tests |
| `NoteValut.Infrastructure.Tests` | Infrastructure tests |
| `NoteValut.Web.Tests` | Vault HTTP and UI smoke tests |
| `NoteValut.Admin.Tests` | Admin console access tests |

Frontend scripts in `src/NoteValut.Web/package.json`:

| Script | Purpose |
| --- | --- |
| `npm run build` | Compile TypeScript, icons, Lottie, and Tailwind |
| `npm run js` | Compile browser scripts only |
| `npm run css` | Rebuild `wwwroot/app.css` from `Styles/app.css` |
| `npm run typecheck` | Type-check the TypeScript sources |

`wwwroot/build/` is generated and is not the source of truth. Edit `wwwroot/js` and `Styles/app.css`.
