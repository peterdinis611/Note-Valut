#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
WEB="$ROOT/src/NoteValut.Web"
INFRA="$ROOT/src/NoteValut.Infrastructure"
PROVIDER="${Database__Provider:-${DATABASE_PROVIDER:-Sqlite}}"
ENVIRONMENT="${ASPNETCORE_ENVIRONMENT:-Production}"

usage() {
  cat <<EOF
Usage: $(basename "$0") [--postgres] [--sqlite]

Applies vault EF Core migrations.

  --postgres   Use PostgreSQL. Set ConnectionStrings__Default or ConnectionStrings__Postgres.
  --sqlite     Use SQLite. This is the default.
  -h, --help   Show this help

Production PostgreSQL example:

  export ASPNETCORE_ENVIRONMENT=Production
  export Database__Provider=Postgres
  export ConnectionStrings__Default="Host=localhost;Database=notevalut;Username=postgres;Password=postgres"
  ./scripts/migrate.sh --postgres
EOF
}

while [[ $# -gt 0 ]]; do
  case "$1" in
    --postgres) PROVIDER="Postgres" ;;
    --sqlite) PROVIDER="Sqlite" ;;
    -h|--help)
      usage
      exit 0
      ;;
    *)
      echo "Unknown option: $1" >&2
      usage >&2
      exit 1
      ;;
  esac
  shift
done

need() {
  command -v "$1" >/dev/null 2>&1 || {
    echo "Missing required tool: $1" >&2
    exit 1
  }
}

need dotnet

export ASPNETCORE_ENVIRONMENT="$ENVIRONMENT"
export Database__Provider="$PROVIDER"

if [[ "$PROVIDER" == "Postgres" || "$PROVIDER" == "PostgreSQL" ]]; then
  if [[ -z "${ConnectionStrings__Default:-}" && -z "${ConnectionStrings__Postgres:-}" ]]; then
    echo "Set ConnectionStrings__Default or ConnectionStrings__Postgres before migrating PostgreSQL." >&2
    exit 1
  fi
fi

echo "Applying vault migrations with provider $PROVIDER ($ENVIRONMENT)"

if dotnet ef --version >/dev/null 2>&1; then
  dotnet ef database update \
    --project "$INFRA" \
    --startup-project "$WEB"
  exit 0
fi

echo "dotnet-ef is not installed. Building the vault and letting startup apply migrations."
dotnet build "$WEB/NoteValut.Web.csproj" --nologo -m:1 >/dev/null

PORT="${MIGRATE_PORT:-5299}"
URL="http://127.0.0.1:${PORT}"
LOG="$(mktemp "${TMPDIR:-/tmp}/nv-migrate.XXXXXX")"
PID=""

cleanup() {
  if [[ -n "$PID" ]] && kill -0 "$PID" 2>/dev/null; then
    kill "$PID" 2>/dev/null || true
    wait "$PID" 2>/dev/null || true
  fi
  rm -f "$LOG"
}
trap cleanup EXIT

if [[ "$ENVIRONMENT" != "Development" && -z "${Jwt__Key:-}" ]]; then
  export Jwt__Key="migrate-only-note-valut-jwt-signing-key-32"
fi

(
  cd "$WEB"
  export ASPNETCORE_URLS="$URL"
  exec dotnet bin/Debug/net10.0/NoteValut.Web.dll
) >"$LOG" 2>&1 &
PID=$!

for _ in $(seq 1 80); do
  if curl -fsS "$URL/health" | grep -q '"status":"ok"'; then
    echo "Migrations applied. Vault database is reachable."
    exit 0
  fi
  if ! kill -0 "$PID" 2>/dev/null; then
    echo "Vault exited before migrations finished." >&2
    cat "$LOG" >&2
    exit 1
  fi
  sleep 0.5
done

echo "Vault did not become healthy after migrations." >&2
cat "$LOG" >&2
exit 1
