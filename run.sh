#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
WEB="$ROOT/src/NoteValut.Web"
PROJECT="$WEB/NoteValut.Web.csproj"
URL="${NOTEVALUT_URL:-http://localhost:5269}"
PORT="${NOTEVALUT_PORT:-5269}"
RESTART=0
LAUNCH_BROWSER=1

usage() {
  cat <<EOF
Usage: $(basename "$0") [--restart] [--no-browser]

Starts the whole Note-Valut app: checks tools, installs frontend packages,
then runs the Blazor server.

  --restart      Stop whatever is already listening on port $PORT
  --no-browser   Do not open a browser after start
  -h, --help     Show this help

Open $URL after the server prints that it is listening.
Administration is a separate app: dotnet run --project src/NoteValut.Admin
Vault demo login: hannah.h@example.com / NoteValut1!
Admin desk login: desk@localhost / NoteValutAdmin1!
EOF
}

need() {
  if ! command -v "$1" >/dev/null 2>&1; then
    echo "Missing required tool: $1" >&2
    exit 1
  fi
}

port_pids() {
  if command -v lsof >/dev/null 2>&1; then
    lsof -nP -t -iTCP:"$PORT" -sTCP:LISTEN 2>/dev/null || true
  fi
}

while [[ $# -gt 0 ]]; do
  case "$1" in
    --restart) RESTART=1 ;;
    --no-browser) LAUNCH_BROWSER=0 ;;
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

if [[ ! -f "$PROJECT" ]]; then
  echo "Could not find $PROJECT" >&2
  exit 1
fi

PIDS="$(port_pids)"
if [[ -n "$PIDS" ]]; then
  if [[ "$RESTART" -eq 1 ]]; then
    echo "Stopping process on port $PORT: $PIDS"
    # shellcheck disable=SC2086
    kill $PIDS
    for _ in 1 2 3 4 5 6 7 8 9 10; do
      if [[ -z "$(port_pids)" ]]; then
        break
      fi
      sleep 0.3
    done
    if [[ -n "$(port_pids)" ]]; then
      echo "Port $PORT is still in use." >&2
      exit 1
    fi
  else
    echo "Port $PORT is already in use. Stop that process or rerun with --restart." >&2
    exit 1
  fi
fi

if [[ ! -d "$WEB/node_modules" ]]; then
  echo "Installing frontend packages..."
  (cd "$WEB" && npm install)
fi

echo "Starting Note-Valut at $URL"
cd "$ROOT"

if [[ "$LAUNCH_BROWSER" -eq 0 ]]; then
  export ASPNETCORE_ENVIRONMENT="${ASPNETCORE_ENVIRONMENT:-Development}"
  exec dotnet run --project "$PROJECT" --no-launch-profile --urls "$URL"
fi

exec dotnet run --project "$PROJECT"
