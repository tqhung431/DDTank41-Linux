#!/usr/bin/env python3
"""
Finds damaged files in the game art cache (or resource pack): empty files, files cut short, and files whose
content is not what their name says (an error page saved as .swf/.png, ...). A damaged file is served with
status 200, so the server log shows nothing, but the game client can fail to build a screen with it (the
lobby, Ải Viễn Chinh, a match that never finishes loading).

Checks by extension:
  .swf  FWS/CWS/ZWS header, and the length in the header matches (CWS: the zlib data unpacks to that length)
  .png  PNG signature and an IEND chunk at the end      .jpg/.jpeg  JPEG start and end markers
  .gif  GIF8 header                                        .xml  starts with "<" (after a BOM/blank)
  .flv  FLV header                                         any   not empty, not an HTML page

Usage (the folder: deploy/docker/data/resource-cache with Docker, resource-cache/ without):
  python3 deploy/check-resource-cache.py deploy/docker/data/resource-cache            # report only
  python3 deploy/check-resource-cache.py deploy/docker/data/resource-cache --move BAD   # move damaged files to BAD/
Moving (not deleting) keeps them for a look; the game downloads the files again when they are asked for.
Under Docker the cache belongs to the game server's user: run --move with sudo.
"""
import argparse
import os
import shutil
import struct
import sys
import zlib


def problem(path):
    """None when the file looks complete, else a short reason."""
    size = os.path.getsize(path)
    if size == 0:
        return "empty"
    ext = os.path.splitext(path)[1].lower()
    with open(path, "rb") as f:
        head = f.read(64)
        f.seek(max(0, size - 16))
        tail = f.read()
    low = head.lstrip(b"\xef\xbb\xbf \t\r\n").lower()
    if ext not in (".xml", ".html", ".htm", ".txt") and (low.startswith(b"<!doctype html") or low.startswith(b"<html")):
        return "an HTML page"
    # Judge by content first: the game also uses SWF files and zips named .png (2.png, ui/*/xml/xml.png), and
    # 1.png is a SWF behind a 37-byte "road7<md5>" header.
    if head[:4] == b"PK\x03\x04":
        return None
    if head[:5] == b"road7" and head[37:40] in (b"FWS", b"CWS", b"ZWS"):
        return None
    if head[:3] in (b"FWS", b"CWS", b"ZWS"):
        ext = ".swf"
    if ext == ".swf":
        sig = head[:3]
        if sig not in (b"FWS", b"CWS", b"ZWS") or len(head) < 8:
            return "not a SWF"
        length = struct.unpack("<I", head[4:8])[0]
        if sig == b"FWS" and size != length:
            return f"cut short ({size} of {length} bytes)"
        if sig == b"CWS":
            with open(path, "rb") as f:
                f.seek(8)
                z = zlib.decompressobj()
                total = 8
                try:
                    while True:
                        chunk = f.read(1 << 20)
                        if not chunk:
                            break
                        total += len(z.decompress(chunk))
                    total += len(z.flush())
                except zlib.error as e:
                    return f"damaged zlib data ({e})"
                if not z.eof:
                    return "cut short (zlib data ends early)"
                if total != length:
                    return f"wrong length ({total} of {length} bytes)"
        return None
    if ext == ".png":
        if not head.startswith(b"\x89PNG\r\n\x1a\n"):
            return "not a PNG"
        if b"IEND" not in tail:
            return "cut short (no IEND)"
        return None
    if ext in (".jpg", ".jpeg"):
        if not head.startswith(b"\xff\xd8\xff"):
            return "not a JPEG"
        if b"\xff\xd9" not in tail:
            return "cut short (no end marker)"
        return None
    if ext == ".gif":
        return None if head.startswith(b"GIF8") else "not a GIF"
    if ext == ".xml":
        return None if low.startswith(b"<") else "not XML"
    if ext == ".flv":
        return None if head.startswith(b"FLV") else "not an FLV"
    return None


def main():
    ap = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    ap.add_argument("folder", help="the art cache or resource folder")
    ap.add_argument("--move", metavar="DIR", help="move damaged files here (same sub-folders)")
    args = ap.parse_args()
    root = os.path.abspath(args.folder)
    if not os.path.isdir(root):
        sys.exit(f"{root} is not a folder")
    checked = 0
    bad = []
    for dirpath, _, files in os.walk(root):
        for name in files:
            if name.startswith(".") or name.endswith(".part"):
                continue
            path = os.path.join(dirpath, name)
            checked += 1
            try:
                why = problem(path)
            except OSError as e:
                why = f"unreadable ({e.strerror})"
            if why:
                bad.append((os.path.relpath(path, root), why))
            if checked % 5000 == 0:
                print(f"  {checked} files checked, {len(bad)} damaged", flush=True)
    print(f"{checked} files checked, {len(bad)} damaged")
    for rel, why in bad[:50]:
        print(f"  {rel}: {why}")
    if len(bad) > 50:
        print(f"  ... and {len(bad) - 50} more")
    if bad and args.move:
        dest = os.path.abspath(args.move)
        for rel, _ in bad:
            target = os.path.join(dest, rel)
            os.makedirs(os.path.dirname(target), exist_ok=True)
            shutil.move(os.path.join(root, rel), target)
        print(f"moved {len(bad)} files to {dest}; the game downloads them again when they are needed")
    elif bad:
        print("run again with --move DIR to move them out of the cache")


if __name__ == "__main__":
    main()
