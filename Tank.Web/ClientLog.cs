using System;
using System.Collections.Concurrent;
using System.Reflection;
using System.Text;
using log4net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace Tank.Web
{
    /// <summary>
    /// POST /Request/ClientLog.ashx (room, msg): the game client (roomLoading.view.RoomLoadingView) reports what was
    /// still missing when match loading timed out, and it goes to the log as
    /// "Match loading timed out ... still waiting for: ...". Small, single-line and rate-limited per address, so the
    /// log can't be flooded or given fake lines.
    /// </summary>
    public static class ClientLog
    {
        private static readonly ILog log = LogManager.GetLogger(MethodBase.GetCurrentMethod().DeclaringType);

        private const int MaxBody = 16 * 1024;
        private const int PerMinute = 6;

        private static readonly ConcurrentDictionary<string, (DateTime Start, int Count)> recent = new ConcurrentDictionary<string, (DateTime, int)>();

        public static void Map(WebApplication app)
        {
            app.MapPost("/Request/ClientLog.ashx", async (HttpContext context) =>
            {
                if (context.Request.ContentLength > MaxBody)
                {
                    return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
                }
                string ip = context.Connection.RemoteIpAddress?.ToString() ?? "?";
                if (!Allow(ip) || !context.Request.HasFormContentType)
                {
                    return Results.StatusCode(StatusCodes.Status204NoContent);
                }
                IFormCollection form = await context.Request.ReadFormAsync();
                log.WarnFormat("Match loading timed out (from {0}, room type/map {1}), still waiting for: {2}",
                    ip, OneLine(form["room"], 40), OneLine(form["msg"], 3000));
                return Results.StatusCode(StatusCodes.Status204NoContent);
            });
        }

        private static bool Allow(string ip)
        {
            DateTime now = DateTime.UtcNow;
            (DateTime Start, int Count) entry = recent.AddOrUpdate(ip, _ => (now, 1),
                (_, old) => now - old.Start > TimeSpan.FromMinutes(1) ? (now, 1) : (old.Start, old.Count + 1));
            if (recent.Count > 10000)
            {
                recent.Clear();
            }
            return entry.Count <= PerMinute;
        }

        /// <summary>Printable text on one line ("|" between the client's lines), at most <paramref name="max"/> characters.</summary>
        private static string OneLine(string text, int max)
        {
            StringBuilder sb = new StringBuilder();
            foreach (char c in text ?? "")
            {
                if (sb.Length >= max)
                {
                    sb.Append('…');
                    break;
                }
                if (c == '\n')
                {
                    sb.Append(" | ");
                }
                else if (!char.IsControl(c))
                {
                    sb.Append(c);
                }
            }
            return sb.ToString().Trim(' ', '|');
        }
    }
}
