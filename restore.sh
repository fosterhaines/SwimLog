#!/usr/bin/env bash
# Restores the SwimLog database from a backup in ./backups.
#
#   ./restore.sh --verify SwimLog_20261127_173629.bak   # check a backup without touching the live data
#   ./restore.sh SwimLog_20261127_173629.bak            # replace the live database (asks first)
set -euo pipefail
cd "$(dirname "$0")"

verify=false
if [[ "${1:-}" == "--verify" ]]; then verify=true; shift; fi
if [[ $# -ne 1 ]]; then
  echo "Usage: $0 [--verify] <backup file in ./backups>" >&2
  exit 2
fi

file=$(basename "$1")
if [[ ! -f "backups/$file" ]]; then
  echo "No such backup: backups/$file" >&2
  ls backups/*.bak 2>/dev/null | sed 's|^|  |' >&2 || true
  exit 1
fi
disk="/var/opt/mssql/backup/$file"

# Runs T-SQL in the db container; extra arguments go to sqlcmd.
sql() {
  local query=$1; shift
  docker compose exec -T db /opt/mssql-tools18/bin/sqlcmd -C -S localhost -U sa -P "$(sa_password)" -b "$@" -Q "$query" </dev/null
}
sa_password() { docker compose exec -T db printenv MSSQL_SA_PASSWORD </dev/null; }

# Logical file names inside the backup, needed to restore it under another name.
filelist=$(sql "SET NOCOUNT ON; RESTORE FILELISTONLY FROM DISK = N'$disk'" -h -1 -W -s '|')
data_name=$(echo "$filelist" | awk -F'|' '$3 == "D" { print $1; exit }')
log_name=$(echo "$filelist" | awk -F'|' '$3 == "L" { print $1; exit }')

if $verify; then
  echo "Checking $file..."
  sql "RESTORE VERIFYONLY FROM DISK = N'$disk' WITH CHECKSUM" >/dev/null
  sql "RESTORE DATABASE [SwimLog_Verify] FROM DISK = N'$disk' WITH REPLACE, CHECKSUM,
         MOVE N'$data_name' TO N'/var/opt/mssql/data/SwimLog_Verify.mdf',
         MOVE N'$log_name' TO N'/var/opt/mssql/data/SwimLog_Verify_log.ldf'" >/dev/null
  counts=$(sql "SET NOCOUNT ON;
         SELECT (SELECT COUNT(*) FROM [SwimLog_Verify].dbo.Workouts),
                (SELECT MAX(Date) FROM [SwimLog_Verify].dbo.Workouts),
                (SELECT COUNT(*) FROM [SwimLog].dbo.Workouts)" -h -1 -W -s '|')
  sql "DROP DATABASE [SwimLog_Verify]" >/dev/null
  IFS='|' read -r backup_count backup_latest live_count <<<"$counts"
  echo "OK: backup restores cleanly with $backup_count workouts (latest ${backup_latest/NULL/none}); the live database has $live_count."
  exit 0
fi

echo "This replaces the live SwimLog database with $file."
read -r -p "Type 'restore' to continue: " answer || true
[[ "$answer" == "restore" ]] || { echo "Cancelled."; exit 1; }

echo "Taking a safety backup of the current data first..."
./backup.sh || { echo "Safety backup failed; not restoring." >&2; exit 1; }

docker compose stop web
trap 'docker compose start web >/dev/null' EXIT
sql "IF DB_ID(N'SwimLog') IS NOT NULL ALTER DATABASE [SwimLog] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
     RESTORE DATABASE [SwimLog] FROM DISK = N'$disk' WITH REPLACE, CHECKSUM;
     ALTER DATABASE [SwimLog] SET MULTI_USER;"
echo "Restored $file. Starting the app..."
