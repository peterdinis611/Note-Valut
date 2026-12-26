#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
WEB="$ROOT/src/NoteValut.Web"
ADMIN="$ROOT/src/NoteValut.Admin"
DATA="${TEST_DATA:-$ROOT/artifacts/test-env}"
PORT="${TEST_PORT:-5289}"
ADMIN_PORT="${TEST_ADMIN_PORT:-5290}"
URL="http://127.0.0.1:${PORT}"
ADMIN_URL="http://127.0.0.1:${ADMIN_PORT}"
CHECK=0
SUITE=0
RESTART=0
SERVE=1

usage() {
  cat <<EOF
Usage: $(basename "$0") [--check] [--suite] [--restart] [--no-serve]

Starts the Note-Valut test environment: vault on $URL and administration on $ADMIN_URL.
Data stays in $DATA and does not touch the development vault.

  --check      Start the environment, verify health and public pages, then stop
  --suite      Run dotnet test and the live smoke script before starting
  --restart    Stop whatever is already listening on the test ports
  --no-serve   Do not leave the servers running. Implies --check
  -h, --help   Show this help

Vault demo login: hannah.h@example.com / NoteValut1!
Admin desk login: desk@localhost / NoteValutAdmin1!
EOF
}

need() {
  command -v "$1" >/dev/null 2>&1 || {
    echo "Missing required tool: $1" >&2
    exit 1
  }
}

port_pids() {
  local port="$1"
  if command -v lsof >/dev/null 2>&1; then
    lsof -nP -t -iTCP:"$port" -sTCP:LISTEN 2>/dev/null || true
  fi
}

stop_port() {
  local port="$1"
  local pids
  pids="$(port_pids "$port")"
  if [[ -z "$pids" ]]; then
    return
  fi
  if [[ "$RESTART" -eq 1 ]]; then
    echo "Stopping process on port $port: $pids"
    # shellcheck disable=SC2086
    kill $pids
    for _ in 1 2 3 4 5 6 7 8 9 10; do
      if [[ -z "$(port_pids "$port")" ]]; then
        return
      fi
      sleep 0.3
    done
    echo "Port $port is still in use." >&2
    exit 1
  fi
  echo "Port $port is already in use. Stop that process or rerun with --restart." >&2
  exit 1
}

while [[ $# -gt 0 ]]; do
  case "$1" in
    --check) CHECK=1 ;;
    --suite) SUITE=1 ;;
    --restart) RESTART=1 ;;
    --no-serve)
      SERVE=0
      CHECK=1
      ;;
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

need dotnet
need node
need npm
need curl

stop_port "$PORT"
stop_port "$ADMIN_PORT"

mkdir -p "$DATA/files" "$DATA/mail" "$DATA/admin-mail"

if [[ ! -d "$WEB/node_modules" ]]; then
  echo "Installing vault frontend packages..."
  (cd "$WEB" && npm install)
fi
if [[ ! -d "$ADMIN/node_modules" ]]; then
  echo "Installing admin frontend packages..."
  (cd "$ADMIN" && npm install)
fi

echo "Building test frontends..."
(cd "$WEB" && npm run build)
(cd "$ADMIN" && npm run build)

if [[ "$SUITE" -eq 1 ]]; then
  echo "Running the automated test suite..."
  (cd "$ROOT" && dotnet test NoteValut.slnx --nologo)
  echo "Running live smoke checks..."
  (cd "$ROOT" && ./scripts/smoke.sh)
fi

echo "Building vault and admin for the test environment..."
dotnet build "$WEB/NoteValut.Web.csproj" --nologo -m:1
dotnet build "$ADMIN/NoteValut.Admin.csproj" --nologo -m:1

PID=""
ADMIN_PID=""

stop_pid() {
  local pid="$1"
  if [[ -n "$pid" ]] && kill -0 "$pid" 2>/dev/null; then
    kill "$pid" 2>/dev/null || true
    wait "$pid" 2>/dev/null || true
  fi
}

