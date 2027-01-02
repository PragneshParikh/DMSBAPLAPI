// DMS_BAPL_Data\Helpers\ChassisSearchTiming.cs
// 28.12.2026 timing of the job card chassis search, step by step. The API returns it in the "Server-Timing"
// response header of GET api/JobCard/GetAllInspectedChassis (browser F12 > Network > request > Timing / Headers),
// so a slow search shows which step takes the time.
using System.Diagnostics;
using System.Text;
using System.Linq;

namespace DMS_BAPL_Data.Helpers
{
    public static class ChassisSearchTiming
    {
        private sealed class State { public Stopwatch Watch = Stopwatch.StartNew(); public long Last; public StringBuilder Parts = new(); public List<string> Errors = new(); }
        private static readonly AsyncLocal<State?> Current = new();

        public static void Start() => Current.Value = new State();

        /// <summary>time since the previous mark, under this name</summary>
        public static void Mark(string name)
        {
            var s = Current.Value;
            if (s == null) return;
            var now = s.Watch.ElapsedMilliseconds;
            if (s.Parts.Length > 0) s.Parts.Append(", ");
            s.Parts.Append(name).Append(";dur=").Append(now - s.Last);
            s.Last = now;
        }

        /// <summary>02.01.2027 a step of the search failed: console + X-Search-Error header (F12 > Network > Headers)</summary>
        public static void Error(string step, Exception ex)
        {
            var msg = $"{step}: {ex.Message}{(ex.InnerException != null ? " | " + ex.InnerException.Message : "")}";
            Console.WriteLine("Chassis search FAILED - " + msg);
            Current.Value?.Errors.Add(msg);
        }

        public static string? ErrorHeader()
        {
            var e = Current.Value?.Errors;
            if (e == null || e.Count == 0) return null;
            // header values must be plain ASCII on one line
            var v = string.Join(" || ", e).Replace("\r", " ").Replace("\n", " ");
            v = new string(v.Select(c => c < 32 || c > 126 ? ' ' : c).ToArray());
            return v.Length > 900 ? v[..900] : v;
        }

        /// <summary>Server-Timing header value (null when not started)</summary>
        public static string? Header()
        {
            var s = Current.Value;
            if (s == null) return null;
            var total = s.Watch.ElapsedMilliseconds;
            return (s.Parts.Length > 0 ? s.Parts + ", " : "") + "total;dur=" + total;
        }
    }
}
