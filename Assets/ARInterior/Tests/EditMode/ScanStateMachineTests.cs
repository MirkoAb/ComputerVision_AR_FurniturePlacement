using ARInterior.Core;
using NUnit.Framework;
using UnityEngine;

namespace ARInterior.Tests
{
    /// <summary>Continuous scan: the phase depends only on AR tracking and the app lifecycle, never on UI actions.</summary>
    public class ScanStateMachineTests
    {
        [Test]
        public void StartsInitializing_AndScansAutomaticallyOnceTracking()
        {
            var machine = new ScanStateMachine();
            Assert.AreEqual(ScanPhase.Initializing, machine.Phase, "No start step: the scan is pending from launch");
            machine.Update(new ScanInputs(ScanTracking.Starting));
            Assert.AreEqual(ScanPhase.Initializing, machine.Phase);
            Assert.IsTrue(machine.Update(new ScanInputs(ScanTracking.Tracking)));
            Assert.AreEqual(ScanPhase.Scanning, machine.Phase);
            Assert.IsTrue(machine.HasTracked);
        }

        [Test]
        public void LostBeforeFirstTracking_IsStillInitializing()
        {
            var machine = new ScanStateMachine();
            machine.Update(new ScanInputs(ScanTracking.Lost));
            Assert.AreEqual(ScanPhase.Initializing, machine.Phase);
        }

        [Test]
        public void TrackingLoss_IsTemporary_AndScanningResumesByItself()
        {
            var machine = new ScanStateMachine();
            machine.Update(new ScanInputs(ScanTracking.Tracking));
            machine.Update(new ScanInputs(ScanTracking.Lost));
            Assert.AreEqual(ScanPhase.TrackingLost, machine.Phase);
            machine.Update(new ScanInputs(ScanTracking.Starting));
            Assert.AreEqual(ScanPhase.TrackingLost, machine.Phase, "A session restart after tracking counts as lost, not as a new start");
            machine.Update(new ScanInputs(ScanTracking.Tracking));
            Assert.AreEqual(ScanPhase.Scanning, machine.Phase);
        }

        [Test]
        public void AppPause_IsReported_AndResumeContinuesScanning()
        {
            var machine = new ScanStateMachine();
            machine.Update(new ScanInputs(ScanTracking.Tracking));
            machine.Update(new ScanInputs(ScanTracking.Tracking, appPaused: true));
            Assert.AreEqual(ScanPhase.Paused, machine.Phase);
            machine.Update(new ScanInputs(ScanTracking.Lost));
            Assert.AreEqual(ScanPhase.TrackingLost, machine.Phase, "ARKit relocalizes after returning to the app");
            machine.Update(new ScanInputs(ScanTracking.Tracking));
            Assert.AreEqual(ScanPhase.Scanning, machine.Phase);
        }

        [Test]
        public void UnsupportedDevice_IsUnavailable()
        {
            var machine = new ScanStateMachine();
            Assert.IsTrue(machine.Update(new ScanInputs(ScanTracking.Unavailable)));
            Assert.AreEqual(ScanPhase.Unavailable, machine.Phase);
            Assert.IsFalse(machine.Update(new ScanInputs(ScanTracking.Unavailable, appPaused: true)), "Unavailable wins over pause");
        }

        [Test]
        public void Update_ReportsChangesOnlyOnce()
        {
            var machine = new ScanStateMachine();
            Assert.IsTrue(machine.Update(new ScanInputs(ScanTracking.Tracking)));
            Assert.IsFalse(machine.Update(new ScanInputs(ScanTracking.Tracking)));
        }

        [Test]
        public void Texts_MatchPhases()
        {
            Assert.AreEqual("LiDAR · Scanning", ScanStatusText.Title(ScanPhase.Scanning, ScanCapability.LiDAR));
            Assert.AreEqual("Scanning", ScanStatusText.Title(ScanPhase.Scanning, ScanCapability.PlanesOnly));
            Assert.AreEqual("Scanning", ScanStatusText.Title(ScanPhase.Scanning, ScanCapability.Checking));
            Assert.AreEqual("Tracking Lost", ScanStatusText.Title(ScanPhase.TrackingLost, ScanCapability.LiDAR));
            Assert.AreEqual("Paused", ScanStatusText.Title(ScanPhase.Paused, ScanCapability.LiDAR));
            Assert.AreEqual("AR Unavailable", ScanStatusText.Title(ScanPhase.Unavailable, ScanCapability.Unsupported));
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
