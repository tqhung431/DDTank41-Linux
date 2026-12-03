using System;
using System.IO;
using System.Reflection;
using log4net;

namespace Tank.Web
{
    /// <summary>
    /// Some SWF files on the resource upstream start with a few extra bytes before the SWF itself: the art served for
    /// today's client, e.g. image/game/living/living135.swf = 00 03 5E 5F 5E, then "CWS". Today's client skips them;
    /// this 4.1 client cannot ("Error decompressing SWF: corrupt deflate stream"), so a mission waiting for that monster
    /// never finishes loading (stuck at 98%). These helpers find where the SWF really starts.
    /// </summary>
    public static class SwfHeader
    {
        private static readonly ILog log = LogManager.GetLogger(MethodBase.GetCurrentMethod().DeclaringType);

        /// <summary>Most bytes looked at before the SWF signature.</summary>
        private const int MaxPrefix = 64;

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

        /// <summary>
        /// Removes the extra header from every cached .swf under <paramref name="root"/> (files cached before Tank.Web
        /// did it while downloading). Each file is rewritten through a temp file and a rename. Returns how many.
        /// </summary>
        public static int FixFolder(string root)
        {
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
            {
                return 0;
            }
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
                    if (offset == 0)
                    {
                        continue;
                    }
                    byte[] all = File.ReadAllBytes(file);
                    string temp = file + "." + Guid.NewGuid().ToString("N") + ".part";
                    File.WriteAllBytes(temp, all.AsSpan(offset).ToArray());
                    File.Move(temp, file, overwrite: true);
                    fixedCount++;
                    log.InfoFormat("Removed a {0}-byte header before the SWF in {1}", offset, Path.GetRelativePath(root, file));
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                {
                    log.WarnFormat("Cannot check {0}: {1}", file, e.Message);
                }
            }
            return fixedCount;
        }
    }
}
