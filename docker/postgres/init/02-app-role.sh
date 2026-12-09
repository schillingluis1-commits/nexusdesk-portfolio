#!/bin/sh
# Runs once, when the database volume is first created.
# Creates the login the API uses at runtime (see NexusDesk.Persistence.DatabaseRoles): it may read and write rows,
# but not change tables, and row-level security limits it to one tenant per request. Migrations grant its rights.
set -eu
psql -v ON_ERROR_STOP=1 --username "$POSTGRES_USER" --dbname "$POSTGRES_DB" \
     -v app_password="$NEXUSDESK_APP_PASSWORD" <<'SQL'
CREATE ROLE nexusdesk_app LOGIN PASSWORD :'app_password';
SQL
