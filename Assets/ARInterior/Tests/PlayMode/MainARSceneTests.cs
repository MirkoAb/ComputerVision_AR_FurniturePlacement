using System.Collections;
using System.Linq;
using ARInterior.Core;
using ARInterior.Interaction;
using ARInterior.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace ARInterior.Tests
{
    /// <summary>
    /// MainARScene in the Editor has no ARCore device, so it must degrade gracefully: load without errors,
    /// report that AR is unavailable and refuse scene interaction instead of placing furniture blindly.
    /// </summary>
    public class MainARSceneTests
    {
        [UnityTest]
        public IEnumerator MainARScene_WithoutARSupport_BlocksInteractionGracefully()
        {
            yield return SceneManager.LoadSceneAsync("MainARScene", LoadSceneMode.Single);
            var interaction = Object.FindAnyObjectByType<InteractionController>();
            Assert.IsNotNull(interaction);
            Assert.IsNotNull(Object.FindAnyObjectByType<ARInteriorHUD>());
            var status = interaction.StatusProvider;
            var timeout = Time.realtimeSinceStartup + 5f;
            while (status.Current.State == ExperienceState.Initializing && Time.realtimeSinceStartup < timeout)
                yield return null;

            Debug.Log($"[ARInterior] MainARScene status in the Editor: {status.Current.State} – {status.Current.Headline}");
            Assert.IsFalse(status.IsDemo);
            Assert.AreEqual(ExperienceState.Unsupported, status.Current.State, "No AR subsystem must resolve to Unsupported, not hang in 'Checking'");
            Assert.IsFalse(status.Current.AllowsInteraction, "Without tracking the scene must not accept placement");
            var switchButton = Object.FindAnyObjectByType<ARInteriorHUD>().GetComponentsInChildren<HudButton>(true)
                .First(b => b.name == "Switch Scene Button");
            Assert.IsTrue(switchButton.IsActive, "The Demo button is highlighted when AR is unsupported");

            interaction.Placement.Arm(interaction.Placement.Catalog.Items[0]);
            interaction.OnTap(new Vector2(Screen.width * 0.5f, Screen.height * 0.5f));
            Assert.AreEqual(0, interaction.Placement.PlacedCount);
            interaction.SetMode(InteractionMode.Move);
            Assert.IsFalse(interaction.OnDragBegin(Vector2.one * 100f, Vector2.one * 200f));
        }

        [UnityTest]
        public IEnumerator MainARScene_OcclusionIsConfiguredButNeverReportedActiveWithoutDepth()
        {
            yield return SceneManager.LoadSceneAsync("MainARScene", LoadSceneMode.Single);
            yield return null;
            var occlusion = Object.FindAnyObjectByType<UnityEngine.XR.ARFoundation.AROcclusionManager>();
            Assert.IsNotNull(occlusion);
            Assert.IsNotNull(occlusion.GetComponent<UnityEngine.XR.ARFoundation.ARCameraBackground>(), "Depth reaches the depth buffer through the camera background");
            Assert.AreEqual(UnityEngine.XR.ARSubsystems.EnvironmentDepthMode.Best, occlusion.requestedEnvironmentDepthMode);
            Assert.AreEqual(UnityEngine.XR.ARSubsystems.HumanSegmentationStencilMode.Best, occlusion.requestedHumanStencilMode, "iOS People Occlusion requested");
            Assert.AreEqual(UnityEngine.XR.ARSubsystems.HumanSegmentationDepthMode.Best, occlusion.requestedHumanDepthMode);
            Assert.AreEqual(Camera.main.gameObject, occlusion.gameObject);
            var xrOrigin = Object.FindAnyObjectByType<Unity.XR.CoreUtils.XROrigin>();
            Assert.AreEqual(0f, xrOrigin.CameraYOffset, 1e-5f, "Handheld AR: no artificial camera height");
            Assert.AreEqual(0f, xrOrigin.CameraFloorOffsetObject.transform.localPosition.y, 1e-5f);
            var background = occlusion.GetComponent<UnityEngine.XR.ARFoundation.ARCameraBackground>();
            Assert.IsTrue(background.useCustomMaterial);
            Assert.AreEqual("ARInterior/ARCoreBackgroundOcclusionMargin", background.customMaterial.shader.name);
            var iosMaterial = typeof(ARInterior.AR.ARSessionStatusProvider)
                .GetField("m_IOSBackgroundMaterial", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .GetValue(Object.FindAnyObjectByType<ARInterior.AR.ARSessionStatusProvider>()) as Material;
            Assert.IsNotNull(iosMaterial, "iOS background material assigned");
            Assert.AreEqual("ARInterior/ARKitBackgroundOcclusionMargin", iosMaterial.shader.name);
            Assert.AreEqual(1f, Shader.GetGlobalFloat("_ARInteriorDepthMarginScale"), "Margin is enabled by default");

            var status = Object.FindAnyObjectByType<ARInterior.AR.ARSessionStatusProvider>();
            Assert.IsNotNull(status);
            for (var i = 0; i < 10; i++)
                yield return null;
            Assert.AreNotEqual(DepthState.Active, status.Depth, "No depth frames in the Editor: occlusion must not be reported active");
            Assert.AreNotEqual(DepthState.Available, status.Depth);

            var hud = Object.FindAnyObjectByType<ARInteriorHUD>();
            hud.ToggleDiagnostics();
            yield return null;
            var label = hud.GetComponentsInChildren<TMPro.TMP_Text>(true).First(t => t.name == "Diagnostics Label");
            StringAssert.Contains("Session:", label.text);
            StringAssert.Contains("Occlusion:", label.text);
            StringAssert.Contains("Anchors:", label.text);
        }
    }
}
