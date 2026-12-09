#!/bin/sh
# NexusDesk database backups. Runs in the "backup" container of deploy/compose.yaml (postgres image: has pg_dump).
#
#   nexusdesk-backup schedule        wait for BACKUP_TIME every day, back up, delete backups older than BACKUP_KEEP_DAYS
#   nexusdesk-backup now             one backup right now
#   nexusdesk-backup list            show the backups
#   nexusdesk-backup restore FILE --yes
#                                    replace the whole database with FILE (stop the api container first!)
#
# Connection: PGHOST, PGUSER (the database owner), PGPASSWORD, PGDATABASE from the environment.
set -eu
umask 077   # backups contain every customer and invoice: readable by root only

BACKUP_DIR=/backups
BACKUP_TIME="${BACKUP_TIME:-02:30}"
BACKUP_KEEP_DAYS="${BACKUP_KEEP_DAYS:-14}"

log() { echo "$(date '+%Y-%m-%dT%H:%M:%S%z') $*"; }

backup_now() {
    file="$BACKUP_DIR/nexusdesk-$(date '+%Y-%m-%d_%H%M%S').dump"
    # Custom format: compressed, and pg_restore can restore it. Written under a temporary name first, so a
    # half-written file is never mistaken for a good backup.
    pg_dump --format=custom --file="$file.partial"
    mv "$file.partial" "$file"
    log "Backup written: $file ($(du -h "$file" | cut -f1))"
    find "$BACKUP_DIR" -name 'nexusdesk-*.dump' -mtime +"$BACKUP_KEEP_DAYS" -print -delete \
        | while read -r old; do log "Old backup deleted: $old"; done
}

case "${1:-}" in
    schedule)
        log "Backups every day at $BACKUP_TIME ($(date +%Z)), kept for $BACKUP_KEEP_DAYS days, in $BACKUP_DIR."
        last_day=""
        while true; do
            today=$(date +%Y-%m-%d)
            if [ "$(date +%H:%M)" = "$BACKUP_TIME" ] && [ "$today" != "$last_day" ]; then
                # A failed backup is logged; the schedule keeps running and tries again tomorrow.
                backup_now || log "ERROR: backup failed"
                last_day="$today"
            fi
            sleep 30
        done
        ;;
    now)
        backup_now
        ;;
    list)
        ls -lh "$BACKUP_DIR"
        ;;
    restore)
        file="${2:-}"
        [ -f "$file" ] || { echo "Usage: nexusdesk-backup restore /backups/<file>.dump --yes" >&2; exit 2; }
        if [ "${3:-}" != "--yes" ]; then
            echo "This REPLACES the whole NexusDesk database with $file." >&2
            echo "Stop the API first (docker compose stop api), then repeat the command with --yes at the end." >&2
            exit 2
        fi
        log "Restoring $file ..."
        # --clean --if-exists: drop what exists, then recreate everything from the backup (tables, rows, grants,
        # row-level security). One transaction: if anything fails, the database stays as it was.
        pg_restore --clean --if-exists --single-transaction --exit-on-error --dbname="$PGDATABASE" "$file"
        log "Restore finished. Start the API again: docker compose start api"
        ;;
    *)
        sed -n '2,12p' "$0" >&2
        exit 2
        ;;
esac
