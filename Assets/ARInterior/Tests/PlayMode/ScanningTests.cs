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
    /// Scene-level checks of the continuous scan and the Measure-style HUD. The Editor has no ARKit/LiDAR, so these
    /// prove wiring and fallbacks only; real LiDAR behaviour must be checked on an iPhone (IPHONE_TEST_CHECKLIST.md).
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
            var chunk = meshManager.meshPrefab;
            Assert.IsNotNull(chunk.GetComponent<MeshCollider>(), "Geometry is kept for raycasts");
            Assert.AreEqual(LayerMask.NameToLayer("ScanMesh"), chunk.gameObject.layer);
            Assert.IsFalse(chunk.GetComponent<MeshRenderer>().enabled, "Mesh is invisible by default");
        }

        [UnityTest]
        public IEnumerator MainARScene_ScanNeedsNoButtons_AndWithoutARNeverClaimsLiDAR()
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
            Assert.IsFalse(scanner.MeshManager.enabled, "Meshing is never started without a meshing subsystem");
            Assert.IsFalse(scanner.TryToggleGeometryPreview(out _), "No preview without LiDAR");

            var names = hud.GetComponentsInChildren<Button>(true).Select(b => b.name).ToList();
            foreach (var removed in new[] { "Start Scan Button", "Scan Control Button" })
                CollectionAssert.DoesNotContain(names, removed, "Scanning has no start/finish/resume controls");
            var switchButton = hud.GetComponentsInChildren<HudButton>(true).First(b => b.name == "Switch Scene Button");
            Assert.IsTrue(switchButton.gameObject.activeInHierarchy, "Without AR the demo switch appears in the top bar");
            foreach (var button in hud.GetComponentsInChildren<Button>(true))
                Assert.IsTrue(hud.BoundButtons.Contains(button), $"Button '{button.name}' has no runtime action");

            var reticle = Object.FindAnyObjectByType<PlacementReticle>();
            yield return null;
            Assert.AreEqual(ReticleState.Hidden, reticle.State, "No centre circle without a camera view");
        }

        [UnityTest]
        public IEnumerator MainARScene_UiActionsNeverTouchTheScan()
        {
            yield return SceneManager.LoadSceneAsync("MainARScene", LoadSceneMode.Single);
            yield return null;
            var scanner = Object.FindAnyObjectByType<LiDARSceneScanner>();
            var hud = Object.FindAnyObjectByType<ARInteriorHUD>();
            var interaction = Object.FindAnyObjectByType<InteractionController>();
            var phase = scanner.Phase;
            var meshing = scanner.MeshManager.enabled;

            hud.OpenCatalog();
            hud.CloseCatalog();
            hud.ToggleDiagnostics();
            hud.ToggleDiagnostics();
            interaction.SetMode(InteractionMode.Move);
            interaction.SetMode(InteractionMode.Select);
            yield return null;

            Assert.AreEqual(phase, scanner.Phase);
            Assert.AreEqual(meshing, scanner.MeshManager.enabled);
            Assert.IsTrue(scanner.isActiveAndEnabled);
        }

        [UnityTest]
        public IEnumerator DemoScene_CentreCircleIsPermanent()
        {
            yield return SceneManager.LoadSceneAsync("DemoScene", LoadSceneMode.Single);
            yield return null;
            var hud = Object.FindAnyObjectByType<ARInteriorHUD>();
            Assert.IsNull(hud.Scanner);
            Assert.IsFalse(hud.EditBarVisible, "Edit bar is contextual");

            var interaction = Object.FindAnyObjectByType<InteractionController>();
            var reticle = Object.FindAnyObjectByType<PlacementReticle>();
            Assert.IsNotNull(reticle);
            yield return null;
            Assert.IsTrue(reticle.IsVisible, "The centre circle is always shown with a camera view");
            var camera = interaction.ViewCamera;
            var centre = new Vector2(camera.pixelWidth * 0.5f, camera.pixelHeight * 0.5f);
            var hasSurface = interaction.Surfaces.TryRaycast(centre, out var hit);
            Assert.AreEqual(hasSurface ? ReticleState.Surface : ReticleState.Searching, reticle.State);
            if (hasSurface)
                Assert.Less(Vector3.Distance(hit.Pose.position, reticle.Position), 0.05f);

            hud.OpenCatalog();
            yield return null;
            Assert.IsTrue(reticle.IsVisible, "Menus do not hide the circle");
            reticle.Suppressed = true;
            yield return null;
            Assert.IsFalse(reticle.IsVisible);
            reticle.Suppressed = false;
            yield return null;
            Assert.IsTrue(reticle.IsVisible);
        }
    }
}
