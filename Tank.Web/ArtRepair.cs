using System;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using log4net;

namespace Tank.Web
{
    /// <summary>
    /// Undoes what the resource upstream does to some of today's art (any type: SWF, PNG, JPEG): it puts a 5-byte
    /// marker before the file (00 03 5E 5F 5E, "^_^" after two bytes) and flips every bit of byte 16 of the file
    /// itself (living135.swf: 0x16 served as 0xE9; map 1617/dead.png: the first byte of the PNG width, 0x00 served as
    /// 0xFF; map 1616/back.jpg: a byte of the JPEG density). Today's client undoes it; this 4.1 client cannot, so
    /// such a monster, map or crater never loads and the match stays at 98-99%
    /// ("Error decompressing SWF: corrupt deflate stream").
    ///
    /// Where the file can be checked, the repair is: a SWF's data must unpack completely, to the length in its header
    /// and with a matching zlib checksum (any byte in the first 64 of its compressed data may be the flipped one); a
    /// PNG's header chunk must match its CRC. A JPEG has no checksum: the marker alone tells.
    /// A SWF behind another short header (up to 64 bytes) is also found (<see cref="Find"/>).
    /// </summary>
    public static class ArtRepair
    {
        private static readonly ILog log = LogManager.GetLogger(MethodBase.GetCurrentMethod().DeclaringType);

        /// <summary>The bytes the upstream puts before a file it changed.</summary>
        private static readonly byte[] Marker = { 0x00, 0x03, 0x5E, 0x5F, 0x5E };

        /// <summary>The byte of the file (after the marker) that the upstream flips.</summary>
        private const int FlippedByte = 16;

        /// <summary>Most bytes looked at before the SWF signature.</summary>
        private const int MaxPrefix = 64;

        /// <summary>How many bytes from the start of the compressed data may be the flipped one.</summary>
        private const int MaxFlipped = 64;

        /// <summary>File types that may need a repair (read whole while downloading).</summary>
        public static bool MayNeedRepair(string name)
        {
            string ext = Path.GetExtension(name).ToLowerInvariant();
            return ext == ".swf" || ext == ".png" || ext == ".jpg" || ext == ".jpeg" || ext == ".gif";
        }

        public static bool HasMarker(ReadOnlySpan<byte> data)
        {
            return data.Length > Marker.Length + FlippedByte && data.StartsWith(Marker);
        }

