#!/usr/bin/env python3
"""
Tries to recover a SWF whose compressed data does not unpack (e.g. image/game/living/living135.swf from the art
upstream: "invalid code lengths set" right at the start, so its first bytes look scrambled). Tries the usual cheap
scramblings of the bytes right after the SWF header:
  - XOR of the first N bytes with one byte, or with a short repeating key (from the file's own extra header and a
    few likely words),
  - the first N bytes reversed, or swapped with the last N bytes,
and keeps the first one whose data unpacks completely to the length in the SWF header.

  python3 deploy/swf-unscramble.py BROKEN.swf [OUT.swf]
Prints what worked (or that nothing did). With OUT, writes the repaired SWF there.
"""
import itertools
import struct
import sys
import zlib

LENGTHS = sorted(set(list(range(1, 65)) + [80, 96, 100, 128, 150, 200, 256, 300, 400, 500, 512, 1000, 1024, 2000,
                                            2048, 4096, 8192, 10000, 16384, 32768, 65536]))


def unpacks(body, expected):
    z = zlib.decompressobj()
    try:
        out = z.decompress(body, expected + 16)
    except zlib.error:
        return False
    return z.eof and len(out) + 8 == expected


def main():
    data = open(sys.argv[1], "rb").read()
    start = next((i for i in range(min(64, len(data) - 8)) if data[i:i + 3] == b"CWS"), None)
    if start is None:
        sys.exit("no CWS signature in the first 64 bytes")
    prefix = data[:start]
    head = data[start:start + 8]
    expected = struct.unpack("<I", head[4:8])[0]
    body = bytearray(data[start + 8:])
    print(f"CWS at {start}, extra header {prefix.hex(' ') or '(none)'}, SWF length {expected}, body {len(body)} bytes")
    if unpacks(bytes(body), expected):
        print("the data already unpacks: nothing to repair")
        return

    keys = [bytes([k]) for k in range(1, 256)]
    words = [prefix, prefix[1:], prefix[2:], prefix[-3:], b"\x5e\x5f", b"7road", b"road7", b"ddt", b"DDT", b"gunny",
             b"Gunny", b"vng", b"VNG", b"zing", b"tank", b"wan", b"7road.com"]
    keys += [w for w in words if len(w) > 1]

    def attempts():
        # (description, function giving the repaired body)
        for skip in (0, 2):  # from the zlib header, or from the deflate data after it
            for key, n in itertools.product(keys, LENGTHS):
                yield f"XOR of {n} bytes from body+{skip} with {key.hex(' ')}", ("xor", skip, key, n)
            for n in LENGTHS:
                yield f"first {n} bytes from body+{skip} reversed", ("rev", skip, None, n)
                yield f"first {n} bytes from body+{skip} swapped with the last {n}", ("swap", skip, None, n)
        for key in keys:
            yield f"whole body XOR {key.hex(' ')}", ("xor", 0, key, len(body))

    tried = 0
    for desc, (kind, skip, key, n) in attempts():
        if skip + n > len(body):
            continue
        b = bytearray(body)
        if kind == "xor":
            for i in range(n):
                b[skip + i] ^= key[i % len(key)]
        elif kind == "rev":
            b[skip:skip + n] = b[skip:skip + n][::-1]
        elif kind == "swap":
            if 2 * n + skip > len(b):
                continue
            first, last = b[skip:skip + n], b[-n:]
            b[skip:skip + n], b[-n:] = last, first
        tried += 1
        if unpacks(bytes(b), expected):
            print("repaired by:", desc)
            if len(sys.argv) > 2:
                open(sys.argv[2], "wb").write(head + bytes(b))
                print("wrote", sys.argv[2])
            return
    print(f"nothing of {tried} tries made it unpack")
    z = zlib.decompressobj()
    try:
        z.decompress(bytes(body))
    except zlib.error as e:
        print("zlib:", e)
    print("first body bytes:", bytes(body[:48]).hex(" "))
    print("last body bytes: ", bytes(body[-16:]).hex(" "))
    sys.exit(1)


if __name__ == "__main__":
    main()
