#!/usr/bin/env bash
# Restores a backup made by backup.sh: on a new machine to move the server there, or on the same one.
#
#   On the new machine: install Docker, clone this repository, copy the backup file over (scp...), then
#   cd deploy/docker
#   ./restore.sh /path/to/ddtank-backup-....tar.gz
#
# What it does:
#   - .env: taken from the backup when this folder has none (same passwords and admin login). An existing .env
#     is kept. Either way, if this machine has another address, set DDTANK_PUBLIC_URL in .env and run
#     'docker compose up -d' (or use ./quick-tunnel.sh start, which sets it);
#   - game art (if the backup has it): copied into data/, without replacing files already there;
#   - databases: the game server is stopped, the three game databases are REPLACED by the backup's, and the
#     server is started again. MariaDB is started first if needed (on a new machine, its first start loads the
#     original data, which takes a few minutes, before the backup replaces it).
#
# Everything in the current game databases is lost: back them up first (./backup.sh) if they matter.
set -euo pipefail
cd "$(dirname "$0")"

backup="${1:-}"
yes=0
[ "${2:-}" = "--yes" ] && yes=1
if [ -z "$backup" ] || [ "$backup" = "-h" ] || [ "$backup" = "--help" ]; then
  sed -n '2,/^set -euo/p' "$0" | sed '$d; s/^# \{0,1\}//'
  exit 0
fi
[ -f "$backup" ] || { echo "no file $backup" >&2; exit 1; }
backup=$(cd "$(dirname "$backup")" && pwd)/$(basename "$backup")

work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
tar -xzf "$backup" -C "$work" BACKUP-INFO.txt databases.sql.gz env
echo "backup:"; sed 's/^/  /' "$work/BACKUP-INFO.txt"
gzip -t "$work/databases.sql.gz"

if [ "$yes" = 0 ]; then
  printf 'This REPLACES the game databases on this machine (accounts, characters...). Continue? [y/N] '
  read -r answer
  case "$answer" in y|Y|yes|YES) ;; *) echo "stopped, nothing changed"; exit 1 ;; esac
fi

if [ -f .env ]; then
  echo ".env: keeping this machine's (the backup's is not used)"
else
  install -m 600 "$work/env" .env
  echo ".env: taken from the backup. If this machine has another address, set DDTANK_PUBLIC_URL in .env and"
  echo "      run 'docker compose up -d' after the restore (or ./quick-tunnel.sh start, which sets it)."
fi

if tar -tzf "$backup" | grep -qE '^(resource-cache|resource)/'; then
  echo "copying the game art into data/ (files already there are kept)"
  mkdir -p data
  tar -xzf "$backup" -C data --skip-old-files resource-cache resource 2>/dev/null \
    || tar -xzf "$backup" -C data --skip-old-files resource-cache
fi

echo "starting MariaDB (a first start loads the original data: a few minutes)"
docker compose up -d mariadb >/dev/null
container=$(docker compose ps -q mariadb)
for _ in $(seq 1 120); do
  [ "$(docker inspect -f '{{.State.Health.Status}}' "$container" 2>/dev/null)" = healthy ] && break
  sleep 5
done
[ "$(docker inspect -f '{{.State.Health.Status}}' "$container")" = healthy ] \
  || { echo "MariaDB did not become ready: see 'docker compose logs mariadb'" >&2; exit 1; }

if docker compose ps --status running --services | grep -qx game; then
  echo "stopping the game server"
  docker compose stop game >/dev/null
fi

echo "loading the databases (a minute or two)"
gzip -dc "$work/databases.sql.gz" \
  | docker compose exec -T mariadb sh -c 'MYSQL_PWD="$MARIADB_ROOT_PASSWORD" exec mariadb -uroot'
# The game login and its rights (MariaDB keeps them across the restore; made again in case), and the game
# server's address as the game container sees it: what initdb/10-ddtank.sh does on a first start.
docker compose exec -T mariadb sh -s <<'SH'
set -e
password=$(printf '%s' "$DDTANK_DB_PASSWORD" | sed "s/'/''/g; s/\\\\/\\\\\\\\/g")
MYSQL_PWD="$MARIADB_ROOT_PASSWORD" mariadb -uroot <<SQL
CREATE USER IF NOT EXISTS 'ddtank'@'%' IDENTIFIED BY '$password';
GRANT ALL PRIVILEGES ON \`Project_Player34\`.* TO 'ddtank'@'%';
GRANT ALL PRIVILEGES ON \`Project_Game34\`.* TO 'ddtank'@'%';
GRANT ALL PRIVILEGES ON \`Db_Membership\`.* TO 'ddtank'@'%';
UPDATE Project_Player34.Server_List SET IP = '127.0.0.1', Port = 16202;
SQL
SH

echo "starting the game server"
docker compose up -d game >/dev/null
echo "done. Players' accounts are back; open $(grep -E '^DDTANK_PUBLIC_URL=' .env | cut -d= -f2-)/index.htm"
