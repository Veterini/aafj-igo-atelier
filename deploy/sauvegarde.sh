#!/bin/sh
# Sauvegarde quotidienne de la base SQLite (à planifier avec cron sur le serveur) :
#   0 3 * * * /chemin/vers/deploy/sauvegarde.sh
set -e
DEST="${1:-$HOME/sauvegardes-igo}"
mkdir -p "$DEST"
cd "$(dirname "$0")"
docker compose exec -T app sh -c 'cat /data/atelier.db' > "$DEST/atelier-$(date +%F).db"
find "$DEST" -name 'atelier-*.db' -mtime +60 -delete
