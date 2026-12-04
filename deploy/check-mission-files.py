#!/usr/bin/env python3
"""
Lists the art files dungeon missions need that the game server cannot serve (not in the resource folder or cache,
and the art upstream answers 404). Such a file used to stop match loading at 98-99% for everyone in the room (the
client now skips it after its retries, and the object it draws stays invisible).

What is checked:
  - every AddLoadingFile(2, "...") in the mission scripts (Game.Server/GameServerScript), and
  - the ResourcesPath of every monster/NPC in Project_Game34.NPC_Info (read with docker exec, like
    prefetch-resources.py; skipped with --no-db).
Each file is asked for at the game server (default http://127.0.0.1:16200/resource/...), which also downloads and
caches it from the upstream when it can.

Usage, from the repository root on the machine that runs the game:
  python3 deploy/check-mission-files.py
  python3 deploy/check-mission-files.py --server http://127.0.0.1:16200 --no-db
"""
import argparse
import os
import re
import subprocess
import sys
import urllib.error
import urllib.request
from concurrent.futures import ThreadPoolExecutor

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
LOAD_RE = re.compile(r'AddLoadingFile\(\s*2\s*,\s*"([^"]+)"')


def script_files():
    """{path: set of script names}"""
    found = {}
    base = os.path.join(ROOT, "Game.Server", "GameServerScript")
    for dirpath, _, files in os.walk(base):
        for name in files:
            if not name.endswith(".cs"):
                continue
            with open(os.path.join(dirpath, name), encoding="utf-8", errors="replace") as f:
                for path in LOAD_RE.findall(f.read()):
                    found.setdefault(path, set()).add(name[:-3])
    return found


def npc_files():
    env = {}
    env_file = os.path.join(ROOT, "deploy", "docker", ".env")
    if os.path.exists(env_file):
        for line in open(env_file, encoding="utf-8"):
            if "=" in line and not line.lstrip().startswith("#"):
                k, v = line.rstrip("\n").split("=", 1)
                env[k.strip()] = v.strip().strip('"').strip("'")
    password = env.get("MARIADB_ROOT_PASSWORD")
    if not password:
        print("no MARIADB_ROOT_PASSWORD in deploy/docker/.env: monsters not checked (use --no-db to hide this)")
        return {}
    out = subprocess.run(
        ["docker", "exec", "-e", "MYSQL_PWD=" + password, "ddtank-mariadb-1", "mariadb", "-uroot", "-N", "-B", "-e",
         "SELECT ID, Name, ResourcesPath FROM Project_Game34.NPC_Info WHERE IFNULL(ResourcesPath,'') <> ''"],
        capture_output=True, text=True)
    if out.returncode != 0:
        print("cannot read NPC_Info:", out.stderr.strip())
        return {}
    found = {}
    for line in out.stdout.splitlines():
        parts = line.split("\t")
        if len(parts) == 3:
            found.setdefault(parts[2].strip(), set()).add(f"NPC {parts[0]} {parts[1]}")
    return found


def status(server, path):
    url = server.rstrip("/") + "/resource/" + path.lstrip("/")
    try:
        with urllib.request.urlopen(urllib.request.Request(url), timeout=90) as r:
            r.read()
            return r.status
    except urllib.error.HTTPError as e:
        return e.code
    except Exception as e:  # noqa: BLE001
        return str(e)


def main():
    ap = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    ap.add_argument("--server", default="http://127.0.0.1:16200", help="the game web server (default %(default)s)")
    ap.add_argument("--no-db", action="store_true", help="do not check the monsters' files from the database")
    ap.add_argument("--jobs", type=int, default=4)
    args = ap.parse_args()

    files = script_files()
    if not args.no_db:
        for path, users in npc_files().items():
            files.setdefault(path, set()).update(users)
    print(f"checking {len(files)} files at {args.server} ...", flush=True)
    paths = sorted(files)
    with ThreadPoolExecutor(args.jobs) as pool:
        results = list(pool.map(lambda p: status(args.server, p), paths))
    bad = [(p, s) for p, s in zip(paths, results) if s != 200]
    print(f"{len(paths) - len(bad)} ok, {len(bad)} not available")
    for path, s in bad:
        users = sorted(files[path])
        more = f" (+{len(users) - 6} more)" if len(users) > 6 else ""
        print(f"  {s}  {path}\n        used by: {', '.join(users[:6])}{more}")
    sys.exit(1 if bad else 0)


if __name__ == "__main__":
    main()
