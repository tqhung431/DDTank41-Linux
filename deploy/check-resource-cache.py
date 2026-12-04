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
Images are accepted in any of the three formats whatever their extension (the upstream has JPEGs named .png, which
the client reads fine). A SWF behind a few extra bytes (today's upstream art, e.g. 00 03 5E 5F 5E then "CWS") is
reported as fixable, as is one with a byte of its compressed data flipped (living135.swf), and any file behind the
upstream's 5-byte marker 00 03 5E 5F 5E (it also flips byte 16 of the file: SWF, PNG or JPEG): --fix repairs them in
place (Tank.Web also does it while downloading, and on start).

Usage (the folder: deploy/docker/data/resource-cache with Docker, resource-cache/ without):
  python3 deploy/check-resource-cache.py deploy/docker/data/resource-cache            # report only
  python3 deploy/check-resource-cache.py deploy/docker/data/resource-cache --move BAD   # move damaged files to BAD/
  python3 deploy/check-resource-cache.py deploy/docker/data/resource-cache --fix        # remove extra SWF headers
Moving (not deleting) keeps them for a look; the game downloads the files again when they are asked for.
Under Docker the cache belongs to the game server's user: run --move with sudo.
"""
import argparse
import os
import shutil
import struct
import sys
import zlib


def swf_offset(path):
    """Length of an extra header before the SWF (0 if none): same rules as Tank.Web's SwfHeader.Find."""
    size = os.path.getsize(path)
    with open(path, "rb") as f:
        d = f.read(80)
    if len(d) < 8 or d[:3] in (b"FWS", b"CWS", b"ZWS"):
        return 0
    for i in range(1, min(64, len(d) - 9) + 1):
        if d[i:i + 3] not in (b"FWS", b"CWS", b"ZWS") or not 0 < d[i + 3] <= 60:
            continue
        if d[i:i + 1] == b"C" and d[i + 8] == 0x78:
            return i
        if d[i:i + 1] == b"Z":
            return i
        if d[i:i + 1] == b"F" and struct.unpack("<I", d[i + 4:i + 8])[0] == size - i:
            return i
    return 0


def unpacks(swf):
    """True when the CWS data in swf unpacks completely (checksum included) to the length in its header."""
    expected = struct.unpack("<I", swf[4:8])[0] - 8
    z = zlib.decompressobj()
    try:
        out = z.decompress(swf[8:], expected + 1)
    except zlib.error:
        return False
    return z.eof and len(out) == expected


MARKER = b"\x00\x03\x5e\x5f\x5e"


def png_header_ok(d):
    n = struct.unpack(">I", d[8:12])[0]
    return len(d) >= 20 + n and zlib.crc32(d[12:16 + n]) == struct.unpack(">I", d[16 + n:20 + n])[0]


def flip_search(swf):
    for i in range(8, min(len(swf), 8 + 64 + 1)):
        swf[i] ^= 0xFF
        if unpacks(bytes(swf)):
            return i
        swf[i] ^= 0xFF
    return None


def repaired(path):
    """(repaired bytes, what was done), or (None, None): same as Tank.Web's ArtRepair.Repair."""
    with open(path, "rb") as f:
        data = f.read()
    if data[:5] == MARKER and len(data) > 5 + 16:
        b = bytearray(data[5:])
        b[16] ^= 0xFF
        if b[:3] == b"CWS" and not unpacks(bytes(b)):
            b[16] ^= 0xFF
            i = flip_search(b)
            return bytes(b), "removed the upstream's marker" + (f", flipped back byte {i}" if i else " (still damaged)")
        if b[:4] == b"\x89PNG" and not png_header_ok(b):
            b[16] ^= 0xFF
            return bytes(b), "removed the upstream's marker"
        return bytes(b), "removed the upstream's marker, flipped back byte 16"
    if not path.lower().endswith(".swf") and data[:3] != b"CWS":
        return None, None
    offset = swf_offset(path)
    swf = bytearray(data[offset:])
    if swf[:3] != b"CWS" or len(swf) < 10 or unpacks(bytes(swf)):
        return (bytes(swf), f"removed a {offset}-byte header") if offset else (None, None)
    i = flip_search(swf)
    if i is not None:
        return bytes(swf), (f"removed a {offset}-byte header, " if offset else "") + f"flipped back byte {i}"
    return (bytes(swf), f"removed a {offset}-byte header") if offset else (None, None)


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
    if head[:5] == MARKER:
        return "fixable: behind the upstream's 5-byte marker"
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
        if sig not in (b"FWS", b"CWS", b"ZWS") and swf_offset(path) > 0:
            return f"fixable: SWF behind a {swf_offset(path)}-byte header"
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
                    if repaired(path)[0] is not None:
                        return "fixable: one byte of its compressed data flipped"
                    return f"damaged zlib data ({e})"
                if not z.eof:
                    return "cut short (zlib data ends early)"
                if total != length:
                    return f"wrong length ({total} of {length} bytes)"
        return None
    if ext in (".png", ".jpg", ".jpeg", ".gif"):
        if head.startswith(b"\xff\xd8\xff"):
            ext = ".jpg"
        elif head.startswith(b"GIF8"):
            ext = ".gif"
        elif head.startswith(b"\x89PNG"):
            ext = ".png"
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
    ap.add_argument("--fix", action="store_true", help="remove the extra header before fixable SWF files, in place")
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
    fixable = [rel for rel, why in bad if why.startswith("fixable")]
    if fixable and args.fix:
        for rel in fixable:
            path = os.path.join(root, rel)
            data, change = repaired(path)
            if data is None:
                continue
            with open(path + ".part", "wb") as f:
                f.write(data)
            os.replace(path + ".part", path)
            why = problem(path)
            print(f"  fixed {rel}: {change}" + (f" (still: {why})" if why else ""))
        bad = [(rel, why) for rel, why in bad if not why.startswith("fixable")]
    if bad and args.move:
        dest = os.path.abspath(args.move)
        for rel, _ in bad:
            target = os.path.join(dest, rel)
            os.makedirs(os.path.dirname(target), exist_ok=True)
            shutil.move(os.path.join(root, rel), target)
        print(f"moved {len(bad)} files to {dest}; the game downloads them again when they are needed")
    elif bad:
        if any(why.startswith("fixable") for _, why in bad):
            print("run again with --fix to repair the fixable ones")
        if any(not why.startswith("fixable") for _, why in bad):
            print("run again with --move DIR to move the damaged ones out of the cache")


if __name__ == "__main__":
    main()
