#!/usr/bin/env bash
# Rolls the stack forward to one image tag: pulls the images, applies database migrations, then
# restarts the containers. If anything fails before the restart, the running version stays up and
# .env goes back to the previous tag.
#   ./deploy.sh <image tag>
set -euo pipefail
cd "$(dirname "$0")"

tag="${1:?usage: deploy.sh <image tag>}"
previous="$(grep -E '^IMAGE_TAG=' .env | cut -d= -f2-)"
site="$(grep -E '^SITE_ADDRESS=' .env | cut -d= -f2-)"

restore() {
  sed -i "s|^IMAGE_TAG=.*|IMAGE_TAG=${previous}|" .env
  echo "Deploy of ${tag} failed; .env is back on ${previous}." >&2
}
trap restore ERR

sed -i "s|^IMAGE_TAG=.*|IMAGE_TAG=${tag}|" .env
docker compose pull --quiet
docker compose up -d --wait db

# One run of the migration bundle, before the new API starts. A failed migration stops the deploy here.
docker compose run --rm --no-deps --entrypoint ./efbundle api

trap - ERR
docker compose up -d --remove-orphans

# Wait for the API to answer through Caddy, database included.
for _ in $(seq 1 30); do
  if curl -fsS --resolve "${site}:443:127.0.0.1" "https://${site}/health/ready" > /dev/null 2>&1; then
    echo "Deployed ${tag}."
    docker image prune -af --filter "until=168h" > /dev/null
    exit 0
  fi
  sleep 2
done
echo "Deployed ${tag}, but /health/ready did not answer within a minute. Check: docker compose logs api" >&2
exit 1
