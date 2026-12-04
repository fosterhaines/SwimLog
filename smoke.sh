#!/usr/bin/env bash
# Builds the app image and checks it in a real browser, against a throwaway copy of the app:
# its own compose project, ports, database volume and backup folder. Your data is never touched.
#
#   ./smoke.sh            # about 2-3 minutes (SQL Server under Rosetta is most of it)
set -euo pipefail
cd "$(dirname "$0")"

export COMPOSE_PROJECT_NAME=swimlog-smoke
export WEB_PORT="${SMOKE_WEB_PORT:-8086}" SQL_PORT="${SMOKE_SQL_PORT:-14334}"
export BACKUP_DIR; BACKUP_DIR=$(mktemp -d "${TMPDIR:-/tmp}/swimlog-smoke.XXXXXX")
export SEED_DIR="$BACKUP_DIR/seed"; mkdir "$SEED_DIR"   # empty: the copy starts with no data, not yours
url="http://localhost:${WEB_PORT}"

cleanup() {
  echo "Removing the throwaway copy..."
  docker compose down -v --remove-orphans >/dev/null 2>&1 || true
  rm -rf "$BACKUP_DIR"
}
trap cleanup EXIT

step() { printf '\n== %s\n' "$*"; }
fail() { echo "FAIL: $*" >&2; docker compose logs --tail 40 web >&2 || true; exit 1; }

step "Building and starting a throwaway copy on $url"
docker compose up -d --build >/dev/null 2>&1 || fail "docker compose up"
for _ in $(seq 1 120); do curl -sf "$url/health" >/dev/null && break; sleep 2; done
curl -sf "$url/health" >/dev/null || fail "the app never became healthy"

step "Checking the Blazor script is served (without it, pages render but nothing responds)"
code=$(curl -s -o /dev/null -w '%{http_code}' "$url/_framework/blazor.web.js")
[[ "$code" == 200 ]] || fail "_framework/blazor.web.js returned $code"
echo "ok"

step "Browser tests (headless Chrome)"
log="$BACKUP_DIR/e2e.log"
if SWIMLOG_E2E_URL="$url" dotnet test tests/SwimLog.E2E --logger "console;verbosity=normal" >"$log" 2>&1; then
  grep -E "^\s+(Passed|Skipped) " "$log" || true
else
  grep -vE "^\s*$" "$log" | tail -40 >&2
  fail "browser tests"
fi

step "Waiting for the copy's first automatic backup to be written and verified"
for _ in $(seq 1 60); do ls "$BACKUP_DIR"/*.bak.verified >/dev/null 2>&1 && break; sleep 3; done
ls "$BACKUP_DIR"/*.bak.verified >/dev/null 2>&1 || fail "no verified backup appeared in $BACKUP_DIR"
ls "$BACKUP_DIR"

printf '\nSmoke test passed.\n'
