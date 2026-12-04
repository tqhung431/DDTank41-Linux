using System;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using log4net;

namespace Tank.Web
{
    /// <summary>
    /// Some SWF files on the resource upstream start with a few extra bytes before the SWF itself: the art served for
    /// today's client, e.g. image/game/living/living135.swf = 00 03 5E 5F 5E, then "CWS". Today's client skips them;
    /// this 4.1 client cannot ("Error decompressing SWF: corrupt deflate stream"), so a mission waiting for that monster
    /// never finishes loading (stuck at 98%). These helpers find where the SWF really starts.
    ///
    /// Behind that header, the upstream also flips every bit of one byte of the compressed data in some files
    /// (living135.swf: byte 16 of the SWF, 0x16 served as 0xE9), so it does not unpack ("invalid code lengths set").
    /// <see cref="Repair"/> finds that byte: the one whose flip makes the data unpack completely, to the length in the
    /// SWF header and with a matching zlib checksum, which a wrong guess practically never does.
    /// </summary>
    public static class SwfHeader
    {
        private static readonly ILog log = LogManager.GetLogger(MethodBase.GetCurrentMethod().DeclaringType);

        /// <summary>Most bytes looked at before the SWF signature.</summary>
        private const int MaxPrefix = 64;

        /// <summary>How many bytes from the start of the compressed data may be the flipped one.</summary>
        private const int MaxFlipped = 64;

        /// <summary>
        /// The SWF in <paramref name="data"/> as the client can read it: without an extra header, and with a flipped
        /// byte of its compressed data put back. Null when nothing needs changing (or nothing helps).
        /// <paramref name="change"/> says what was done, for the log.
        /// </summary>
        public static byte[] Repair(byte[] data, out string change)
        {
            change = null;
            int offset = Find(data, data.Length);
            if (data.Length - offset < 10 || data[offset] != (byte)'C' || Unpacks(data, offset))
            {
                if (offset == 0)
                {
                    return null;
                }
                change = string.Format("removed a {0}-byte header", offset);
                return data.AsSpan(offset).ToArray();
            }
            byte[] swf = data.AsSpan(offset).ToArray();
            int last = Math.Min(swf.Length - 1, 8 + MaxFlipped);
            for (int i = 8; i <= last; i++)
            {
                swf[i] ^= 0xFF;
                if (Unpacks(swf, 0))
                {
                    change = (offset > 0 ? string.Format("removed a {0}-byte header, ", offset) : "")
                        + string.Format("flipped back byte {0} of the SWF", i);
                    return swf;
                }
                swf[i] ^= 0xFF;
            }
            if (offset == 0)
            {
                return null;
            }
            change = string.Format("removed a {0}-byte header (its data still does not unpack)", offset);
            return data.AsSpan(offset).ToArray();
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

        /// <summary>Marks when <see cref="FixFolder"/> last unpacked every file; older files are not unpacked again.</summary>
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
                if (!file.EndsWith(".swf", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                try
                {
                    int read;
                    long length;
                    using (FileStream f = File.OpenRead(file))
                    {
                        length = f.Length;
                        read = f.Read(head, 0, head.Length);
                    }
                    int offset = Find(head.AsSpan(0, read), length);
                    if (offset == 0 && File.GetLastWriteTimeUtc(file) < checkedAt)
                    {
                        continue;
                    }
                    byte[] repaired = Repair(File.ReadAllBytes(file), out string change);
                    if (repaired == null)
                    {
                        continue;
                    }
                    string temp = file + "." + Guid.NewGuid().ToString("N") + ".part";
                    File.WriteAllBytes(temp, repaired);
                    File.Move(temp, file, overwrite: true);
                    fixedCount++;
                    log.InfoFormat("Repaired the SWF {0}: {1}", Path.GetRelativePath(root, file), change);
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    log.WarnFormat("Cannot check {0}: {1}", file, e.Message);
                }
            }
            try
            {
                File.WriteAllText(marker, "SWF files in this folder were checked up to this file's time.\n");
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
