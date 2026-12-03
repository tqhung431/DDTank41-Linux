using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Primitives;

namespace Tank.Web
{
    /// <summary>
    /// The site was served by IIS, where paths are case-insensitive, and the client requests
    /// files with different casing than on disk (e.g. TemplateAllList.xml vs templatealllist.xml).
    /// Falls back to a case-insensitive lookup, segment by segment, when the exact path is missing.
    /// Paths containing bin/obj/... are never served.
    /// </summary>
    public sealed class CaseInsensitiveFileProvider : IFileProvider
    {
        private static readonly string[] BlockedSegments = { "bin", "obj", "properties", "packages", ".vs", "app_data", "service references" };

        private readonly string root;

        private readonly PhysicalFileProvider inner;

        public CaseInsensitiveFileProvider(string root)
        {
            this.root = Path.GetFullPath(root);
            inner = new PhysicalFileProvider(this.root);
        }

        public IFileInfo GetFileInfo(string subpath)
        {
            if (IsBlocked(subpath))
            {
                return new NotFoundFileInfo(subpath);
            }
            IFileInfo info = inner.GetFileInfo(subpath);
            if (info.Exists)
            {
                return info;
            }
            string resolved = Resolve(subpath);
            return resolved == null ? info : inner.GetFileInfo(resolved);
        }

        public IDirectoryContents GetDirectoryContents(string subpath) => NotFoundDirectoryContents.Singleton;

        public IChangeToken Watch(string filter) => inner.Watch(filter);

        private static bool IsBlocked(string subpath)
        {
            return subpath.Split('/', StringSplitOptions.RemoveEmptyEntries)
                .Any(segment => BlockedSegments.Contains(segment, StringComparer.OrdinalIgnoreCase));
        }

        /// <summary>
        /// Returns the on-disk relative path matching <paramref name="subpath"/> ignoring case, or null. Folders can exist
        /// in several spellings (image/bomb/blastOut/ cached from the client's requests, image/bomb/blastout/ from
        /// deploy/prefetch-resources.py), each holding different files: every matching folder is tried, the exact
        /// spelling first. Taking only the first one hid the files of the other folder (match loading stuck below 100%).
        /// </summary>
        private string Resolve(string subpath)
        {
            string[] segments = subpath.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (segments.Length == 0 || segments.Any(segment => segment == "." || segment == ".."))
            {
                return null;
            }
            string found = ResolveFrom(root, segments, 0);
            return found == null ? null : Path.GetRelativePath(root, found).Replace(Path.DirectorySeparatorChar, '/');
        }

        private static string ResolveFrom(string directory, string[] segments, int index)
        {
            bool last = index == segments.Length - 1;
            List<string> matches;
            try
            {
                matches = (last ? Directory.EnumerateFiles(directory) : Directory.EnumerateDirectories(directory))
                    .Where(p => string.Equals(Path.GetFileName(p), segments[index], StringComparison.OrdinalIgnoreCase))
                    .OrderBy(p => Path.GetFileName(p) == segments[index] ? 0 : 1)
                    .ToList();
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                return null;
            }
            foreach (string match in matches)
            {
                string found = last ? match : ResolveFrom(match, segments, index + 1);
                if (found != null)
                {
                    return found;
                }
            }
            return null;
        }
    }
}
