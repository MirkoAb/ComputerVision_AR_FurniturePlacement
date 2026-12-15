using System;
using System.Globalization;

namespace ARInterior.Core
{
    /// <summary>Placement method compared in the Computer Vision experiment.</summary>
    public enum PlacementMethod
    {
        /// <summary>M0, baseline: ARKit plane raycast only (plain AR Foundation placement).</summary>
        PlanesOnly = 0,
        /// <summary>M1, ours: ARKit planes first, then the hidden LiDAR scene mesh where no plane exists.</summary>
        PlanesAndLiDAR = 1
    }

    public enum PlacementTrialOutcome { Placed, Timeout, Cancelled }

    /// <summary>Experiment settings shared by the HUD (which changes them) and the AR surface provider (which reads them).</summary>
    public static class PlacementExperiment
    {
        public const int RoomCount = 3;

        public static PlacementMethod Method { get; set; } = PlacementMethod.PlanesAndLiDAR;
        public static int Room { get; set; } = 1;

        public static bool LiDARFallbackEnabled => Method == PlacementMethod.PlanesAndLiDAR;

        public static string Code(PlacementMethod method) => method == PlacementMethod.PlanesOnly ? "M0" : "M1";

        public static string Describe(PlacementMethod method) =>
            method == PlacementMethod.PlanesOnly ? "M0 · planes only (baseline)" : "M1 · planes + LiDAR mesh";

        public static int NextRoom(int room) => room >= RoomCount || room < 1 ? 1 : room + 1;

        public static void Reset()
        {
            Method = PlacementMethod.PlanesAndLiDAR;
            Room = 1;
        }
    }

    /// <summary>One placement attempt: from picking a model in the catalogue to its placement, timeout or cancel.</summary>
    public readonly struct PlacementTrial
    {
        public PlacementTrial(int index, PlacementMethod method, int room, string model, PlacementTrialOutcome outcome,
            float seconds, string surface, float distance, int noSurfaceTaps)
        {
            Index = index;
            Method = method;
            Room = room;
            Model = model;
            Outcome = outcome;
            Seconds = seconds;
            Surface = surface;
            Distance = distance;
            NoSurfaceTaps = noSurfaceTaps;
        }

        public int Index { get; }
        public PlacementMethod Method { get; }
        public int Room { get; }
        public string Model { get; }
        public PlacementTrialOutcome Outcome { get; }
        public float Seconds { get; }
        /// <summary>"plane", "lidar_mesh", another surface kind, or "none".</summary>
        public string Surface { get; }
        public float Distance { get; }
        public int NoSurfaceTaps { get; }

        public const string CsvHeader = "index,utc,method,room,model,outcome,seconds,surface,distance_m,no_surface_taps";

        public string ToCsv(DateTime utc)
        {
            var c = CultureInfo.InvariantCulture;
            return string.Join(",",
                Index.ToString(c),
                utc.ToString("yyyy-MM-ddTHH:mm:ssZ", c),
                PlacementExperiment.Code(Method),
                Room.ToString(c),
                Escape(Model),
                Outcome.ToString().ToLowerInvariant(),
                Seconds.ToString("0.00", c),
                Escape(Surface),
                Distance.ToString("0.00", c),
                NoSurfaceTaps.ToString(c));
        }

        static string Escape(string value)
        {
            if (string.IsNullOrEmpty(value))
                return string.Empty;
            return value.IndexOfAny(new[] { ',', '"' }) < 0 ? value : "\"" + value.Replace("\"", "\"\"") + "\"";
        }
    }

    /// <summary>
    /// Times placement trials. A trial starts when a model is picked, succeeds when it is placed within the timeout,
    /// times out otherwise, and is cancelled when the model is put away or the method changes (cancelled trials are
    /// logged but not counted). Pure logic: the caller passes the clock.
    /// </summary>
    public sealed class PlacementTrialRecorder
    {
        public const float DefaultTimeout = 10f;

        readonly float m_Timeout;
        readonly int[] m_Count = new int[2];
        readonly int[] m_Placed = new int[2];
        readonly float[] m_PlacedSeconds = new float[2];

        bool m_Active;
        float m_Start;
        PlacementMethod m_Method;
        int m_Room;
        string m_Model;
        int m_NoSurfaceTaps;
        int m_Index;

        public PlacementTrialRecorder(float timeout = DefaultTimeout)
        {
            m_Timeout = timeout > 0f ? timeout : DefaultTimeout;
        }

        public event Action<PlacementTrial> Completed;

        public bool IsActive => m_Active;
        public float Timeout => m_Timeout;

        public void Begin(PlacementMethod method, int room, string model, float now)
        {
            if (m_Active)
                Cancel(now);
            m_Active = true;
            m_Start = now;
            m_Method = method;
            m_Room = room;
            m_Model = model;
            m_NoSurfaceTaps = 0;
        }

        public void RecordNoSurface()
        {
            if (m_Active)
                m_NoSurfaceTaps++;
        }

        public void Placed(float now, string surface, float distance)
        {
            if (!m_Active)
                return;
            var seconds = Math.Max(0f, now - m_Start);
            if (seconds > m_Timeout)
            {
                Finish(PlacementTrialOutcome.Timeout, m_Timeout, "none", 0f);
                return;
            }
            Finish(PlacementTrialOutcome.Placed, seconds, surface, distance);
        }

        public void Cancel(float now)
        {
            if (m_Active)
                Finish(PlacementTrialOutcome.Cancelled, Math.Max(0f, now - m_Start), "none", 0f);
        }

        public void Tick(float now)
        {
            if (m_Active && now - m_Start >= m_Timeout)
                Finish(PlacementTrialOutcome.Timeout, m_Timeout, "none", 0f);
        }

        /// <summary>Counted trials (placed + timeout), placed ones and their mean time for one method.</summary>
        public void GetStats(PlacementMethod method, out int trials, out int placed, out float meanSeconds)
        {
            var i = (int)method;
            trials = m_Count[i];
            placed = m_Placed[i];
            meanSeconds = placed > 0 ? m_PlacedSeconds[i] / placed : 0f;
        }

        void Finish(PlacementTrialOutcome outcome, float seconds, string surface, float distance)
        {
            m_Active = false;
            var i = (int)m_Method;
            if (outcome != PlacementTrialOutcome.Cancelled)
                m_Count[i]++;
            if (outcome == PlacementTrialOutcome.Placed)
            {
                m_Placed[i]++;
                m_PlacedSeconds[i] += seconds;
            }
            var trial = new PlacementTrial(++m_Index, m_Method, m_Room, m_Model, outcome, seconds, surface, distance,
                m_NoSurfaceTaps);
            Completed?.Invoke(trial);
        }
    }
}
