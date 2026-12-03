using System.Text;
using ARInterior.Core;
using NUnit.Framework;

namespace ARInterior.Tests
{
    public class DiagnosticsSummaryTests
    {
        [Test]
        public void RichText_GroupsRowsInFixedSectionOrder()
        {
            var summary = new DiagnosticsSummary();
            summary.Add(DiagnosticsSummary.Mesh, "Chunks", "12");
            summary.Add(DiagnosticsSummary.Tracking, "Tracking", "Normal", DiagnosticLevel.Good);
            summary.Add(DiagnosticsSummary.LiDAR, "LiDAR", "Available", DiagnosticLevel.Good);
            summary.Add(DiagnosticsSummary.Occlusion, "Occlusion", "Starting", DiagnosticLevel.Warning);
            summary.Add("Custom", "Key", "Value");
            var builder = new StringBuilder();
            summary.AppendRichText(builder);
            var text = builder.ToString();

            var order = new[] { "AR TRACKING", "LIDAR", "MESH", "OCCLUSION", "CUSTOM" };
            var last = -1;
            foreach (var header in order)
            {
                var index = text.IndexOf("<b>" + header + "</b>", System.StringComparison.Ordinal);
                Assert.Greater(index, last, $"{header} in order");
                last = index;
            }

            StringAssert.Contains("#34C759>Normal", text, "Good values are green");
            StringAssert.Contains("#FFB000>Starting", text, "Warnings use the accent colour");
            Assert.AreEqual(-1, text.IndexOf("SCENE", System.StringComparison.Ordinal), "Empty sections are omitted");
        }

        [Test]
        public void TryGet_FindsRowsAndClearEmpties()
        {
            var summary = new DiagnosticsSummary();
            summary.Add(DiagnosticsSummary.LiDAR, "Reconstruction", "Running", DiagnosticLevel.Good);
            Assert.IsTrue(summary.TryGet(DiagnosticsSummary.LiDAR, "Reconstruction", out var row));
            Assert.AreEqual("Running", row.Value);
            Assert.AreEqual(DiagnosticLevel.Good, row.Level);
            summary.Clear();
            Assert.AreEqual(0, summary.Rows.Count);
            Assert.IsFalse(summary.TryGet(DiagnosticsSummary.LiDAR, "Reconstruction", out _));
        }
    }
}
