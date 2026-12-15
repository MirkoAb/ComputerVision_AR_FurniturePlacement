using System;
using System.Collections.Generic;
using ARInterior.Core;
using NUnit.Framework;

namespace ARInterior.Tests
{
    /// <summary>Timing and bookkeeping of the M0/M1 placement experiment.</summary>
    public class PlacementTrialTests
    {
        [TearDown]
        public void ResetSettings() => PlacementExperiment.Reset();

        [Test]
        public void Placement_WithinTimeout_IsCountedWithItsTime()
        {
            var recorder = new PlacementTrialRecorder(10f);
            var trials = new List<PlacementTrial>();
            recorder.Completed += trials.Add;
            recorder.Begin(PlacementMethod.PlanesOnly, 2, "Sofa", 100f);
            recorder.RecordNoSurface();
            recorder.Placed(103.5f, "plane", 1.2f);

            Assert.AreEqual(1, trials.Count);
            Assert.AreEqual(PlacementTrialOutcome.Placed, trials[0].Outcome);
            Assert.AreEqual(3.5f, trials[0].Seconds, 1e-4f);
            Assert.AreEqual(1, trials[0].NoSurfaceTaps);
            recorder.GetStats(PlacementMethod.PlanesOnly, out var n, out var ok, out var mean);
            Assert.AreEqual((1, 1), (n, ok));
            Assert.AreEqual(3.5f, mean, 1e-4f);
        }

        [Test]
        public void NoPlacement_TimesOut_AndCountsAsFailure()
        {
            var recorder = new PlacementTrialRecorder(10f);
            PlacementTrial? last = null;
            recorder.Completed += t => last = t;
            recorder.Begin(PlacementMethod.PlanesAndLiDAR, 1, "Chair", 0f);
            recorder.Tick(9.9f);
            Assert.IsTrue(recorder.IsActive);
            recorder.Tick(10f);
            Assert.IsFalse(recorder.IsActive);
            Assert.AreEqual(PlacementTrialOutcome.Timeout, last.Value.Outcome);
            recorder.Placed(12f, "plane", 1f); // late placement belongs to no trial
            recorder.GetStats(PlacementMethod.PlanesAndLiDAR, out var n, out var ok, out _);
            Assert.AreEqual((1, 0), (n, ok));
        }

        [Test]
        public void CancelledTrials_AreLoggedButNotCounted()
        {
            var recorder = new PlacementTrialRecorder();
            var trials = new List<PlacementTrial>();
            recorder.Completed += trials.Add;
            recorder.Begin(PlacementMethod.PlanesOnly, 1, "Lamp", 0f);
            recorder.Begin(PlacementMethod.PlanesOnly, 1, "Sofa", 2f); // picking another model cancels the first
            recorder.Placed(3f, "plane", 1f);

            Assert.AreEqual(PlacementTrialOutcome.Cancelled, trials[0].Outcome);
            Assert.AreEqual(PlacementTrialOutcome.Placed, trials[1].Outcome);
            Assert.AreEqual(2, trials[1].Index);
            recorder.GetStats(PlacementMethod.PlanesOnly, out var n, out var ok, out _);
            Assert.AreEqual((1, 1), (n, ok));
        }

        [Test]
        public void Csv_UsesInvariantNumbersAndMethodCodes()
        {
            var trial = new PlacementTrial(7, PlacementMethod.PlanesAndLiDAR, 3, "Modern Chair",
                PlacementTrialOutcome.Placed, 1.234f, "lidar_mesh", 0.876f, 2);
            var line = trial.ToCsv(new DateTime(2026, 12, 15, 10, 0, 0, DateTimeKind.Utc));
            Assert.AreEqual("7,2026-12-15T10:00:00Z,M1,3,Modern Chair,placed,1.23,lidar_mesh,0.88,2", line);
            Assert.AreEqual(10, PlacementTrial.CsvHeader.Split(',').Length);
        }

        [Test]
        public void Settings_SwitchMethodAndCycleRooms()
        {
            Assert.IsTrue(PlacementExperiment.LiDARFallbackEnabled);
            PlacementExperiment.Method = PlacementMethod.PlanesOnly;
            Assert.IsFalse(PlacementExperiment.LiDARFallbackEnabled);
            Assert.AreEqual(2, PlacementExperiment.NextRoom(1));
            Assert.AreEqual(1, PlacementExperiment.NextRoom(PlacementExperiment.RoomCount));
        }
    }
}
