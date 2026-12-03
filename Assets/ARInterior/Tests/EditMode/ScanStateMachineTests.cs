using ARInterior.Core;
using NUnit.Framework;
using UnityEngine;

namespace ARInterior.Tests
{
    public class ScanStateMachineTests
    {
        static ScanInputs Tracking(float now, float lastChange = 0f) => new ScanInputs(ScanTracking.Tracking, now, lastChange);
        static ScanInputs Lost(float now, float lastChange = 0f) => new ScanInputs(ScanTracking.Lost, now, lastChange);

        [Test]
        public void BeforeStart_IsIdle_EvenWhileTracking()
        {
            var machine = new ScanStateMachine();
            machine.Update(Tracking(1f));
            Assert.AreEqual(ScanPhase.Idle, machine.Phase);
            Assert.IsFalse(machine.HasStarted);
            machine.Update(Lost(2f));
            Assert.AreEqual(ScanPhase.Idle, machine.Phase, "Tracking loss before the scan starts is not reported");
        }

        [Test]
        public void UnsupportedDevice_IsUnavailable_AndCannotFinish()
        {
            var machine = new ScanStateMachine();
            machine.Begin();
            Assert.IsTrue(machine.Update(new ScanInputs(ScanTracking.Unavailable, 0f, 0f)));
            Assert.AreEqual(ScanPhase.Unavailable, machine.Phase);
            Assert.IsFalse(machine.RequestFinish(1f));
        }

        [Test]
        public void Begin_WaitsForTracking_ThenScans()
        {
            var machine = new ScanStateMachine();
            machine.Begin();
            machine.Update(new ScanInputs(ScanTracking.Starting, 0f, 0f));
            Assert.AreEqual(ScanPhase.Initializing, machine.Phase);
            machine.Update(Lost(0.5f));
            Assert.AreEqual(ScanPhase.Initializing, machine.Phase, "Relocalizing during start-up is still initializing");
            Assert.IsFalse(machine.RequestFinish(0.6f), "Cannot finish before scanning started");
            Assert.IsTrue(machine.Update(Tracking(1f)));
            Assert.AreEqual(ScanPhase.Scanning, machine.Phase);
        }

        [Test]
        public void Finish_ProcessesUntilGeometryIsQuiet()
        {
            var machine = new ScanStateMachine(quietTime: 0.5f, maxProcessingTime: 4f);
            machine.Begin();
            machine.Update(Tracking(0f));
            Assert.IsTrue(machine.RequestFinish(10f));
            machine.Update(Tracking(10.2f, lastChange: 10.1f));
            Assert.AreEqual(ScanPhase.Processing, machine.Phase);
            machine.Update(Tracking(10.55f, lastChange: 10.1f));
            Assert.AreEqual(ScanPhase.Processing, machine.Phase, "Last change 0.45 s ago");
            machine.Update(Tracking(10.65f, lastChange: 10.1f));
            Assert.AreEqual(ScanPhase.Completed, machine.Phase);
        }

        [Test]
        public void Finish_WaitsAtLeastQuietTime_EvenWithOldGeometry()
        {
            var machine = new ScanStateMachine(quietTime: 0.5f, maxProcessingTime: 4f);
            machine.Begin();
            machine.Update(Tracking(0f));
            machine.RequestFinish(10f);
            machine.Update(Tracking(10.1f, lastChange: 2f));
            Assert.AreEqual(ScanPhase.Processing, machine.Phase, "Quiet time counts from the finish request");
            machine.Update(Tracking(10.6f, lastChange: 2f));
            Assert.AreEqual(ScanPhase.Completed, machine.Phase);
        }

        [Test]
        public void Finish_CompletesAfterMaxTime_WhileMeshKeepsChanging()
        {
            var machine = new ScanStateMachine(quietTime: 0.5f, maxProcessingTime: 2f);
            machine.Begin();
            machine.Update(Tracking(0f));
            machine.RequestFinish(10f);
            for (var t = 10.1f; t < 11.95f; t += 0.1f)
            {
                machine.Update(Tracking(t, lastChange: t));
                Assert.AreEqual(ScanPhase.Processing, machine.Phase);
            }

            machine.Update(Tracking(12.01f, lastChange: 12.0f));
            Assert.AreEqual(ScanPhase.Completed, machine.Phase);
        }

