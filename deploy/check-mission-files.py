#!/usr/bin/env python3
"""
Lists the art files dungeon missions need that the game server cannot serve (not in the resource folder or cache,
and the art upstream answers 404). Such a file used to stop match loading at 98-99% for everyone in the room (the
client now skips it after its retries, and the object it draws stays invisible).

What is checked:
  - every AddLoadingFile(2, "...", "class") in the mission scripts (Game.Server/GameServerScript),
  - the ResourcesPath and ModelID (class) of every monster/NPC in Project_Game34.NPC_Info, and
  - the pictures of every map in Project_Game34.Game_Map (fore.png, back.jpg, dead.png as named there)
    (both read with docker exec, like prefetch-resources.py; skipped with --no-db).
Each file is asked for at the game server (default http://127.0.0.1:16200/resource/...), which also downloads and
caches it from the upstream when it can. For a SWF, the class the game waits for must also be in it: match loading
waits for that class, so a file that loads but has other classes (today's art differs from 4.1's) also stalls it.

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
import zlib
from concurrent.futures import ThreadPoolExecutor

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
LOAD_RE = re.compile(r'AddLoadingFile\(\s*2\s*,\s*"([^"]+)"\s*,\s*"([^"]+)"')


def add(found, path, user, cls=None):
    entry = found.setdefault(path, {"users": set(), "classes": set()})
    entry["users"].add(user)
    if cls:
        entry["classes"].add(cls)


def script_files():
    """{path: {"users": set, "classes": set}}"""
    found = {}
    base = os.path.join(ROOT, "Game.Server", "GameServerScript")
    for dirpath, _, files in os.walk(base):
        for name in files:
            if not name.endswith(".cs"):
                continue
            with open(os.path.join(dirpath, name), encoding="utf-8", errors="replace") as f:
                for path, cls in LOAD_RE.findall(f.read()):
                    add(found, path, name[:-3], cls)
    return found


def query(sql):
    """Rows of a query on the Docker database, or None."""
    env = {}
    env_file = os.path.join(ROOT, "deploy", "docker", ".env")
    if os.path.exists(env_file):
        for line in open(env_file, encoding="utf-8"):
            if "=" in line and not line.lstrip().startswith("#"):
                k, v = line.rstrip("\n").split("=", 1)
                env[k.strip()] = v.strip().strip('"').strip("'")
    password = env.get("MARIADB_ROOT_PASSWORD")
    if not password:
        print("no MARIADB_ROOT_PASSWORD in deploy/docker/.env: monsters and maps not checked (use --no-db to hide this)")
        return None
    out = subprocess.run(
        ["docker", "exec", "-e", "MYSQL_PWD=" + password, "ddtank-mariadb-1", "mariadb", "-uroot", "-N", "-B", "-e", sql],
        capture_output=True, text=True)
    if out.returncode != 0:
        print("cannot read the database:", out.stderr.strip())
        return None
    return [line.split("\t") for line in out.stdout.splitlines()]


def db_files(found):
    rows = query("SELECT ID, Name, ResourcesPath, IFNULL(ModelID,'') FROM Project_Game34.NPC_Info "
                 "WHERE IFNULL(ResourcesPath,'') <> ''")
    for row in rows or []:
        if len(row) == 4:
            add(found, row[2].strip(), f"NPC {row[0]} {row[1]}", row[3].strip())
    if rows is None:
        return
    rows = query("SELECT ID, Name, IFNULL(ForePic,''), IFNULL(BackPic,''), IFNULL(DeadPic,'') FROM Project_Game34.Game_Map")
    for row in rows or []:
        if len(row) != 5:
            continue
        for pic, ext in ((row[2], "png"), (row[3], "jpg"), (row[4], "png")):
            if pic.strip():
                add(found, f"image/map/{row[0]}/{pic.strip()}.{ext}", f"map {row[0]} {row[1]}")


def swf_body(data):
    """The uncompressed SWF (after any extra header), or None."""
    for i in range(0, min(64, len(data) - 8) + 1):
        sig = data[i:i + 3]
        if sig == b"FWS":
            return data[i:]
        if sig == b"CWS":
            try:
                return data[i:i + 8] + zlib.decompressobj().decompress(data[i + 8:])
            except zlib.error:
                return None
        if sig == b"ZWS":
            return None  # LZMA: not checked
    return None


def missing_classes(data, classes):
    """Classes (a.b.Name) whose name and package do not both appear in the SWF's code; None if not checkable."""
    body = swf_body(data)
    if body is None:
        return None
    missing = []
    for cls in sorted(classes):
        package, _, name = cls.rpartition(".")
        if name.encode() not in body or (package and package.encode() not in body):
            missing.append(cls)
    return missing


def check(server, path, classes):
    """(status, problem or None)"""
    url = server.rstrip("/") + "/resource/" + path.lstrip("/")
    try:
        with urllib.request.urlopen(urllib.request.Request(url), timeout=90) as r:
            data = r.read()
            code = r.status
    except urllib.error.HTTPError as e:
        return e.code, None
    except Exception as e:  # noqa: BLE001
        return str(e), None
    if code == 200 and classes and path.lower().endswith(".swf"):
        missing = missing_classes(data, classes)
        if missing is None:
            return code, "not a readable SWF"
        if missing:
            return code, missing
    return code, None


def main():
    ap = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    ap.add_argument("--server", default="http://127.0.0.1:16200", help="the game web server (default %(default)s)")
    ap.add_argument("--no-db", action="store_true", help="do not check the monsters' files from the database")
    ap.add_argument("--jobs", type=int, default=4)
    args = ap.parse_args()

    files = script_files()
    if not args.no_db:
        db_files(files)
    print(f"checking {len(files)} files at {args.server} ...", flush=True)
    paths = sorted(files)
    with ThreadPoolExecutor(args.jobs) as pool:
        results = list(pool.map(lambda p: check(args.server, p, files[p]["classes"]), paths))
    result = dict(zip(paths, results))

    def found_elsewhere(path, cls):
        # A mission can load the same class name from two files (bullet61 from blastout61.swf and bullet61.swf);
        # the class only has to come from one of them.
        users = files[path]["users"]
        return any(q != path and cls in files[q]["classes"] and files[q]["users"] & users
                   and result[q][0] == 200 and (result[q][1] is None or (isinstance(result[q][1], list) and cls not in result[q][1]))
                   for q in paths)

    bad = []
    for p in paths:
        code, why = result[p]
        if isinstance(why, list):
            missing = [c for c in why if not found_elsewhere(p, c)]
            why = "loads, but has no class " + ", ".join(missing) if missing else None
        if code != 200 or why:
            bad.append((p, code, why))
    print(f"{len(paths) - len(bad)} ok, {len(bad)} with a problem")
    for path, code, why in bad:
        users = sorted(files[path]["users"])
        more = f" (+{len(users) - 6} more)" if len(users) > 6 else ""
        print(f"  {code}  {path}" + (f": {why}" if why else ""))
        print(f"        used by: {', '.join(users[:6])}{more}")
    sys.exit(1 if bad else 0)


if __name__ == "__main__":
    main()
