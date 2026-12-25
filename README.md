# Note-Valut

Personal daily workspace in a Notion-like shell: Today, pages, calendar, tasks, and quick capture.

## Why Blazor Server

Identity cookie auth stays on the server, the first milestone does not need a separate API client, and interactive pages (week grid, capture, task status) update without a WASM download. Minimal APIs are still exposed for a later mobile client.

## Stack

- .NET 10 (LTS)
- Blazor Server
- EF Core + SQLite (PostgreSQL-ready)
- ASP.NET Identity
- Tailwind CSS v4
- TypeScript in `wwwroot/js` (compiled to `wwwroot/build` for the browser)

## Setup

From the repository root:

```bash
./run.sh
```

The script checks for .NET and Node, installs frontend packages when needed, and starts the app. Use `./run.sh --restart` if port 5269 is already taken.

Manual setup, if you want each step yourself:

```bash
cd Note-Valut/src/NoteValut.Web
npm install
npm run js
npm run css

cd ../..
dotnet tool install --global dotnet-ef
dotnet ef migrations add InitialCreate --project src/NoteValut.Infrastructure --startup-project src/NoteValut.Web
dotnet ef database update --project src/NoteValut.Infrastructure --startup-project src/NoteValut.Web
dotnet test
dotnet run --project src/NoteValut.Web
```

Open the URL from `launchSettings.json` (http://localhost:5269). The public landing page is `/`. `GET /health` returns `{ "status": "ok" }` when the vault database is reachable.

Administration is a separate Blazor app. Start the vault first, then:

```bash
dotnet run --project src/NoteValut.Admin
```

Open http://localhost:5270. Administration uses its own operator accounts, cookie and signing key. Vault users, including the demo SuperAdmin, cannot sign in there. Development seeds `desk@localhost` / `NoteValutAdmin1!`. Desk sessions last 60 minutes, login is rate-limited and antiforgery-protected, and `/security` can change the operator password or revoke desk sessions. The console covers a TanStack accounts table, vault sizes, shares, page access, invites, sessions, integrations, logs, storage and desk operators. Admin pages share DeskHead, search, pager and empty-state components. TypeScript on the desk adds the ⌘K page palette, `/` search focus, copy buttons and remembered account-table filters.

## Tests and CI

```bash
dotnet test
dotnet test --filter Category=Smoke
./scripts/smoke.sh
```

GitHub Actions runs the same checks on every push and pull request. On `main` and version tags, CD publishes a tarball, pushes `ghcr.io/<owner>/note-valut`, and deploys over SSH when `DEPLOY_HOST`, `DEPLOY_USER`, `DEPLOY_SSH_KEY`, and `JWT_KEY` are set.

New accounts stay locked until the person opens the confirmation link from email. In Development, messages land in `src/NoteValut.Web/App_Data/mail` and the link is also written to the app log. For a real inbox, set `Email:SmtpHost`, `Email:From`, and the SMTP credentials.

Demo login: `hannah.h@example.com` / `NoteValut1!`. Use **Try demo** on the landing page or **Continue as demo** on `/login`. The demo account is already confirmed.

PostgreSQL: set `Database:Provider` to `Postgres` and point `ConnectionStrings:Default` at your server.

## Solution

| Project | Role |
| --- | --- |
| `NoteValut.Domain` | Entities and rules, no dependencies |
| `NoteValut.Application` | DTOs, queries, service interfaces |
| `NoteValut.Infrastructure` | EF Core, Identity, service implementations |
| `NoteValut.Logs` | Shared application log store |
| `NoteValut.Web` | Vault Blazor UI, Tailwind, Minimal APIs |
| `NoteValut.Admin` | Separate administration console |
| `NoteValut.Domain.Tests` | Recurrence and task status tests |
| `NoteValut.Infrastructure.Tests` | Infrastructure tests |
| `NoteValut.Web.Tests` | Vault HTTP and UI smoke tests |
| `NoteValut.Admin.Tests` | Admin console access tests |

Later: Kanban, month view, nested pages, and slash commands.
