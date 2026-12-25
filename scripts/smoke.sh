#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
PORT="${SMOKE_PORT:-5279}"
BASE="http://127.0.0.1:${PORT}"
WORKDIR="$(mktemp -d "${TMPDIR:-/tmp}/nv-smoke.XXXXXX")"
PUBLISH="${SMOKE_PUBLISH:-$ROOT/artifacts/smoke}"
COOKIE="$WORKDIR/cookies"
PID=""

cleanup() {
  if [[ -n "$PID" ]] && kill -0 "$PID" 2>/dev/null; then
    kill "$PID" 2>/dev/null || true
    wait "$PID" 2>/dev/null || true
  fi
  rm -rf "$WORKDIR"
}
trap cleanup EXIT

need() {
  command -v "$1" >/dev/null 2>&1 || {
    echo "Missing required tool: $1" >&2
    exit 1
  }
}

need curl
need dotnet

if [[ "${SMOKE_SKIP_PUBLISH:-0}" != "1" ]]; then
  echo "Publishing Note-Valut for smoke checks..."
  rm -rf "$PUBLISH"
  dotnet publish "$ROOT/src/NoteValut.Web/NoteValut.Web.csproj" -c Release -o "$PUBLISH" --nologo
fi

if [[ ! -f "$PUBLISH/NoteValut.Web.dll" ]]; then
  echo "Published app was not found in $PUBLISH" >&2
  exit 1
fi

export ASPNETCORE_ENVIRONMENT=Production
export ASPNETCORE_URLS="$BASE"
export Jwt__Key="${Jwt__Key:-ci-only-note-valut-jwt-signing-key-32ch}"
export ConnectionStrings__Default="Data Source=$WORKDIR/app.db"
export ConnectionStrings__Logs="Data Source=$WORKDIR/logs.db"
export Email__PickupDirectory="$WORKDIR/mail"
export Email__PublicBaseUrl="$BASE"

echo "Starting smoke server on $BASE"
(
  cd "$PUBLISH"
  exec dotnet NoteValut.Web.dll
) >"$WORKDIR/server.log" 2>&1 &
PID=$!

for _ in $(seq 1 60); do
  if curl -fsS "$BASE/health" >/dev/null 2>&1; then
    break
  fi
  if ! kill -0 "$PID" 2>/dev/null; then
    echo "Smoke server exited before becoming healthy." >&2
    cat "$WORKDIR/server.log" >&2
    exit 1
  fi
  sleep 0.5
done

if ! curl -fsS "$BASE/health" | grep -q '"status":"ok"'; then
  echo "Health check failed." >&2
  cat "$WORKDIR/server.log" >&2
  exit 1
fi

expect() {
  local path="$1"
  local want="$2"
  local got
  got="$(curl -sS -o /dev/null -w '%{http_code}' "$BASE$path")"
  if [[ "$got" != "$want" ]]; then
    echo "Expected $path to return $want, got $got" >&2
    exit 1
  fi
}

expect_redirect() {
  local path="$1"
  local prefix="$2"
  local headers
  headers="$(curl -sS -D - -o /dev/null "$BASE$path")"
  local code location
  code="$(printf '%s' "$headers" | awk 'BEGIN{code=""} /^HTTP/{code=$2} END{print code}')"
  location="$(printf '%s' "$headers" | awk 'BEGIN{IGNORECASE=1} /^Location:/{sub(/\r$/,""); print $2; exit}')"
  if [[ "$code" != "302" || "$location" != "$prefix"* ]]; then
    echo "Expected $path to redirect to $prefix, got $code $location" >&2
    exit 1
  fi
}

expect "/" "200"
expect "/login" "200"
expect "/register" "200"
expect "/app.css" "200"
css_bytes="$(curl -sS -o "$WORKDIR/app.css" -w '%{size_download}' "$BASE/app.css")"
if [[ "$css_bytes" -lt 100000 ]]; then
  echo "Expected /app.css to return the stylesheet, got ${css_bytes} bytes" >&2
  exit 1
fi
gzip_bytes="$(curl -sS -H 'Accept-Encoding: gzip' -o "$WORKDIR/app.css.gz" -w '%{size_download}' "$BASE/app.css")"
if [[ "$gzip_bytes" -ge 120000 ]]; then
  echo "Expected gzip /app.css to stay under 120000 bytes, got ${gzip_bytes}" >&2
  exit 1
fi
expect_redirect "/dashboard" "/401?from="

login_code="$(curl -sS -c "$COOKIE" -b "$COOKIE" -o "$WORKDIR/demo.json" -w '%{http_code}' -X POST "$BASE/api/auth/demo")"
if [[ "$login_code" != "200" ]]; then
  echo "Demo login failed with $login_code" >&2
  cat "$WORKDIR/demo.json" >&2
  exit 1
fi

for path in /dashboard /notes /calendar /settings /permissions /logs; do
  code="$(curl -sS -b "$COOKIE" -o /dev/null -w '%{http_code}' "$BASE$path")"
  if [[ "$code" != "200" ]]; then
    echo "Expected signed-in demo $path to return 200, got $code" >&2
    exit 1
  fi
done

echo "Smoke checks passed."
