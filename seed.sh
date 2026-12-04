#!/usr/bin/env bash
# Saves the current data (workouts, templates, settings) as seed/swimlog-seed.json. When the app starts
# against an empty database (a new Mac, a wiped volume) it fills it from that file; a database that
# already has data is never touched. The file is personal data and git-ignored.
#
#   ./seed.sh                 # needs the app running (docker compose up -d)
set -euo pipefail
cd "$(dirname "$0")"

url="http://localhost:${WEB_PORT:-8085}/export/snapshot"
mkdir -p seed
tmp=$(mktemp seed/.swimlog-seed.XXXXXX)
trap 'rm -f "$tmp"' EXIT

curl -fsS "$url" -o "$tmp" || { echo "Couldn't download $url: is the app running?" >&2; exit 1; }
chmod 644 "$tmp"   # the app container runs as a non-root user
mv "$tmp" seed/swimlog-seed.json

python3 -I - seed/swimlog-seed.json <<'PY' 2>/dev/null || echo "Saved seed/swimlog-seed.json"
import json, sys
s = json.load(open(sys.argv[1]))
print(f"Saved seed/swimlog-seed.json: {len(s['workouts'])} workouts, {len(s['templates'])} templates, "
      f"{len(s['settings'])} settings (captured {s['capturedUtc']})")
PY
