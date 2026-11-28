#!/usr/bin/env bash
# Writes a full backup of the SwimLog database to ./backups/SwimLog_<timestamp>.bak
set -euo pipefail
cd "$(dirname "$0")"
stamp=$(date +%Y%m%d_%H%M%S)
docker compose exec -T db bash -c \
  "/opt/mssql-tools18/bin/sqlcmd -C -S localhost -U sa -P \"\$MSSQL_SA_PASSWORD\" -b \
   -Q \"BACKUP DATABASE [SwimLog] TO DISK = N'/var/opt/mssql/backup/SwimLog_${stamp}.bak' WITH INIT, COMPRESSION\""
echo "Backup written to backups/SwimLog_${stamp}.bak"
