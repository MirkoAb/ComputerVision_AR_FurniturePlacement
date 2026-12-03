using ARInterior.Core;

namespace ARInterior.Demo
{
    /// <summary>Status for the virtual demo room: always ready, no camera or AR services involved.</summary>
    public sealed class DemoStatusProvider : ExperienceStatusProvider
    {
        public override bool IsDemo => true;

        public override void AppendDiagnostics(System.Text.StringBuilder builder)
        {
            builder.Append("Demo mode: virtual room, no AR session.\n");
            builder.Append("Tracking, anchors, depth and occlusion apply to the AR scene only.\n");
        }

        public override void AppendSummary(DiagnosticsSummary summary)
        {
            summary.Add(DiagnosticsSummary.Tracking, "Mode", "Demo room (no AR)");
            summary.Add(DiagnosticsSummary.Occlusion, "Occlusion", "AR scene only");
        }

        void OnEnable()
        {
            Publish(new ExperienceStatus(ExperienceState.Demo, "Demo mode · virtual room",
                "No camera needed — the virtual floor acts as the detected surface", 1));
        }
    }
}