cleanup() {
  if [[ "$SERVE" -eq 0 || "$CHECK" -eq 1 ]]; then
    stop_pid "$ADMIN_PID"
    stop_pid "$PID"
  fi
}
trap cleanup EXIT

export ASPNETCORE_ENVIRONMENT=Staging
export Jwt__Key="${Jwt__Key:-staging-only-note-valut-jwt-signing-key-32}"
export AdminJwt__Key="${AdminJwt__Key:-staging-only-note-valut-admin-jwt-key-32}"
export Database__Provider=Sqlite
export ConnectionStrings__Default="Data Source=$DATA/vault.db"
export ConnectionStrings__Logs="Data Source=$DATA/logs.db"
export ConnectionStrings__Admin="Data Source=$DATA/admin.db"
export Email__PickupDirectory="$DATA/mail"
export Email__PublicBaseUrl="$URL"
export Storage__FilesRoot="$DATA/files"
export Vault__PublicBaseUrl="$URL"
export AdminAuth__SeedEmail="desk@localhost"
export AdminAuth__SeedPassword="NoteValutAdmin1!"

echo "Starting test vault on $URL"
(
  cd "$WEB"
  export ASPNETCORE_URLS="$URL"
  exec dotnet bin/Debug/net10.0/NoteValut.Web.dll
) >"$DATA/vault.log" 2>&1 &
PID=$!

for _ in $(seq 1 80); do
  if curl -fsS "$URL/health" >/dev/null 2>&1; then
    break
  fi
  if ! kill -0 "$PID" 2>/dev/null; then
    echo "Test vault exited before becoming healthy." >&2
    cat "$DATA/vault.log" >&2
    exit 1
  fi
  sleep 0.5
done

if ! curl -fsS "$URL/health" | grep -q '"status":"ok"'; then
  echo "Test vault health check failed." >&2
  cat "$DATA/vault.log" >&2
  exit 1
fi

echo "Starting test administration on $ADMIN_URL"
(
  cd "$ADMIN"
  export ASPNETCORE_URLS="$ADMIN_URL"
  export Email__PickupDirectory="$DATA/admin-mail"
  exec dotnet bin/Debug/net10.0/NoteValut.Admin.dll
) >"$DATA/admin.log" 2>&1 &
ADMIN_PID=$!

for _ in $(seq 1 80); do
  if curl -fsS "$ADMIN_URL/health" >/dev/null 2>&1; then
    break
  fi
  if ! kill -0 "$ADMIN_PID" 2>/dev/null; then
    echo "Test administration exited before becoming healthy." >&2
    cat "$DATA/admin.log" >&2
    exit 1
  fi
  sleep 0.5
done

if ! curl -fsS "$ADMIN_URL/health" | grep -q '"status":"ok"'; then
  echo "Test administration health check failed." >&2
  cat "$DATA/admin.log" >&2
  exit 1
fi

if [[ "$CHECK" -eq 1 ]]; then
  for path in / /login /register /health; do
    code="$(curl -sS -o /dev/null -w '%{http_code}' "$URL$path")"
    if [[ "$code" != "200" ]]; then
      echo "Expected $URL$path to return 200, got $code" >&2
      exit 1
    fi
  done
  admin_code="$(curl -sS -o /dev/null -w '%{http_code}' "$ADMIN_URL/login")"
  if [[ "$admin_code" != "200" ]]; then
    echo "Expected $ADMIN_URL/login to return 200, got $admin_code" >&2
    exit 1
  fi
  echo "Test environment checks passed."
  exit 0
fi

echo "Test environment is running."
echo "Vault: $URL"
echo "Admin: $ADMIN_URL"
echo "Logs: $DATA/vault.log and $DATA/admin.log"
echo "Press Ctrl+C to stop."

trap 'stop_pid "$ADMIN_PID"; stop_pid "$PID"; exit 0' INT TERM
wait "$PID"
