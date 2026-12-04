#!/usr/bin/env python3
"""
Shows what is in SWF files, to find out why the game cannot open one: size, first bytes, where the SWF starts,
and whether its compressed data unpacks to the length its header gives.
  python3 deploy/swf-info.py FILE...
"""
import sys, zlib, struct, os
for p in sys.argv[1:]:
    d = open(p, "rb").read()
    print(p, len(d), "bytes, head:", d[:16].hex(" "))
    i = next((k for k in range(min(64, len(d) - 3)) if d[k:k+3] in (b"CWS", b"FWS", b"ZWS")), -1)
    if i < 0:
        print("  no SWF signature"); continue
    n = struct.unpack("<I", d[i+4:i+8])[0]
    z = zlib.decompressobj(); out = 0
    try:
        out = len(z.decompress(d[i+8:])) + 8
        print(f"  {d[i:i+3].decode()} at {i}, header says {n}, unpacked {out}, complete={z.eof}, left over {len(z.unused_data)}")
    except zlib.error as e:
        print(f"  {d[i:i+3].decode()} at {i}, header says {n}, zlib error: {e}")
