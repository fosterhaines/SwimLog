#!/usr/bin/env bash
# Writes a full backup of the SwimLog database to ./backups/SwimLog_<timestamp>.bak, checks it can be
# restored (RESTORE VERIFYONLY), and keeps only the 3 newest, the same rules the app's daily check uses.
set -euo pipefail
cd "$(dirname "$0")"
keep=3
stamp=$(date +%Y%m%d_%H%M%S)
name="SwimLog_${stamp}.bak"

sql() {
  docker compose exec -T db bash -c \
    "/opt/mssql-tools18/bin/sqlcmd -C -S localhost -U sa -P \"\$MSSQL_SA_PASSWORD\" -b -Q \"$1\"" </dev/null
}

sql "BACKUP DATABASE [SwimLog] TO DISK = N'/var/opt/mssql/backup/${name}' WITH INIT, COMPRESSION, CHECKSUM" >/dev/null
sql "RESTORE VERIFYONLY FROM DISK = N'/var/opt/mssql/backup/${name}' WITH CHECKSUM" >/dev/null
echo "verified $(date +%Y-%m-%dT%H:%M:%S)" > "backups/${name}.verified"
echo "Backup written and verified: backups/${name}"

# Names sort by time, so everything after the newest $keep goes (with its marker).
ls -1 backups/SwimLog_*.bak 2>/dev/null | sort -r | tail -n +$((keep + 1)) | while read -r old; do
  rm -f "$old" "$old.verified"
  echo "Removed old backup: $old"
done
