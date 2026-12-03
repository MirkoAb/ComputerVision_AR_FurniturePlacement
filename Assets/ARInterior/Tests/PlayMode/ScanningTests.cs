using System.Collections;
using System.Linq;
using ARInterior.AR;
using ARInterior.Core;
using ARInterior.Interaction;
using ARInterior.UI;
using NUnit.Framework;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace ARInterior.Tests
{
    /// <summary>
    /// Scene-level checks of the scan setup. The Editor has no ARKit/LiDAR, so these prove the wiring and the
    /// fallbacks only; real LiDAR behaviour must be checked on an iPhone (DEVICE_TEST_CHECKLIST.md).
    /// </summary>
    public class ScanningTests
    {
        [UnityTest]
        public IEnumerator MainARScene_ScanGeometryIsHidden_ButGenerationIsWired()
        {
            yield return SceneManager.LoadSceneAsync("MainARScene", LoadSceneMode.Single);
            yield return null;

            var planeManager = Object.FindAnyObjectByType<ARPlaneManager>();
            Assert.AreEqual(PlaneDetectionMode.Horizontal | PlaneDetectionMode.Vertical, planeManager.requestedDetectionMode);
            Assert.IsNotNull(planeManager.planePrefab.GetComponent<ARPlane>(), "Planes are still tracked");
            Assert.AreEqual(0, planeManager.planePrefab.GetComponentsInChildren<Renderer>(true).Length, "No plane grid or outline");

            var meshManager = Object.FindAnyObjectByType<ARMeshManager>(FindObjectsInactive.Include);
            Assert.IsNotNull(meshManager, "Scene reconstruction manager present");
            Assert.IsNotNull(meshManager.GetComponentInParent<XROrigin>(true));
            Assert.IsFalse(meshManager.enabled, "Meshing waits for the scan to start");
            var chunk = meshManager.meshPrefab;
            Assert.IsNotNull(chunk.GetComponent<MeshCollider>(), "Geometry is kept for raycasts");
            Assert.AreEqual(LayerMask.NameToLayer("ScanMesh"), chunk.gameObject.layer);
            Assert.IsFalse(chunk.GetComponent<MeshRenderer>().enabled, "Mesh is invisible by default");
        }

        [UnityTest]
        public IEnumerator MainARScene_WithoutAR_NeverClaimsLiDAR_AndKeepsTheStartScreen()
        {
            yield return SceneManager.LoadSceneAsync("MainARScene", LoadSceneMode.Single);
            var scanner = Object.FindAnyObjectByType<LiDARSceneScanner>();
            var hud = Object.FindAnyObjectByType<ARInteriorHUD>();
            Assert.IsNotNull(scanner);
            Assert.AreSame(scanner, hud.Scanner);
            var timeout = Time.realtimeSinceStartup + 5f;
            while (scanner.Phase != ScanPhase.Unavailable && Time.realtimeSinceStartup < timeout)
                yield return null;

            Assert.AreEqual(ScanPhase.Unavailable, scanner.Phase);
            Assert.AreNotEqual(ScanCapability.LiDAR, scanner.Capability, "LiDAR must never be assumed");
            Assert.IsTrue(hud.StartScreenVisible);
            var start = hud.GetComponentsInChildren<HudButton>(true).First(b => b.name == "Start Scan Button");
            Assert.IsFalse(start.Button.interactable, "Start is disabled without AR");

            hud.StartScan();
            yield return null;
            Assert.IsTrue(hud.StartScreenVisible, "Without AR the start screen stays (demo offered)");
            Assert.IsFalse(scanner.MeshManager.enabled, "Meshing is never started without a meshing subsystem");
            Assert.IsFalse(scanner.TryToggleGeometryPreview(out _), "No preview without LiDAR");

            foreach (var button in hud.GetComponentsInChildren<Button>(true))
                Assert.IsTrue(hud.BoundButtons.Contains(button), $"Button '{button.name}' has no runtime action");
        }

        [UnityTest]
        public IEnumerator DemoScene_HasNoScanUi_AndReticleFollowsArmedItem()
        {
            yield return SceneManager.LoadSceneAsync("DemoScene", LoadSceneMode.Single);
            yield return null;
            var hud = Object.FindAnyObjectByType<ARInteriorHUD>();
            Assert.IsNull(hud.Scanner);
            Assert.IsFalse(hud.StartScreenVisible);

            var interaction = Object.FindAnyObjectByType<InteractionController>();
            var reticle = Object.FindAnyObjectByType<PlacementReticle>();
            Assert.IsNotNull(reticle);
            yield return null;
            Assert.IsFalse(reticle.IsVisible, "Hidden while nothing is armed");

            interaction.Placement.Arm(interaction.Placement.Catalog.Items[0]);
            yield return null;
            yield return null;
            var centre = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            var hasSurface = interaction.Surfaces.TryRaycast(centre, out var hit);
            Assert.AreEqual(hasSurface, reticle.IsVisible, "Visible exactly when the screen centre is on a surface");
            if (hasSurface)
                Assert.Less(Vector3.Distance(hit.Pose.position, reticle.Position), 0.05f);

            interaction.Placement.Disarm();
            yield return null;
            Assert.IsFalse(reticle.IsVisible);
        }
    }
}
