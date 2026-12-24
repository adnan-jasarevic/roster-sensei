#!/usr/bin/env bash
# Replaces the database with a dump made by backup.sh. The API is stopped meanwhile.
# One transaction: if anything fails, the database is left exactly as it was.
#   ./restore.sh backups/rostersensei-20261203-031500.dump
set -euo pipefail
cd "$(dirname "$0")"
dump="${1:?usage: restore.sh <dump file>}"
empty="$(cat empty-database.sql)"

# Reads the whole dump first, so a damaged one stops here with the API still running.
sql="$(mktemp)"
trap 'rm -f "${sql}"' EXIT
docker compose exec -T db pg_restore --schema=public --no-owner --no-acl --file=- < "${dump}" > "${sql}"

trap 'rm -f "${sql}"; docker compose start api' EXIT
docker compose stop api
# COMMIT is the last line sent, so a connection that breaks halfway changes nothing either.
{ echo 'BEGIN;'; echo "${empty}"; cat "${sql}"; echo 'COMMIT;'; } |
  docker compose exec -T db psql -U rostersensei -d rostersensei --no-psqlrc --quiet --set=ON_ERROR_STOP=1 > /dev/null

echo "Restored ${dump}."
echo "If it is from before the last update, apply the missing migrations now: ./deploy.sh $(grep -E '^IMAGE_TAG=' .env | cut -d= -f2-)"
