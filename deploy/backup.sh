#!/usr/bin/env bash
# Backup dos bancos do OlimposHub (rode na pasta do projeto, na VPS).
# Agendar todo dia às 3h:  crontab -e  →  0 3 * * * cd /opt/olimposhub && ./deploy/backup.sh >> /var/log/olimpos-backup.log 2>&1
set -euo pipefail

DIR="${BACKUP_DIR:-/opt/backups/olimposhub}"
KEEP_DAYS="${KEEP_DAYS:-7}"
STAMP="$(date +%Y-%m-%d_%H%M)"
mkdir -p "$DIR"

# shellcheck disable=SC1091
source .env

docker exec olimpos-postgres pg_dump -U olimpos -d olimposhub -Fc > "$DIR/postgres_$STAMP.dump"
docker exec olimpos-mongo mongodump --quiet --archive --gzip \
  --username olimpos --password "$MONGO_PASSWORD" --authenticationDatabase admin --db olimposhub > "$DIR/mongo_$STAMP.archive.gz"

find "$DIR" -type f -mtime +"$KEEP_DAYS" -delete
echo "$(date '+%F %T') backup ok em $DIR"