        [Test]
        public void TrackingLoss_IsAnOverlay_AndKeepsProgress()
        {
            var machine = new ScanStateMachine(quietTime: 0.5f, maxProcessingTime: 2f);
            machine.Begin();
            machine.Update(Tracking(0f));
            machine.Update(Lost(1f));
            Assert.AreEqual(ScanPhase.TrackingLost, machine.Phase);
            Assert.AreEqual(ScanPhase.Scanning, machine.UnderlyingPhase);
            Assert.IsFalse(machine.RequestFinish(1.1f), "Finish is only accepted while tracking");
            machine.Update(Tracking(2f));
            Assert.AreEqual(ScanPhase.Scanning, machine.Phase);

            machine.RequestFinish(3f);
            machine.Update(Lost(4f));
            Assert.AreEqual(ScanPhase.TrackingLost, machine.Phase);
            machine.Update(Lost(9f));
            Assert.AreEqual(ScanPhase.Processing, machine.UnderlyingPhase, "Processing never completes without tracking");
            machine.Update(Tracking(9.1f));
            Assert.AreEqual(ScanPhase.Completed, machine.Phase);
        }

        [Test]
        public void Resume_ReturnsToScanning_OnlyFromCompleted()
        {
            var machine = new ScanStateMachine(quietTime: 0.1f, maxProcessingTime: 1f);
            Assert.IsFalse(machine.Resume());
            machine.Begin();
            machine.Update(Tracking(0f));
            Assert.IsFalse(machine.Resume());
            machine.RequestFinish(1f);
            machine.Update(Tracking(2f));
            Assert.AreEqual(ScanPhase.Completed, machine.Phase);
            Assert.IsTrue(machine.Resume());
            machine.Update(Tracking(2.1f));
            Assert.AreEqual(ScanPhase.Scanning, machine.Phase);
        }

        [Test]
        public void Texts_MatchPhases()
        {
            Assert.AreEqual("Scanning · LiDAR", ScanStatusText.Title(ScanPhase.Scanning, ScanCapability.LiDAR));
            Assert.AreEqual("Scanning", ScanStatusText.Title(ScanPhase.Scanning, ScanCapability.PlanesOnly));
            Assert.AreEqual("Tracking Lost", ScanStatusText.Title(ScanPhase.TrackingLost, ScanCapability.LiDAR));
            Assert.AreEqual("Scan Complete", ScanStatusText.Title(ScanPhase.Completed, ScanCapability.LiDAR));
            Assert.IsNull(ScanStatusText.ControlLabel(ScanPhase.Idle), "No scan button on the start screen");
            Assert.IsNull(ScanStatusText.ControlLabel(ScanPhase.Unavailable));
            Assert.AreEqual("Finish", ScanStatusText.ControlLabel(ScanPhase.Scanning));
            Assert.AreEqual("Resume", ScanStatusText.ControlLabel(ScanPhase.Completed));
            Assert.IsTrue(ScanStatusText.ControlInteractable(ScanPhase.Scanning));
            Assert.IsFalse(ScanStatusText.ControlInteractable(ScanPhase.Processing));
            Assert.IsFalse(ScanStatusText.ControlInteractable(ScanPhase.TrackingLost));
            StringAssert.Contains("LiDAR", ScanStatusText.StartDescription(ScanCapability.LiDAR));
            StringAssert.Contains("No LiDAR", ScanStatusText.StartDescription(ScanCapability.PlanesOnly));
        }

        [Test]
        public void SurfaceMath_AcceptsOnlyNearHorizontalFaces()
        {
            Assert.IsTrue(SurfaceMath.IsUpwardFacing(Vector3.up, 20f));
            Assert.IsTrue(SurfaceMath.IsUpwardFacing(Quaternion.Euler(15f, 0f, 0f) * Vector3.up, 20f));
            Assert.IsFalse(SurfaceMath.IsUpwardFacing(Quaternion.Euler(30f, 0f, 0f) * Vector3.up, 20f), "Slope");
            Assert.IsFalse(SurfaceMath.IsUpwardFacing(Vector3.forward, 20f), "Wall");
            Assert.IsFalse(SurfaceMath.IsUpwardFacing(Vector3.down, 20f), "Ceiling");
            Assert.IsFalse(SurfaceMath.IsUpwardFacing(Vector3.zero, 20f), "Degenerate triangle");
        }

        [Test]
        public void SurfaceMath_FloorRotation_IsLevel()
        {
            var rotation = SurfaceMath.FloorRotationFacing(new Vector3(1f, -2f, 1f));
            Assert.AreEqual(0f, Vector3.Angle(rotation * Vector3.up, Vector3.up), 1e-3f);
            Assert.AreEqual(Quaternion.identity, SurfaceMath.FloorRotationFacing(Vector3.down), "Looking straight down");
        }
    }
}
