// DMS_BAPL_Data\Helpers\ChassisSearchTiming.cs
// 28.12.2026 timing of the job card chassis search, step by step. The API returns it in the "Server-Timing"
// response header of GET api/JobCard/GetAllInspectedChassis (browser F12 > Network > request > Timing / Headers),
// so a slow search shows which step takes the time.
using System.Diagnostics;
using System.Text;

namespace DMS_BAPL_Data.Helpers
{
    public static class ChassisSearchTiming
    {
        private sealed class State { public Stopwatch Watch = Stopwatch.StartNew(); public long Last; public StringBuilder Parts = new(); }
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
