#!/usr/bin/env bash
# Try NexusDesk locally with one command: builds and starts the production stack at https://localhost
# and fills it with demo data. Needs only Docker (ports 80 and 443 free).
#
#   ./deploy/demo-up.sh          then open https://localhost (accept the local certificate)
#   cd deploy && docker compose down -v      stop and delete everything again
set -euo pipefail
cd "$(dirname "$0")"

if [ ! -f .env ]; then
    # Random passwords for this local stack only; letters and digits, so they fit in connection strings.
    random() { LC_ALL=C tr -dc 'a-z0-9' </dev/urandom | head -c 32; }
    awk -v pg="$(random)" -v app="$(random)" '
        /^POSTGRES_PASSWORD=$/      { print "POSTGRES_PASSWORD=" pg; next }
        /^NEXUSDESK_APP_PASSWORD=$/ { print "NEXUSDESK_APP_PASSWORD=" app; next }
        { print }' .env.example > .env
    echo "Created deploy/.env with random local passwords."
fi

docker compose up -d --build
docker compose run --rm seed-demo
