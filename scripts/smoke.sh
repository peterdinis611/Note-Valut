#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
PORT="${SMOKE_PORT:-5279}"
ADMIN_PORT="${SMOKE_ADMIN_PORT:-5280}"
BASE="http://127.0.0.1:${PORT}"
ADMIN_BASE="http://127.0.0.1:${ADMIN_PORT}"
WORKDIR="$(mktemp -d "${TMPDIR:-/tmp}/nv-smoke.XXXXXX")"
PUBLISH="${SMOKE_PUBLISH:-$ROOT/artifacts/smoke}"
ADMIN_PUBLISH="${SMOKE_ADMIN_PUBLISH:-$ROOT/artifacts/smoke-admin}"
COOKIE="$WORKDIR/cookies"
ADMIN_COOKIE="$WORKDIR/admin-cookies"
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
  stop_pid "$ADMIN_PID"
  stop_pid "$PID"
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
expect "/robots.txt" "200"
expect "/sitemap.xml" "200"
expect "/terms" "200"
expect "/llms.txt" "200"
expect "/llms-full.txt" "200"
expect "/js/editor.ts" "404"
curl -fsS "$BASE/robots.txt" >"$WORKDIR/robots.txt"
grep -q "User-agent: GPTBot" "$WORKDIR/robots.txt"
grep -q "ai-train=no" "$WORKDIR/robots.txt"
curl -fsS "$BASE/llms.txt" >"$WORKDIR/llms.txt"
grep -q "Automated copying is not permitted" "$WORKDIR/llms.txt"
curl -fsS "$BASE/" >"$WORKDIR/home.html"
grep -q "SoftwareApplication" "$WORKDIR/home.html"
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

stop_pid "$PID"
PID=""

if [[ "${SMOKE_SKIP_PUBLISH:-0}" != "1" ]]; then
  echo "Publishing Note-Valut Admin for smoke checks..."
  rm -rf "$ADMIN_PUBLISH"
  dotnet publish "$ROOT/src/NoteValut.Admin/NoteValut.Admin.csproj" -c Release -o "$ADMIN_PUBLISH" --nologo
fi

if [[ ! -f "$ADMIN_PUBLISH/NoteValut.Admin.dll" ]]; then
  echo "Published admin app was not found in $ADMIN_PUBLISH" >&2
  exit 1
fi

export ASPNETCORE_URLS="$ADMIN_BASE"
export Storage__FilesRoot="$WORKDIR/files"
export Vault__PublicBaseUrl="$BASE"
export Email__PublicBaseUrl="$BASE"
export ConnectionStrings__Admin="Data Source=$WORKDIR/admin.db"
export AdminJwt__Key="${AdminJwt__Key:-ci-only-note-valut-admin-jwt-signing-key}"
export AdminAuth__SeedEmail="desk@localhost"
export AdminAuth__SeedPassword="NoteValutAdmin1!"

echo "Starting admin smoke server on $ADMIN_BASE"
(
  cd "$ADMIN_PUBLISH"
  exec dotnet NoteValut.Admin.dll
) >"$WORKDIR/admin.log" 2>&1 &
ADMIN_PID=$!

for _ in $(seq 1 60); do
  if curl -fsS "$ADMIN_BASE/health" >/dev/null 2>&1; then
    break
  fi
  if ! kill -0 "$ADMIN_PID" 2>/dev/null; then
    echo "Admin smoke server exited before becoming healthy." >&2
    cat "$WORKDIR/admin.log" >&2
    exit 1
  fi
  sleep 0.5
done

if ! curl -fsS "$ADMIN_BASE/health" | grep -q '"status":"ok"'; then
  echo "Admin health check failed." >&2
  cat "$WORKDIR/admin.log" >&2
  exit 1
fi

