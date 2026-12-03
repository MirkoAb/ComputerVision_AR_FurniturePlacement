using System.Collections.Generic;
using System.Text;

namespace ARInterior.Core
{
    public enum DiagnosticLevel
    {
        Neutral = 0,
        Good = 1,
        Warning = 2,
        Error = 3
    }

    /// <summary>One key/value line of the diagnostics overview.</summary>
    public readonly struct DiagnosticRow
    {
        public DiagnosticRow(string section, string key, string value, DiagnosticLevel level)
        {
            Section = section;
            Key = key;
            Value = value ?? string.Empty;
            Level = level;
        }

        public string Section { get; }
        public string Key { get; }
        public string Value { get; }
        public DiagnosticLevel Level { get; }
    }

    /// <summary>
    /// Short, grouped diagnostics overview (AR Tracking · LiDAR · Mesh · Occlusion · Scene) shown at the top of the
    /// diagnostics panel. Providers add a few rows each; the full technical text stays in the expandable details.
    /// </summary>
    public sealed class DiagnosticsSummary
    {
        public const string Tracking = "AR Tracking";
        public const string LiDAR = "LiDAR";
        public const string Mesh = "Mesh";
        public const string Occlusion = "Occlusion";
        public const string Scene = "Scene";

        static readonly string[] SectionOrder = { Tracking, LiDAR, Mesh, Occlusion, Scene };

        readonly List<DiagnosticRow> m_Rows = new List<DiagnosticRow>();

        public IReadOnlyList<DiagnosticRow> Rows => m_Rows;

        public void Clear() => m_Rows.Clear();

        public void Add(string section, string key, string value, DiagnosticLevel level = DiagnosticLevel.Neutral) =>
            m_Rows.Add(new DiagnosticRow(section, key, value, level));

        public bool TryGet(string section, string key, out DiagnosticRow row)
        {
            foreach (var candidate in m_Rows)
            {
                if (candidate.Section == section && candidate.Key == key)
                {
                    row = candidate;
                    return true;
                }
            }

            row = default;
            return false;
        }

        /// <summary>TextMeshPro rich text: grey section headers, keys left, values aligned at <paramref name="valueColumn"/>.</summary>
        public void AppendRichText(StringBuilder builder, string valueColumn = "46%")
        {
            var sections = new List<string>(SectionOrder);
            foreach (var row in m_Rows)
            {
                if (!sections.Contains(row.Section))
                    sections.Add(row.Section);
            }

            var first = true;
            foreach (var section in sections)
                AppendSection(builder, section, valueColumn, ref first);
        }

        void AppendSection(StringBuilder builder, string section, string valueColumn, ref bool first)
        {
            var started = false;
            foreach (var row in m_Rows)
            {
                if (row.Section != section)
                    continue;
                if (!started)
                {
                    builder.Append(first ? string.Empty : "\n")
                        .Append("<size=78%><color=#8E8E93><b>").Append(section.ToUpperInvariant()).Append("</b></color></size>\n");
                    started = true;
                    first = false;
                }

                builder.Append("<color=#C7C7CC>").Append(row.Key).Append("</color><pos=").Append(valueColumn).Append('>')
                    .Append("<color=").Append(ColorOf(row.Level)).Append('>').Append(row.Value).Append("</color>\n");
            }
        }

        static string ColorOf(DiagnosticLevel level)
        {
            switch (level)
            {
                case DiagnosticLevel.Good: return "#34C759";
                case DiagnosticLevel.Warning: return "#FFB000";
                case DiagnosticLevel.Error: return "#FF453A";
                default: return "#FFFFFF";
            }
        }
    }
}
