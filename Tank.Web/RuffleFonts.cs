using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using log4net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using SkiaSharp;

namespace Tank.Web
{
    /// <summary>
    /// Font files for Ruffle, so it draws the game's device-font text (most of the UI: Arial, Times New Roman...)
    /// as shapes from a real font. Without them, the page uses Ruffle's "canvas" device font renderer, which
    /// draws text into small bitmaps at the game's own size (1000x600): blurry when the game is scaled up, e.g.
    /// in fullscreen, and slow (every text change is read back from the GPU). Ruffle's built-in fallback font is
    /// not an option either: it has no Vietnamese stacked diacritics (ắ, ầ, ậ...).
    /// The Liberation fonts (SIL Open Font License) are metric-compatible with Arial, Times New Roman and Courier
    /// New. Only version 2 has the Vietnamese letters, so a folder is used only if its Sans font contains them.
    /// </summary>
    public static class RuffleFonts
    {
        private static readonly ILog log = LogManager.GetLogger(MethodBase.GetCurrentMethod().DeclaringType);

        /// <summary>Folders searched when Web.FontRoot is not set: Debian's fonts-liberation2, then Ubuntu's fonts-liberation (2.x).</summary>
        private static readonly string[] DefaultRoots =
        {
            "/usr/share/fonts/truetype/liberation2",
            "/usr/share/fonts/truetype/liberation",
        };

        private static readonly string[] Files =
        {
            "LiberationSans-Regular.ttf", "LiberationSans-Bold.ttf", "LiberationSans-Italic.ttf", "LiberationSans-BoldItalic.ttf",
            "LiberationSerif-Regular.ttf", "LiberationSerif-Bold.ttf",
            "LiberationMono-Regular.ttf",
        };

        private const string VietnameseSample = "ắầậệồợữỹĐđ";

        /// <summary>Folder holding usable fonts, or null (the game page then keeps the canvas renderer).</summary>
        public static string Root { get; private set; }

        /// <summary>File names available in <see cref="Root"/>.</summary>
        public static IReadOnlyList<string> Available { get; private set; } = Array.Empty<string>();

        public static void Setup(string configuredRoot)
        {
            IEnumerable<string> roots = string.IsNullOrEmpty(configuredRoot) ? DefaultRoots : new[] { configuredRoot };
            foreach (string root in roots)
            {
                string sans = Path.Combine(root, "LiberationSans-Regular.ttf");
                if (!File.Exists(sans))
                {
                    continue;
                }
                if (!HasVietnamese(sans))
                {
                    log.InfoFormat("Fonts in {0} have no Vietnamese letters (Liberation 1.x?): not used", root);
                    continue;
                }
                Root = root;
                Available = Files.Where(f => File.Exists(Path.Combine(root, f))).ToArray();
                log.InfoFormat("Ruffle draws device-font text with {0} font file(s) from {1}", Available.Count, root);
                return;
            }
            log.Info("No Liberation 2 fonts found (install fonts-liberation2, or set Web.FontRoot): Ruffle draws text with the canvas renderer");
        }

        private static bool HasVietnamese(string path)
        {
            try
            {
                using SKTypeface typeface = SKTypeface.FromFile(path);
                return typeface != null && typeface.ContainsGlyphs(VietnameseSample);
            }
            catch (Exception ex)
            {
                log.WarnFormat("Cannot read {0}: {1}", path, ex.Message);
                return false;
            }
        }

        /// <summary>Serves the fonts at /fonts/{file}; only the known file names, cached by the browser for a week.</summary>
        public static void Map(WebApplication app)
        {
            app.MapGet("/fonts/{file}", (HttpContext context, string file) =>
            {
                if (Root == null || !Available.Contains(file, StringComparer.Ordinal))
                {
                    return Results.NotFound();
                }
                context.Response.Headers.CacheControl = "public, max-age=604800";
                return Results.File(Path.Combine(Root, file), "font/ttf");
            });
        }

        /// <summary>
        /// The Ruffle config entries for the fonts ("fontSources" and "defaultFonts"), or the canvas renderer when no
        /// usable font was found. Ruffle uses the default fonts for every device font the game asks for by name.
        /// </summary>
        public static string RuffleConfig()
        {
            if (Root == null || !Available.Contains("LiberationSans-Regular.ttf"))
            {
                return "deviceFontRenderer: \"canvas\"";
            }
            string sources = string.Join(",", Available.Select(f => "\"/fonts/" + f + "\""));
            List<string> defaults = new List<string> { "sans: [\"Liberation Sans\"]" };
            if (Available.Any(f => f.StartsWith("LiberationSerif", StringComparison.Ordinal)))
            {
                defaults.Add("serif: [\"Liberation Serif\"]");
            }
            if (Available.Any(f => f.StartsWith("LiberationMono", StringComparison.Ordinal)))
            {
                defaults.Add("typewriter: [\"Liberation Mono\"]");
            }
            return "fontSources: [" + sources + "], defaultFonts: { " + string.Join(", ", defaults) + " }";
        }
    }
}
