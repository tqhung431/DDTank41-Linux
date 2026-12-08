# DDTank 4.1 (Gunny) on Linux

A DDTank / Gunny 4.1 private server ported to Linux, with the Flash client running in
the browser through [Ruffle](https://ruffle.rs)

Disclamer: I have no idea how this code works, all I did was ask claude do port to Linux, then I do the testing & ask
Claude to fix any bug I found while playing. I migrate the database to mariadb because it require less resource to run.

Game resources/art/sound files ... are NOT in this repo, the code get the resource from VNG CDN. More on it in [game-art](#game-art)

**What's different from the original server** (gameplay changes, admin site features, bug fixes) is listed in
[CHANGES.md](CHANGES.md).

## Quick start (Docker)

```bash
git clone https://github.com/leduythuccs/DDTank41-Linux.git && cd DDTank41-Linux/deploy/docker

# 1. Init the env with random passwords and the address players open
#    (optional, default http://127.0.0.1:16200; with a Cloudflare tunnel, skip steps 1-2: see below)
./init-env.sh http://127.0.0.1:16200

# 2. Build and start the docker
docker compose up -d --build
docker compose logs -f game        # wait for "All services are running"
```

Open `http://127.0.0.1:16200/index.htm`, click **Đăng ký nhanh** to create an account, then log in.

Only port **16200** has to be reachable from the internet (open it in the firewall). The game socket goes
through the web site, so no other port is needed. With a
[Cloudflare quick tunnel](#temporary-address-through-cloudflare-no-domain-no-open-port), no port has to be opened at all.


That's all you need to do to spin up a server

### Settings (deploy/docker/.env)

`init-env.sh` writes this file; you could edit it and run `docker compose up -d` to apply.

| Variable | Meaning |
|---|---|
| `DDTANK_PUBLIC_URL` | The address players open, e.g. `http://127.0.0.1:16200`, or a domain: `https://example.com` |
| `DDTANK_ADMIN_PASSWORD` | Admin site password. |
| `MARIADB_ROOT_PASSWORD`, `DDTANK_DB_PASSWORD` | MariaDB `root` and the `ddtank` user the servers use. Read only when the databases are created: changing them later does not change the database. |
| `DDTANK_RESOURCE_UPSTREAM` | Where art and sound files are downloaded from when they are not cached. Default to VNG CDN |
| `DDTANK_RUFFLE_URL` | Optional. The Ruffle build the game page loads; default 0.8.0. |
| `DDTANK_ADMIN_BIND`, `DDTANK_DB_BIND` | Optional. Default `127.0.0.1` |
| `DDTANK_TZ` | Optional. Time zone of the game (daily resets, events), default `Asia/Ho_Chi_Minh`. |

### Ports

All in the 162xx range:

| Port | Service | Reachable from |
|---|---|---|
| 16200 | Tank.Web: login page, game page, the client's HTTP API, art files, and a WebSocket proxy to the game server (Ruffle cannot open raw TCP sockets). | the internet |
| 16201 | GameAdmin.Web: the admin site. | the server (127.0.0.1) |
| 16207 | MariaDB: `Project_Player34`, `Project_Game34`, `Db_Membership`. | the server (127.0.0.1) |
| 16202 | Road, the game server. Reached through Tank.Web at `/socket/16202`. | inside the container |
| 16203, 16205, 16206 | Center: login and server coordination. | inside the container |
| 16204 | Fighting: matchmaking and battles. | inside the container |

### Behind nginx (domain and HTTPS)

To serve the game on a domain, let nginx forward it to port 16200:

1. In `.env`, set `DDTANK_PUBLIC_URL` to the address players open, without the port, e.g.
   `DDTANK_PUBLIC_URL=https://game.example.com`. Then `docker compose up -d`.
2. Forward everything to 16200. The game socket is a WebSocket under `/socket/`.

```nginx
server {
    server_name game.example.com;

    location / {
        proxy_pass http://127.0.0.1:16200;
        proxy_http_version 1.1;
        proxy_set_header Host $host;
        proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
    }

    location /socket/ {
        proxy_pass http://127.0.0.1:16200;
        proxy_http_version 1.1;
        proxy_set_header Upgrade $http_upgrade;
        proxy_set_header Connection "upgrade";
        proxy_read_timeout 1h;
        proxy_send_timeout 1h;
    }
}
```

With `https://` in `DDTANK_PUBLIC_URL`, the client uses `wss://` for the game socket by itself.

### Temporary address through Cloudflare (no domain, no open port)

A Cloudflare quick tunnel gives the game a random `https://<words>.trycloudflare.com` address, with no Cloudflare
account and no domain. `cloudflared` connects **out** to Cloudflare, so nothing has to be opened on the router or the
cloud firewall, and players reach the server through Cloudflare, even from networks that cannot reach the server's own
IP. It runs in Docker, so there is nothing to install. From `deploy/docker`, right after cloning (no need to run
`init-env.sh` or know the address first: the first run creates `.env`, then builds and starts the game):

```bash
./quick-tunnel.sh          # starts the tunnel, points the game at it and prints the address to share
./quick-tunnel.sh url      # prints the current address
./quick-tunnel.sh stop     # stops the tunnel and puts back the address the game had before
```

- Starting it writes the new address to `DDTANK_PUBLIC_URL` in `.env` and restarts the game container (about 10
  seconds, players online are disconnected; the very first run also builds the image, which takes a few minutes). The previous address is kept as `DDTANK_PUBLIC_URL_BEFORE_TUNNEL`.
- **The address changes every time the tunnel starts.** After a reboot, or if the link stops working, run
  `./quick-tunnel.sh` again and share the new address. The tunnel does not restart by itself, because a restarted
  tunnel would get an address the game does not know.
- While the tunnel is on, open the game through the tunnel address, also on the server's own network: the game
  sends its pages, art and socket to `DDTANK_PUBLIC_URL`.
- **Anyone with the link can open the game and sign up.** Share it only with people you trust.
- Quick tunnels have no uptime guarantee and are meant for testing; for a permanent address, use a domain with nginx
  (above) or a Cloudflare named tunnel.
- `cloudflared` needs outbound HTTPS to `api.trycloudflare.com` and TCP port 7844 to Cloudflare (it uses http2, not
  QUIC/UDP, which many networks block).

## Database

The game was written for SQL Server: about 550 stored procedures in T-SQL. This branch runs on MariaDB:

- `Database/mariadb/<Db>.schema.sql`, `.data.sql` and `.routines.sql` create the tables, the starting data
  and the procedures. Docker loads them on the first start; `deploy/restore-databases.sh` does the same for
  [Development without Docker](#development-without-docker).
- These scripts were translated from the original SQL Server backups, T-SQL procedures included; a few
  procedures are written by hand in `Database/mariadb/manual/`. They are now the source of the database:
  change them directly.
- `SqlDataProvider` talks to MariaDB through MySqlConnector, and gives the game code the same value types
  SQL Server did.

### Backup, and moving the server to another machine

From `deploy/docker`, `backup.sh` writes one file with the three game databases (accounts, characters, items,
guilds, admin settings; procedures included) and `.env` (passwords, admin login):

```bash
./backup.sh                # -> backups/ddtank-backup-<date>-<time>.tar.gz
```

- It stops the game server during the dump (about a minute; online players are saved and kicked out) and starts
  it again. `--online` skips that, but then misses what online players did since their last save.
- `--with-art` also packs the game art (`data/resource-cache`, `data/resource`, about 1 GB), so the new machine
  does not download it again. `-o FILE` picks the file name.
- The file holds the passwords from `.env`: keep it private.

To move the server: on the new machine install Docker, clone this repository, copy the backup file over (e.g.
`scp`), then:

```bash
cd deploy/docker && ./restore.sh /path/to/ddtank-backup-....tar.gz
```

`restore.sh` asks for confirmation, then:
- takes `.env` from the backup when the folder has none (an existing `.env` is kept);
- copies the art in, if the backup has it;
- starts MariaDB (its first start loads the original data, a few minutes);
- **replaces** the game databases with the backup's and starts the game server.

If the new machine has another address, point the game at it afterwards: set `DDTANK_PUBLIC_URL` in `.env` and
run `docker compose up -d`, or use `./quick-tunnel.sh start`, which sets it. Stop the old server once the new one works, so players do not play on both.

## Game art

The art and sound files (about 1 GB) are **not in this repository**. When the client ask for a file, we download it from
`DDTANK_RESOURCE_UPSTREAM` (default to VNG CDN: `http://gunny.vcdn.vn/`), put it in a cache at `deploy/docker/data/resource-cache/`. 

If you have your own resource files, put it in `deploy/docker/data/resource`. The order of lookup is:
1. Check if file is in `/resource`
2. Check if file is in `/resource-cache`
3. Get file from `DDTANK_RESOURCE_UPSTREAM`


(Without Docker, the folders are `resource/` and `resource-cache/` at the repository root.)

**Download everything ahead of time (recommended).** Fetching files on demand makes the first match on each map
slow, and if the upstream is slow or unreachable from the server, the match loading screen stops below 100% and
sends you back to the room after its 64-second countdown (see [Troubleshooting](#troubleshooting)). Run this
once while the game is running (Docker or not, it uses whichever `.env` exists). It works out the file names from
the database and skips files that are already cached or known to be missing, so you can stop it and run it again:

```bash
python3 deploy/prefetch-resources.py --jobs 2 --delay 0.2
```

Keep a copy of the filled `resource-cache/`: copied into another server's cache folder, it saves the download, and
it keeps the game playable if the upstream ever goes away.

## Troubleshooting

**Match loading stops below 100%, then you are back in the room.** The loading screen waits until every file of the
match (map, bombs, every player's outfit and weapon, pets) has loaded, for 64 seconds (94 in dungeons). A file that
cannot be downloaded or arrives too late keeps it below 100%. Look for upstream errors and slow files:

```bash
grep -E "Upstream|fetch failed|Not caching" deploy/docker/data/logs/web.log | tail -20
```
```bash
grep " /resource/" deploy/docker/data/logs/web.log | awk '{ms = $NF; sub("ms", "", ms); if (ms + 0 > 5000) print}' | tail -20
```

If no art file failed, the game itself names what it was waiting for, 50 seconds into a stuck loading:

```bash
grep "Match loading timed out" deploy/docker/data/logs/web.log | tail -3
```

For example `LoadBombManager.getLoadBombComplete ... false 1,3,4` (the bombs of those weapons), or
`_gameInfo.loaderMap.completed false` (the map).

`Upstream fetch failed` or files taking several seconds mean the server cannot reach `DDTANK_RESOURCE_UPSTREAM`
well (it is in Vietnam; a server abroad, e.g. in a cloud region far away, can be slow or blocked): download
everything ahead of time (above), or copy a filled cache from a machine that can reach it. A match that has loaded
once on a map is faster the next time, because its files are then cached.

**Screens do not load (the lobby, Ải Viễn Chinh…) but the log shows no failed file.** A damaged file in the art
cache (empty, cut short, or an error page saved under an art name) is served like a good one. Find them, then move
them out of the cache; the game downloads them again when they are needed:

```bash
python3 deploy/check-resource-cache.py deploy/docker/data/resource-cache
```
```bash
sudo python3 deploy/check-resource-cache.py deploy/docker/data/resource-cache --move deploy/docker/data/resource-bad
```

A SWF reported as "fixable" (a few extra bytes before it, or one flipped byte, in today's upstream art) is repaired
in place with `--fix`;
Tank.Web also repairs them when it downloads them and when it starts.

**A dungeon stage stays at 98-99% loading, with a 404 in the browser console.** Some files the 4.1 dungeons ask for
are gone from VNG today (e.g. `image/game/effect/3/1124object3.swf`, Bộ Lạc Tà Thần stage 3). The client now goes on
without such a file after its retries (what the file drew is just not shown), so update the client if it still
waits. To list every dungeon, monster and map file the server cannot serve, and SWF files that load but lack the class the
game waits for:

```bash
python3 deploy/check-mission-files.py
```

A 404 there means VNG no longer has the file; with a resource pack that has it, put it in `deploy/docker/data/resource/`.

**The game feels a bit slow.** The Flash client runs in Ruffle, an emulator, so it needs a reasonably fast PC and a
browser with hardware acceleration on (Chrome or Edge work best). Also keep the server close to the players: every
shot goes to the server and back, plus a detour through Cloudflare with the quick tunnel.

## Admin site

Port 16201 (see [Ports](#ports)); <http://127.0.0.1:8081/> without Docker. The password is
`DDTANK_ADMIN_PASSWORD` in the `.env` file.

- **SendMail:** mail with up to 5 items (strengthen level, hợp thành, expiry), or xu, vàng and lễ kim. The
  receiver can be an account name, a character name or a character ID. Online players get the mail
  immediately.
- **Cấu hình:** game options, such as strengthening always succeeding or no captcha, the EXP, gold and guild
  contribution rates, the strengthening success chance, luck for boxes and battle drops, and VIP for a character
  (the full list is in [CHANGES.md](CHANGES.md#options-on-the-admin-site-cấu-hình)). A change applies to the running
  server at once.
- **Thông báo:** the server notices players see when they log in. Changes apply without a restart.

## Development without Docker

To work on the code, run the servers directly. You need Linux, Docker (for MariaDB only, with your user in
the `docker` group), the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) (`dotnet` on the
PATH, or `~/.dotnet/dotnet`) and Python 3. The servers then use the original ports (8080, 8081, 9500...),
all on `127.0.0.1`.

1. Create `deploy/.env` with `MARIADB_ROOT_PASSWORD`, `DDTANK_DB_PASSWORD`,
   `DDTANK_RUFFLE_URL=https://unpkg.com/@ruffle-rs/ruffle@0.8.0/ruffle.js` and
   `DDTANK_RESOURCE_UPSTREAM=http://gunny.vcdn.vn/`.
2. Start MariaDB, create the databases and write the service configs:
   `cd deploy && (cd mariadb && docker compose --env-file ../.env up -d) && ./restore-databases.sh && ./configure-local.sh`
3. Build and run (Ctrl+C stops all services cleanly):
   `dotnet build DDTank.Server.Linux.sln && deploy/run-local.sh`

Open <http://127.0.0.1:8080/index.htm>; the admin site is <http://127.0.0.1:8081/>. Logs are in
`deploy/logs/*.log`. If a service hangs at "starting...", another process probably still holds its port
(check with `ss -tlnp`).

Optional in `deploy/.env`: `DDTANK_ADMIN_PASSWORD` (generated when missing), `DDTANK_DB_HOST` /
`DDTANK_MARIADB_PORT` (default `127.0.0.1` / `3306`), and `DDTANK_PORT_OFFSET`, added to every port to run a
second copy next to another one. After changing it, run `deploy/configure-local.sh` again and restart
`run-local.sh`. `deploy/restore-databases.sh --force` recreates the databases (**this deletes all accounts
and characters**).

## Client patches

The game code is `Source Flash/FlashSV1/2.png`, a SWF despite its name. Its decompiled source is in
`Source Flash/src`. Some classes are patched to work around Ruffle differences, such as broken crater
masks, slow loading, drag and drop, music switching and stutter on the reward screen. Each patch is
described at the top of `deploy/patch-client.sh`.

To change the client: edit the class in `Source Flash/src`, add it to `CLASSES` in `deploy/patch-client.sh`,
then rebuild `2.png` with [JPEXS FFDec](https://github.com/jindrapetrik/jpexs-decompiler/releases) 26.5.0
(needs Java):

```bash
FFDEC=/path/to/ffdec.jar deploy/patch-client.sh
```

The character creation screen is a separate file, `Source Flash/FlashSV1/1.png`. Its patched classes are in
`Source Flash/src-register` (listed in `REGISTER_CLASSES`), and the same script rebuilds it.

Browsers check for a new client on every load, so a normal page reload picks up a rebuilt `2.png`.