admin_headers="$(curl -sS -D - -o /dev/null "$ADMIN_BASE/")"
admin_code="$(printf '%s' "$admin_headers" | awk 'BEGIN{code=""} /^HTTP/{code=$2} END{print code}')"
admin_location="$(printf '%s' "$admin_headers" | awk 'BEGIN{IGNORECASE=1} /^Location:/{sub(/\r$/,""); print $2; exit}')"
if [[ "$admin_code" != "302" || "$admin_location" != "/login?from="* ]]; then
  echo "Expected signed-out admin / to redirect to /login?from=, got $admin_code $admin_location" >&2
  exit 1
fi

admin_login_html="$(curl -sS -c "$ADMIN_COOKIE" -b "$ADMIN_COOKIE" "$ADMIN_BASE/login")"
admin_token="$(printf '%s' "$admin_login_html" | sed -n 's/.*name="__RequestVerificationToken"[^>]*value="\([^"]*\)".*/\1/p' | head -n 1)"
if [[ -z "$admin_token" ]]; then
  admin_token="$(printf '%s' "$admin_login_html" | sed -n 's/.*value="\([^"]*\)"[^>]*name="__RequestVerificationToken".*/\1/p' | head -n 1)"
fi
if [[ -z "$admin_token" ]]; then
  echo "Admin login page did not include an antiforgery token." >&2
  exit 1
fi

vault_login="$(curl -sS -c "$ADMIN_COOKIE" -b "$ADMIN_COOKIE" -D - -o /dev/null -X POST "$ADMIN_BASE/account/login" --data-urlencode "email=hannah.h@example.com" --data-urlencode "password=NoteValut1!" --data-urlencode "next=/" --data-urlencode "__RequestVerificationToken=$admin_token")"
vault_login_location="$(printf '%s' "$vault_login" | awk 'BEGIN{IGNORECASE=1} /^Location:/{sub(/\r$/,""); print $2; exit}')"
if [[ "$vault_login_location" != "/login?error=bad" ]]; then
  echo "Vault demo login must not open administration, got $vault_login_location" >&2
  cat "$WORKDIR/admin.log" >&2
  exit 1
fi

admin_login_html="$(curl -sS -c "$ADMIN_COOKIE" -b "$ADMIN_COOKIE" "$ADMIN_BASE/login")"
admin_token="$(printf '%s' "$admin_login_html" | sed -n 's/.*name="__RequestVerificationToken"[^>]*value="\([^"]*\)".*/\1/p' | head -n 1)"
if [[ -z "$admin_token" ]]; then
  admin_token="$(printf '%s' "$admin_login_html" | sed -n 's/.*value="\([^"]*\)"[^>]*name="__RequestVerificationToken".*/\1/p' | head -n 1)"
fi

admin_login="$(curl -sS -c "$ADMIN_COOKIE" -b "$ADMIN_COOKIE" -D - -o /dev/null -X POST "$ADMIN_BASE/account/login" --data-urlencode "email=desk@localhost" --data-urlencode "password=NoteValutAdmin1!" --data-urlencode "next=/" --data-urlencode "__RequestVerificationToken=$admin_token")"
admin_login_code="$(printf '%s' "$admin_login" | awk 'BEGIN{code=""} /^HTTP/{code=$2} END{print code}')"
admin_login_location="$(printf '%s' "$admin_login" | awk 'BEGIN{IGNORECASE=1} /^Location:/{sub(/\r$/,""); print $2; exit}')"
if [[ "$admin_login_code" != "302" || "$admin_login_location" != "/" ]]; then
  echo "Admin operator login failed with $admin_login_code $admin_login_location" >&2
  cat "$WORKDIR/admin.log" >&2
  exit 1
fi

for path in / /accounts /vaults /shares /access /invites /security /integrations /logs /system /operators; do
  code="$(curl -sS -b "$ADMIN_COOKIE" -o /dev/null -w '%{http_code}' "$ADMIN_BASE$path")"
  if [[ "$code" != "200" ]]; then
    echo "Expected signed-in admin $path to return 200, got $code" >&2
    exit 1
  fi
done

echo "Smoke checks passed."
