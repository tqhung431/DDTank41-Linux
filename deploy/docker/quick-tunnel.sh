#!/usr/bin/env bash
# Puts the game on a temporary https://<random>.trycloudflare.com address through a Cloudflare quick tunnel:
# no Cloudflare account, no domain, no open port (cloudflared connects out to Cloudflare).
#   ./quick-tunnel.sh          start a tunnel (or a new one), point the game at it, print the address
#   ./quick-tunnel.sh url      print the current address
#   ./quick-tunnel.sh stop     stop the tunnel and put back the address the game had before
# The address changes every time the tunnel starts: after a reboot, or if the link stops working, run it again
# and share the new address. Anyone with the link can open the game and sign up.
set -euo pipefail
cd "$(dirname "$0")"
# First run: create .env (random passwords). Its address is replaced by the tunnel's below.
if [ ! -e .env ]; then
  [ "${1:-start}" = start ] || { echo "no .env: run ./quick-tunnel.sh (or ./init-env.sh) first"; exit 1; }
  ./init-env.sh
fi

compose() { docker compose --profile tunnel "$@"; }
env_get() { sed -n "s/^$1=//p" .env | tail -n 1; }
env_set() { # name, value: replaces the line, or adds it
  if grep -q "^$1=" .env; then sed -i "s|^$1=.*|$1=$2|" .env; else printf '%s=%s\n' "$1" "$2" >> .env; fi
}
# A quick tunnel's name is random words joined by "-" (https://seasonal-deck-organisms-sf.trycloudflare.com);
# requiring a "-" skips https://api.trycloudflare.com, which cloudflared names in its error messages.
tunnel_url() {
  compose logs --no-log-prefix cloudflared 2>/dev/null \
    | grep -oE 'https://[a-z0-9]+(-[a-z0-9]+)+\.trycloudflare\.com' | tail -n 1 || true
}
tunnel_running() { [ -n "$(compose ps -q --status running cloudflared 2>/dev/null)" ]; }

# Recreates the game container with DDTANK_PUBLIC_URL from .env and waits until all servers are up.
restart_game() {
  local since
  since=$(date -u +%Y-%m-%dT%H:%M:%SZ)
  echo "(re)starting the game with DDTANK_PUBLIC_URL=$(env_get DDTANK_PUBLIC_URL) (players online are disconnected;"
  echo "the first time, this builds the image and creates the databases: a few minutes)"
  compose up -d game
  for _ in $(seq 1 300); do
    if compose logs --since "$since" game 2>/dev/null | grep -q "All services are running"; then return; fi
    if compose logs --since "$since" game 2>/dev/null | grep -qE "FAILED|did not start"; then
      compose logs --since "$since" game | tail -30; exit 1
    fi
    sleep 1
  done
  echo "the game did not start in 5 minutes: docker compose logs game"; exit 1
}

case "${1:-start}" in
  start)
    echo "starting the Cloudflare quick tunnel..."
    # A fresh container, so its log holds only the new address.
    compose up -d --force-recreate --no-deps cloudflared
    url=
    for _ in $(seq 1 60); do
      url=$(tunnel_url)
      [ -n "$url" ] && break
      tunnel_running || break # cloudflared gave up (no network, Cloudflare refused...)
      sleep 1
    done
    if [ -z "$url" ]; then
      echo "cloudflared did not get an address (the game was not changed):"
      compose logs --no-log-prefix --tail 30 cloudflared
      echo "It needs outbound HTTPS to api.trycloudflare.com and TCP 7844 to Cloudflare."
      exit 1
    fi
    # Remember the normal address once, for "stop".
    if ! grep -q '^DDTANK_PUBLIC_URL_BEFORE_TUNNEL=' .env; then
      env_set DDTANK_PUBLIC_URL_BEFORE_TUNNEL "$(env_get DDTANK_PUBLIC_URL)"
    fi
    env_set DDTANK_PUBLIC_URL "$url"
    restart_game
    # A brand-new trycloudflare.com name can take a few seconds to resolve.
    for _ in $(seq 1 30); do
      curl -fsS -o /dev/null --max-time 10 "$url/index.htm" 2>/dev/null && break
      sleep 2
    done
    echo
    echo "Game address (share it with your family): $url/index.htm"
    echo "It changes whenever the tunnel restarts: run ./quick-tunnel.sh again after a reboot."
    ;;
  url)
    url=$(tunnel_url)
    if [ -n "$url" ] && tunnel_running; then echo "$url/index.htm"
    else echo "no tunnel running: ./quick-tunnel.sh"; exit 1; fi
    ;;
  stop)
    compose stop cloudflared
    compose rm -f cloudflared >/dev/null
    before=$(env_get DDTANK_PUBLIC_URL_BEFORE_TUNNEL)
    if [ -n "$before" ]; then
      env_set DDTANK_PUBLIC_URL "$before"
      sed -i '/^DDTANK_PUBLIC_URL_BEFORE_TUNNEL=/d' .env
      restart_game
      echo "tunnel stopped; the game is back on $before/index.htm"
    else
      echo "tunnel stopped (DDTANK_PUBLIC_URL unchanged: $(env_get DDTANK_PUBLIC_URL))"
    fi
    ;;
  *)
    echo "usage: ./quick-tunnel.sh [start|url|stop]"; exit 1
    ;;
esac
