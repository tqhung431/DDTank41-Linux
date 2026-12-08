#!/usr/bin/env bash
# Backs up the server into one file, to keep or to move the server to another machine (see restore.sh):
#   - the game databases (Project_Player34, Project_Game34, Db_Membership: accounts, characters, items, guilds,
#     the admin site's settings), procedures included;
#   - .env (passwords, admin login, public address);
#   - with --with-art, also the game art (data/resource-cache and data/resource, about 1 GB), so the new
#     server does not have to download it again.
#
#   cd deploy/docker
#   ./backup.sh                          # writes backups/ddtank-backup-<date>-<time>.tar.gz
#   ./backup.sh --with-art               # the same, with the game art
#   ./backup.sh --online                 # do not stop the game server (see below)
#   ./backup.sh -o /path/to/file.tar.gz
#
# The game server keeps online players in memory and saves them when it stops, so by default it is stopped
# for the backup (players are kicked out; about a minute) and started again afterwards. --online leaves it
# running: the copy is still consistent, but misses what online players did since their last save.
#
# The file contains the passwords in .env: keep it private.
set -euo pipefail
cd "$(dirname "$0")"

with_art=0
online=0
out=""
while [ $# -gt 0 ]; do
  case "$1" in
    --with-art) with_art=1 ;;
    --online) online=1 ;;
    -o) out="${2:?-o needs a file name}"; shift ;;
    -h|--help) sed -n '2,/^set -euo/p' "$0" | sed '$d; s/^# \{0,1\}//'; exit 0 ;;
    *) echo "unknown option: $1 (see ./backup.sh --help)" >&2; exit 2 ;;
  esac
  shift
done

[ -f .env ] || { echo "no .env here: run this in deploy/docker of the server to back up" >&2; exit 1; }
if ! docker compose ps --status running --services 2>/dev/null | grep -qx mariadb; then
  echo "the mariadb service is not running: start it with 'docker compose up -d mariadb'" >&2
  exit 1
fi

stamp=$(date +%Y%m%d-%H%M%S)
[ -n "$out" ] || { mkdir -p backups; out="backups/ddtank-backup-$stamp.tar.gz"; }
work=$(mktemp -d)
restart_game=0
cleanup() {
  rm -rf "$work"
  if [ "$restart_game" = 1 ]; then
    echo "starting the game server again"
    docker compose start game >/dev/null || echo "could not start it: run 'docker compose up -d'" >&2
  fi
}
trap cleanup EXIT

if [ "$online" = 0 ] && docker compose ps --status running --services | grep -qx game; then
  echo "stopping the game server so it saves the players online (up to a minute)"
  docker compose stop game >/dev/null
  restart_game=1
fi

echo "dumping the databases"
docker compose exec -T mariadb sh -c 'MYSQL_PWD="$MARIADB_ROOT_PASSWORD" exec mariadb-dump -uroot \
  --databases Project_Player34 Project_Game34 Db_Membership --add-drop-database \
  --routines --triggers --events --single-transaction --default-character-set=utf8mb4' \
  | gzip > "$work/databases.sql.gz"
# A dump that stopped half way has no completion line at the end.
if ! gzip -dc "$work/databases.sql.gz" | tail -n 1 | grep -q "^-- Dump completed"; then
  echo "the database dump is incomplete; nothing written" >&2
  exit 1
fi

if [ "$restart_game" = 1 ]; then
  echo "starting the game server again"
  docker compose start game >/dev/null
  restart_game=0
fi

cp .env "$work/env"
{
  echo "DDTank server backup"
  echo "made: $(date -Iseconds) on $(hostname)"
  echo "commit: $(git rev-parse --short HEAD 2>/dev/null || echo unknown)"
  echo "art: $([ "$with_art" = 1 ] && echo included || echo not included)"
} > "$work/BACKUP-INFO.txt"

items=(-C "$work" BACKUP-INFO.txt databases.sql.gz env)
if [ "$with_art" = 1 ]; then
  for d in resource-cache resource; do
    if [ -d "data/$d" ] && [ -n "$(ls -A "data/$d" 2>/dev/null)" ]; then
      echo "adding data/$d ($(du -sh "data/$d" 2>/dev/null | cut -f1))"
      items+=(-C "$PWD/data" "$d")
    fi
  done
fi

echo "writing $out"
mkdir -p "$(dirname "$out")"
umask 077
tar -czf "$out.part" "${items[@]}"
mv "$out.part" "$out"
echo "done: $out ($(du -h "$out" | cut -f1)). It contains the passwords in .env: keep it private."
