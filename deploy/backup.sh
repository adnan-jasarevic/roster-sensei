#!/usr/bin/env bash
# Nightly database dump. Keeps the last 7 in ./backups and, when BACKUP_BUCKET is set in .env and the
# OCI CLI is installed, copies each dump to that Object Storage bucket so it survives losing the server.
# Cron (as the deploy user):  15 3 * * * /opt/rostersensei/backup.sh >> /opt/rostersensei/backups/backup.log 2>&1
set -euo pipefail
cd "$(dirname "$0")"
mkdir -p backups

file="backups/rostersensei-$(date -u +%Y%m%d-%H%M%S).dump"
docker compose exec -T db pg_dump -U rostersensei -d rostersensei --format=custom > "${file}.part"
mv "${file}.part" "${file}"
echo "$(date -u +%FT%TZ) wrote ${file} ($(du -h "${file}" | cut -f1))"

ls -1t backups/rostersensei-*.dump | tail -n +8 | xargs -r rm --

bucket="$(grep -E '^BACKUP_BUCKET=' .env | cut -d= -f2- || true)"
if [[ -n "${bucket}" ]] && command -v oci > /dev/null; then
  oci os object put --bucket-name "${bucket}" --file "${file}" --name "$(basename "${file}")" --force > /dev/null
  echo "$(date -u +%FT%TZ) copied to bucket ${bucket}"
fi
