using ARInterior.AR;
using ARInterior.Core;
using NUnit.Framework;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace ARInterior.Tests
{
    /// <summary>Depth/occlusion state transitions and tracking state transitions (v1.2.0).</summary>
    public class OcclusionAndTrackingStateTests
    {
        static OcclusionInputs Healthy() => new OcclusionInputs
        {
            HasManager = true,
            ManagerEnabled = true,
            Support = SupportLevel.Supported,
            DepthModeEnabled = true,
            FramesSinceDepthFrame = 1,
            FrameEnablesKeywords = true,
            BackgroundAppliesKeywords = true,
            BackgroundRendering = true,
            ValidDepthFraction = 0.8f
        };

        [Test]
        public void Evaluate_AllEvidencePresent_IsActive()
        {
            Assert.AreEqual(DepthState.Active, OcclusionEvaluator.Evaluate(Healthy()));
            Assert.IsTrue(OcclusionEvaluator.OccludesVirtualContent(DepthState.Active));
        }

        [Test]
        public void Evaluate_ConfiguredButNoDepthFrames_IsNeverActive()
        {
            var inputs = Healthy();
            inputs.FramesSinceDepthFrame = -1;
            inputs.ValidDepthFraction = -1f;
            Assert.AreEqual(DepthState.Starting, OcclusionEvaluator.Evaluate(inputs));
        }

        [Test]
        public void Evaluate_NoManager_IsUnknown() =>
            Assert.AreEqual(DepthState.Unknown, OcclusionEvaluator.Evaluate(new OcclusionInputs { FramesSinceDepthFrame = -1, ValidDepthFraction = -1f }));

        [Test]
        public void Evaluate_NoSubsystem_IsUnknownNotActive()
        {
            var inputs = new OcclusionInputs { HasManager = true, ManagerEnabled = true, FramesSinceDepthFrame = -1, ValidDepthFraction = -1f };
            Assert.AreEqual(DepthState.Unknown, OcclusionEvaluator.Evaluate(inputs));
        }

        [Test]
        public void Evaluate_DisabledManager_IsOff()
        {
            var inputs = Healthy();
            inputs.ManagerEnabled = false;
            Assert.AreEqual(DepthState.Off, OcclusionEvaluator.Evaluate(inputs));
        }

        [Test]
        public void Evaluate_UnsupportedDevice_IsUnsupportedEvenWithStaleFrames()
        {
            var inputs = Healthy();
            inputs.Support = SupportLevel.Unsupported;
            Assert.AreEqual(DepthState.Unsupported, OcclusionEvaluator.Evaluate(inputs));
        }

        [Test]
        public void Evaluate_FramesStopped_IsStale()
        {
            var inputs = Healthy();
            inputs.FramesSinceDepthFrame = OcclusionEvaluator.DefaultStaleFrameThreshold + 1;
            Assert.AreEqual(DepthState.Stale, OcclusionEvaluator.Evaluate(inputs));
        }

        [Test]
        public void Evaluate_BackgroundDoesNotApplyDepth_IsOnlyAvailable()
        {
            var inputs = Healthy();
            inputs.BackgroundAppliesKeywords = false;
            Assert.AreEqual(DepthState.Available, OcclusionEvaluator.Evaluate(inputs));
            inputs = Healthy();
            inputs.FrameEnablesKeywords = false;
            Assert.AreEqual(DepthState.Available, OcclusionEvaluator.Evaluate(inputs));
            inputs = Healthy();
            inputs.BackgroundRendering = false;
            Assert.AreEqual(DepthState.Available, OcclusionEvaluator.Evaluate(inputs));
        }

        [Test]
        public void Evaluate_DepthWithoutValidValues_IsOnlyAvailable()
        {
            var inputs = Healthy();
            inputs.ValidDepthFraction = 0f;
            Assert.AreEqual(DepthState.Available, OcclusionEvaluator.Evaluate(inputs));
        }

        [Test]
        public void Evaluate_ValuesNotSampledYet_DoesNotBlockActive()
        {
            var inputs = Healthy();
            inputs.ValidDepthFraction = -1f;
            Assert.AreEqual(DepthState.Active, OcclusionEvaluator.Evaluate(inputs));
        }

        [Test]
        public void Evaluate_RecoversFromStaleToActive()
        {
            var inputs = Healthy();
            inputs.FramesSinceDepthFrame = 500;
            Assert.AreEqual(DepthState.Stale, OcclusionEvaluator.Evaluate(inputs));
            inputs.FramesSinceDepthFrame = 0;
            Assert.AreEqual(DepthState.Active, OcclusionEvaluator.Evaluate(inputs));
        }

        [TestCase(DepthState.Active, "Occlusion Active")]
        [TestCase(DepthState.Available, "Depth Available")]
        [TestCase(DepthState.Unsupported, "Depth Unavailable")]
        [TestCase(DepthState.Off, "Depth Unavailable")]
        [TestCase(DepthState.Stale, "Depth Unavailable")]
        [TestCase(DepthState.Unknown, "")]
        public void Label_UsesSpecifiedStatuses(DepthState depth, string expected) =>
            Assert.AreEqual(expected, OcclusionEvaluator.Label(depth));

        [Test]
        public void Tracking_InitializingThenTrackingThenLimitedThenRecovered()
        {
            var initializing = ARSessionStatusProvider.Describe(ARSessionState.SessionInitializing, NotTrackingReason.Initializing, 0, false);
            Assert.AreEqual(ExperienceState.Scanning, initializing.State);
            StringAssert.StartsWith("Initializing", initializing.Headline);

            var tracking = ARSessionStatusProvider.Describe(ARSessionState.SessionTracking, NotTrackingReason.None, 1, true);
            Assert.AreEqual(ExperienceState.Ready, tracking.State);
            Assert.IsTrue(tracking.AllowsInteraction);

            var limited = ARSessionStatusProvider.Describe(ARSessionState.SessionInitializing, NotTrackingReason.ExcessiveMotion, 1, true);
            Assert.AreEqual(ExperienceState.TrackingLimited, limited.State);
            Assert.AreEqual("Tracking Limited", limited.Headline);
            Assert.IsFalse(limited.AllowsInteraction, "No placement or manipulation while tracking is limited");

            var recovered = ARSessionStatusProvider.Describe(ARSessionState.SessionTracking, NotTrackingReason.None, 1, true, DepthState.Active);
            Assert.AreEqual(ExperienceState.Ready, recovered.State);
            StringAssert.Contains("Occlusion Active", recovered.Headline);
        }

        [Test]
        public void AnchorRetry_WaitsForStableTracking()
        {
            var policy = new AnchorRetryPolicy();
            Assert.IsFalse(policy.ShouldAttempt(10f, false), "Never anchor from poses measured during tracking loss");
            Assert.IsTrue(policy.ShouldAttempt(10f, true));
        }

        [Test]
        public void AnchorRetry_BacksOffAndGivesUp()
        {
            var policy = new AnchorRetryPolicy();
            Assert.IsFalse(policy.RecordFailure(0f, 3, 0.5f));
            Assert.IsFalse(policy.ShouldAttempt(0.4f, true));
            Assert.IsTrue(policy.ShouldAttempt(0.5f, true));
            Assert.IsFalse(policy.RecordFailure(1f, 3, 0.5f));
            Assert.IsFalse(policy.ShouldAttempt(1.9f, true));
            Assert.IsTrue(policy.ShouldAttempt(2f, true), "Second retry waits twice as long");
            Assert.IsTrue(policy.RecordFailure(2f, 3, 0.5f));
            Assert.IsTrue(policy.GaveUp);
            Assert.IsFalse(policy.ShouldAttempt(100f, true));
            policy.Reset();
            Assert.IsTrue(policy.ShouldAttempt(0f, true));
        }
    }
}
