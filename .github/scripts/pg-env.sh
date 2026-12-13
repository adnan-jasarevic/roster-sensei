#!/usr/bin/env bash
# Turns DATABASE_URL (the Npgsql connection string the API uses, or a postgres:// URL) into the
# PGHOST/PGPORT/PGDATABASE/PGUSER/PGPASSWORD/PGSSLMODE variables pg_dump and pg_restore read, and adds
# them to $GITHUB_ENV for the later steps. The password is masked first so it never shows in the log.
# The -pooler host is swapped for the direct one, because pg_dump needs a real session.
set -euo pipefail
conn="${DATABASE_URL:?DATABASE_URL is not set}"

host="" port="5432" db="" user="" pass="" ssl="require"
if [[ "$conn" =~ ^postgres(ql)?:// ]]; then
  rest="${conn#*://}"
  creds="${rest%%@*}"; rest="${rest#*@}"
  user="${creds%%:*}"; pass="${creds#*:}"
  hostport="${rest%%/*}"; rest="${rest#*/}"
  host="${hostport%%:*}"; [[ "$hostport" == *:* ]] && port="${hostport##*:}"
  db="${rest%%\?*}"
  user="$(printf '%b' "${user//%/\\x}")"; pass="$(printf '%b' "${pass//%/\\x}")"
else
  IFS=';' read -ra parts <<< "$conn"
  for part in "${parts[@]}"; do
    [[ "$part" == *=* ]] || continue
    key="$(echo "${part%%=*}" | tr -d ' ' | tr '[:upper:]' '[:lower:]')"
    value="${part#*=}"
    case "$key" in
      host|server) host="$value" ;;
      port) port="$value" ;;
      database|initialcatalog) db="$value" ;;
      username|userid|user|uid) user="$value" ;;
      password|pwd) pass="$value" ;;
      sslmode) ssl="$(echo "$value" | tr '[:upper:]' '[:lower:]')" ;;
    esac
  done
fi

[[ -n "$host" && -n "$db" && -n "$user" && -n "$pass" ]] || { echo "DATABASE_URL is missing host, database, user or password." >&2; exit 1; }
[[ "$ssl" == "disable" ]] && ssl="require"

echo "::add-mask::$pass"
host="${host/-pooler./.}"
{
  echo "PGHOST=$host"
  echo "PGPORT=$port"
  echo "PGDATABASE=$db"
  echo "PGUSER=$user"
  echo "PGPASSWORD=$pass"
  echo "PGSSLMODE=$ssl"
} >> "${GITHUB_ENV:?}"
echo "Database: $db on $host"
