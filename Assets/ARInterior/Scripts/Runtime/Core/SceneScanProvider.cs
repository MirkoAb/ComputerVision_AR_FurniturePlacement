using System;
using System.Text;
using UnityEngine;

namespace ARInterior.Core
{
    /// <summary>
    /// Room-scan lifecycle shown by the HUD (start screen, status indicator, finish/resume button). The AR scene uses
    /// the LiDAR scene-reconstruction scanner; the demo scene has no scanner.
    /// </summary>
    public abstract class SceneScanProvider : MonoBehaviour
    {
        /// <summary>Raised when the phase or the device capability changes.</summary>
        public event Action ScanStateChanged;

        public abstract ScanPhase Phase { get; }
        public abstract ScanCapability Capability { get; }

        public abstract void BeginScan();
        public abstract bool FinishScan();
        public abstract bool ResumeScan();

        /// <summary>Developer preview of the hidden scan geometry (diagnostics only). False when unsupported.</summary>
        public virtual bool TryToggleGeometryPreview(out bool visible)
        {
            visible = false;
            return false;
        }

        public virtual void AppendDiagnostics(StringBuilder builder) =>
            builder.Append("Scan: ").Append(Phase.ToString()).Append(" · ").Append(Capability.ToString()).Append('\n');

        protected void RaiseScanStateChanged() => ScanStateChanged?.Invoke();
    }
}
