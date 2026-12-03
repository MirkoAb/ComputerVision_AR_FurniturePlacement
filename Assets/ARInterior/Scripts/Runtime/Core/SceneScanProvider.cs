using System;
using System.Text;
using UnityEngine;

namespace ARInterior.Core
{
    /// <summary>
    /// Continuous room scan, reported to the HUD (status capsule, diagnostics). Scanning starts with the AR session
    /// and has no user commands. The AR scene uses the LiDAR scene-reconstruction scanner; the demo scene has none.
    /// </summary>
    public abstract class SceneScanProvider : MonoBehaviour
    {
        /// <summary>Raised when the phase or the device capability changes.</summary>
        public event Action ScanStateChanged;

        public abstract ScanPhase Phase { get; }
        public abstract ScanCapability Capability { get; }

        /// <summary>Developer preview of the hidden scan geometry (diagnostics only). False when unsupported.</summary>
        public virtual bool TryToggleGeometryPreview(out bool visible)
        {
            visible = false;
            return false;
        }

        /// <summary>Adds the short LiDAR / Mesh overview rows for the diagnostics panel.</summary>
        public virtual void AppendSummary(DiagnosticsSummary summary) =>
            summary.Add(DiagnosticsSummary.LiDAR, "Scan", Phase.ToString());

        public virtual void AppendDiagnostics(StringBuilder builder) =>
            builder.Append("Scan: ").Append(Phase.ToString()).Append(" · ").Append(Capability.ToString()).Append('\n');

        protected void RaiseScanStateChanged() => ScanStateChanged?.Invoke();
    }
}
