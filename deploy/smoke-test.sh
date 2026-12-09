#!/usr/bin/env bash
# End-to-end check of the production setup, on a THROWAWAY stack on this computer (NEXUSDESK_DOMAIN=localhost).
# It registers a test organization, restarts the API, and restores a backup, which replaces the whole database.
# Never run it against a real server.
#
#   cd deploy && cp .env.example .env  (fill in the two passwords)  &&  docker compose up -d --build
#   ./smoke-test.sh
set -euo pipefail
cd "$(dirname "$0")"

domain=$(docker compose config --format json | grep -o '"NEXUSDESK_DOMAIN": *"[^"]*"' | head -1 | cut -d'"' -f4)
if [ "$domain" != "localhost" ]; then
    echo "Refusing to run: NEXUSDESK_DOMAIN is '$domain'. This test restores a backup and is for localhost only." >&2
    exit 2
fi

https_port=$(docker compose port web 443 | cut -d: -f2)
http_port=$(docker compose port web 80 | cut -d: -f2)
base="https://localhost:$https_port"
jar=$(mktemp)
trap 'rm -f "$jar"' EXIT

# -k: Caddy's certificate for "localhost" comes from its own local authority, which this computer doesn't trust.
curl_() { curl -sS -k -b "$jar" -c "$jar" "$@"; }
xsrf() { awk '$6 == "XSRF-TOKEN" { print $7 }' "$jar"; }
# POST/PUT with the anti-forgery header, like the Angular app does.
send() { # send <method> <path> <json body> [curl options...]
    local method=$1 path=$2 body=$3; shift 3
    curl_ -X "$method" -H "Content-Type: application/json" -H "X-XSRF-TOKEN: $(xsrf)" -d "$body" "$base$path" "$@"
}
status() { curl_ -o /dev/null -w '%{http_code}' "$@"; }

pass=0
check() { # check <description> <expected> <actual>
    if [ "$2" = "$3" ]; then echo "  ok    $1"; pass=$((pass + 1));
    else echo "  FAIL  $1 (expected '$2', got '$3')" >&2; exit 1; fi
}

wait_ready() {
    for _ in $(seq 1 60); do
        [ "$(status "$base/health/ready")" = "200" ] && return 0
        sleep 1
    done
    echo "API did not become ready" >&2; exit 1
}

echo "Web server and HTTPS"
wait_ready
check "plain HTTP redirects to HTTPS" "308" "$(curl -sS -o /dev/null -w '%{http_code}' "http://localhost:$http_port/")"
check "health check over HTTPS" "200" "$(status "$base/health/ready")"
headers=$(curl_ -D - -o /dev/null "$base/")
check "HSTS header" "1" "$(grep -ci '^strict-transport-security: max-age=31536000' <<<"$headers")"
check "Content-Security-Policy header" "1" "$(grep -ci "^content-security-policy: default-src 'self'" <<<"$headers")"
check "no Server header" "0" "$(grep -ci '^server:' <<<"$headers" || true)"
check "app pages fall back to index.html" "1" "$(curl_ "$base/customers/some-page" | grep -c '<app-root')"

echo "Sign-up, cookies and data"
curl_ -o /dev/null "$base/api/v1/auth/antiforgery"
email="smoke-$(date +%s)@example.test"
check "register an organization" "201" "$(send POST /api/v1/auth/register \
    "{\"organizationName\":\"Smoke Test GmbH\",\"displayName\":\"Smoke\",\"email\":\"$email\",\"password\":\"a long smoke test passphrase\"}" \
    -o /dev/null -w '%{http_code}')"
# The API marks XSRF-TOKEN Secure only if it knows the request was HTTPS: proves it trusts Caddy's X-Forwarded-Proto.
check "API sees HTTPS through the proxy" "TRUE" "$(awk '$6 == "XSRF-TOKEN" { print $4 }' "$jar")"
check "session cookie is Secure + HttpOnly" "1" "$(grep -c '^#HttpOnly_localhost.*TRUE.*nexusdesk.session' "$jar")"
curl_ -o /dev/null "$base/api/v1/auth/antiforgery"   # the token is bound to the user: fetch it again after sign-up
check "create customer A (before the backup)" "201" "$(send POST /api/v1/customers \
    '{"kind":"Company","name":"Customer A","billingAddress":{"street":"Hauptstr. 1","postalCode":"10115","city":"Berlin","country":"DE"}}' \
    -o /dev/null -w '%{http_code}')"

echo "API restart keeps sessions (cookie keys on a volume)"
docker compose restart api >/dev/null 2>&1
wait_ready
check "still signed in after restart" "200" "$(status "$base/api/v1/auth/me")"

echo "Backup and restore"
backup=$(docker compose exec -T backup nexusdesk-backup now | grep -o '/backups/[^ ]*\.dump')
check "backup file written" "1" "$(docker compose exec -T backup sh -c "test -s $backup && echo 1")"
check "create customer B (after the backup)" "201" "$(send POST /api/v1/customers \
    '{"kind":"Company","name":"Customer B","billingAddress":{"street":"Hauptstr. 2","postalCode":"10115","city":"Berlin","country":"DE"}}' \
    -o /dev/null -w '%{http_code}')"
docker compose stop api >/dev/null 2>&1
docker compose exec -T backup nexusdesk-backup restore "$backup" --yes >/dev/null
docker compose start api >/dev/null 2>&1
wait_ready
customers=$(curl_ "$base/api/v1/customers")
check "customer A is back" "1" "$(grep -o '"Customer A"' <<<"$customers" | wc -l | tr -d ' ')"
check "customer B is gone (made after the backup)" "0" "$(grep -o '"Customer B"' <<<"$customers" | wc -l | tr -d ' ')"
check "API still uses its restricted login after restore" "nexusdesk_app" \
    "$(docker compose exec -T postgres psql -U nexusdesk -d nexusdesk -tAc \
        "SELECT usename FROM pg_stat_activity WHERE application_name <> 'psql' AND usename IS NOT NULL AND backend_type = 'client backend' LIMIT 1")"

echo "All $pass checks passed."
