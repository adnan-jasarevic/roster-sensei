#!/usr/bin/env bash
# Replaces the database with a dump made by backup.sh. The API is stopped meanwhile.
#   ./restore.sh backups/rostersensei-20261203-031500.dump
set -euo pipefail
cd "$(dirname "$0")"
dump="${1:?usage: restore.sh <dump file>}"

docker compose stop api
docker compose exec -T db pg_restore -U rostersensei -d rostersensei --clean --if-exists --no-owner < "${dump}"
docker compose start api
echo "Restored ${dump}."