        /// <summary>
        /// The file in <paramref name="data"/> as the client can read it, or null when nothing needs changing (or
        /// nothing helps). <paramref name="change"/> says what was done, for the log.
        /// </summary>
        public static byte[] Repair(byte[] data, string name, out string change)
        {
            change = null;
            if (HasMarker(data))
            {
                byte[] file = data.AsSpan(Marker.Length).ToArray();
                file[FlippedByte] ^= 0xFF;
                change = string.Format("removed the upstream's 5-byte marker, flipped back byte {0}", FlippedByte);
                if (IsCws(file, 0) && !Unpacks(file, 0))
                {
                    file[FlippedByte] ^= 0xFF;
                    byte[] swf = FindFlipped(file, out int flipped);
                    change = swf == null
                        ? "removed the upstream's 5-byte marker (its SWF data still does not unpack)"
                        : string.Format("removed the upstream's 5-byte marker, flipped back byte {0}", flipped);
                    return swf ?? file;
                }
                if (IsPng(file) && !PngHeaderOk(file))
                {
                    file[FlippedByte] ^= 0xFF;
                    change = "removed the upstream's 5-byte marker" + (PngHeaderOk(file) ? "" : " (its PNG header still does not match)");
                }
                return file;
            }
            if (!name.EndsWith(".swf", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }
            int offset = Find(data, data.Length);
            if (data.Length - offset < 10 || !IsCws(data, offset) || Unpacks(data, offset))
            {
                if (offset == 0)
                {
                    return null;
                }
                change = string.Format("removed a {0}-byte header", offset);
                return data.AsSpan(offset).ToArray();
            }
            byte[] body = data.AsSpan(offset).ToArray();
            byte[] repaired = FindFlipped(body, out int at);
            if (repaired != null)
            {
                change = (offset > 0 ? string.Format("removed a {0}-byte header, ", offset) : "")
                    + string.Format("flipped back byte {0}", at);
                return repaired;
            }
            if (offset == 0)
            {
                return null;
            }
            change = string.Format("removed a {0}-byte header (its data still does not unpack)", offset);
            return body;
        }

        /// <summary>The CWS file with the one flipped byte put back, or null when no single flip makes it unpack.</summary>
        private static byte[] FindFlipped(byte[] swf, out int at)
        {
            int last = Math.Min(swf.Length - 1, 8 + MaxFlipped);
            for (int i = 8; i <= last; i++)
            {
                swf[i] ^= 0xFF;
                if (Unpacks(swf, 0))
                {
                    at = i;
                    return swf;
                }
                swf[i] ^= 0xFF;
            }
            at = -1;
            return null;
        }

        private static bool IsCws(byte[] d, int i)
        {
            return d.Length - i >= 8 && d[i] == (byte)'C' && d[i + 1] == (byte)'W' && d[i + 2] == (byte)'S';
        }

        private static bool IsPng(byte[] d)
        {
            return d.Length > 33 && d[0] == 0x89 && d[1] == (byte)'P' && d[2] == (byte)'N' && d[3] == (byte)'G';
        }

        /// <summary>True when the PNG's first chunk (IHDR) matches its CRC.</summary>
        private static bool PngHeaderOk(byte[] d)
        {
            int length = (d[8] << 24) | (d[9] << 16) | (d[10] << 8) | d[11];
            if (length < 0 || 16 + length + 4 > d.Length)
            {
                return false;
            }
            uint crc = (uint)((d[16 + length] << 24) | (d[17 + length] << 16) | (d[18 + length] << 8) | d[19 + length]);
            return Crc32(d.AsSpan(12, 4 + length)) == crc;
        }

        private static readonly uint[] CrcTable = BuildCrcTable();

        private static uint[] BuildCrcTable()
        {
            uint[] table = new uint[256];
            for (uint n = 0; n < 256; n++)
            {
                uint c = n;
                for (int k = 0; k < 8; k++)
                {
                    c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
                }
                table[n] = c;
            }
            return table;
        }

        /// <summary>CRC-32 as PNG uses it.</summary>
        private static uint Crc32(ReadOnlySpan<byte> data)
        {
            uint c = 0xFFFFFFFFu;
            foreach (byte b in data)
            {
                c = CrcTable[(c ^ b) & 0xFF] ^ (c >> 8);
            }
            return c ^ 0xFFFFFFFFu;
        }

        /// <summary>
        /// True when the SWF at <paramref name="start"/> is not CWS (not checked here), or its zlib data unpacks
        /// completely (checksum included) to the length its header gives.
        /// </summary>
        public static bool Unpacks(byte[] data, int start)
        {
            if (data.Length - start < 8 || data[start] != (byte)'C' || data[start + 1] != (byte)'W' || data[start + 2] != (byte)'S')
            {
                return true;
            }
            long expected = BitConverter.ToUInt32(data, start + 4) - 8L;
            byte[] buffer = new byte[81920];
            long total = 0;
            try
            {
                using (ZLibStream z = new ZLibStream(new MemoryStream(data, start + 8, data.Length - start - 8), CompressionMode.Decompress))
                {
                    int read;
                    while ((read = z.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        total += read;
                        if (total > expected)
                        {
                            return false;
                        }
                    }
                }
            }
            catch (InvalidDataException)
            {
                return false;
            }
            return total == expected;
        }

        /// <summary>
        /// Where the SWF starts in <paramref name="data"/>: 0 for a normal SWF (or anything not recognised), else the
        /// length of the extra header. Only a signature followed by a plausible SWF header counts: CWS with zlib data
        /// after the 8-byte header, ZWS, or FWS whose length field matches the rest of the file.
        /// </summary>
        public static int Find(ReadOnlySpan<byte> data, long totalLength)
        {
            if (data.Length < 8 || IsSignature(data, 0))
            {
                return 0;
            }
            int last = Math.Min(MaxPrefix, data.Length - 9);
            for (int i = 1; i <= last; i++)
            {
                if (!IsSignature(data, i) || data[i + 3] == 0 || data[i + 3] > 60)
                {
                    continue;
                }
                if (data[i] == (byte)'C' && data[i + 8] == 0x78)
                {
                    return i;
                }
                if (data[i] == (byte)'Z')
                {
                    return i;
                }
                if (data[i] == (byte)'F' && BitConverter.ToUInt32(data.Slice(i + 4, 4)) == totalLength - i)
                {
                    return i;
                }
            }
            return 0;
        }

        private static bool IsSignature(ReadOnlySpan<byte> d, int i)
        {
            return (d[i] == (byte)'F' || d[i] == (byte)'C' || d[i] == (byte)'Z') && d[i + 1] == (byte)'W' && d[i + 2] == (byte)'S';
        }

        /// <summary>Marks when <see cref="FixFolder"/> last unpacked every SWF; older ones are not unpacked again.</summary>
        private const string CheckedMarker = ".swf-checked";

        /// <summary>
        /// Repairs every cached .swf under <paramref name="root"/> as <see cref="Repair"/> does (files cached before
        /// Tank.Web did it while downloading). A file with an extra header is always looked at; the others are
        /// unpacked once (files changed since the last run). Each file is rewritten through a temp file and a rename.
        /// Returns how many.
        /// </summary>
        public static int FixFolder(string root)
        {
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
            {
                return 0;
            }
            string marker = Path.Combine(root, CheckedMarker);
            DateTime checkedAt = File.Exists(marker) ? File.GetLastWriteTimeUtc(marker) : DateTime.MinValue;
            DateTime startedAt = DateTime.UtcNow;
            int fixedCount = 0;
            byte[] head = new byte[MaxPrefix + 16];
            foreach (string file in Directory.EnumerateFiles(root, "*.*", SearchOption.AllDirectories))
            {
                if (!MayNeedRepair(file))
                {
                    continue;
                }
                bool isSwf = file.EndsWith(".swf", StringComparison.OrdinalIgnoreCase);
                try
                {
                    int read;
                    long length;
                    using (FileStream f = File.OpenRead(file))
                    {
                        length = f.Length;
                        read = f.Read(head, 0, head.Length);
                    }
                    // Pictures: only a file with the upstream's marker. SWF files: also one with another header, and
                    // every file changed since the last run is unpacked once.
                    bool marked = HasMarker(head.AsSpan(0, read));
                    if (!marked && (!isSwf || (Find(head.AsSpan(0, read), length) == 0 && File.GetLastWriteTimeUtc(file) < checkedAt)))
                    {
                        continue;
                    }
                    byte[] repaired = Repair(File.ReadAllBytes(file), file, out string change);
                    if (repaired == null)
                    {
                        continue;
                    }
                    string temp = file + "." + Guid.NewGuid().ToString("N") + ".part";
                    File.WriteAllBytes(temp, repaired);
                    File.Move(temp, file, overwrite: true);
                    fixedCount++;
                    log.InfoFormat("Repaired {0}: {1}", Path.GetRelativePath(root, file), change);
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    log.WarnFormat("Cannot check {0}: {1}", file, e.Message);
                }
            }
            try
            {
                File.WriteAllText(marker, "Art files in this folder were checked up to this file's time.\n");
                File.SetLastWriteTimeUtc(marker, startedAt);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                log.WarnFormat("Cannot write {0}: {1}", marker, e.Message);
            }
            return fixedCount;
        }
    }
}
