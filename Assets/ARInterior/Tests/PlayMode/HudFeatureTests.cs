using System.Collections;
using System.IO;
using System.Linq;
using ARInterior.Capture;
using ARInterior.Core;
using ARInterior.Furniture;
using ARInterior.Interaction;
using ARInterior.UI;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace ARInterior.Tests
{
    /// <summary>v1.5 HUD features in the demo scene: catalogue pick at the centre circle, swipe-to-close, photo, 30 % scale.</summary>
    public class HudFeatureTests
    {
        InteractionController m_Interaction;
        ARInteriorHUD m_Hud;

        [UnitySetUp]
        public IEnumerator LoadDemoScene()
        {
            yield return SceneManager.LoadSceneAsync("DemoScene", LoadSceneMode.Single);
            yield return null;
            m_Interaction = Object.FindAnyObjectByType<InteractionController>();
            m_Hud = Object.FindAnyObjectByType<ARInteriorHUD>();
        }

        Button Find(string name) => m_Hud.GetComponentsInChildren<Button>(true).First(b => b.name == name);

        [Test]
        public void BottomBar_HasPlusAndShutter_NoDuplicateCatalogueOrSelectButtons()
        {
            var names = m_Hud.GetComponentsInChildren<Button>(true).Select(b => b.name).ToList();
            CollectionAssert.Contains(names, "Open Catalogue Button");
            CollectionAssert.Contains(names, "Shutter Button");
            CollectionAssert.DoesNotContain(names, "Select Tool");
            CollectionAssert.DoesNotContain(names, "Add Button");
            Assert.AreEqual(1, names.Count(n => n == "Open Catalogue Button"));
            foreach (var button in m_Hud.GetComponentsInChildren<Button>(true))
                Assert.IsTrue(m_Hud.BoundButtons.Contains(button), $"Button '{button.name}' has no runtime action");
        }

        [Test]
        public void PickingAModel_PlacesItAtTheCentreCircle_WhenASurfaceIsThere()
        {
            var camera = m_Interaction.ViewCamera;
            var centre = PlacementReticle.ScreenCentre;
            if (!m_Interaction.Surfaces.TryRaycast(centre, out var hit))
                Assert.Ignore("The demo camera does not look at the floor at the screen centre on this test screen.");

            Find("Open Catalogue Button").onClick.Invoke();
            Assert.IsTrue(m_Hud.CatalogVisible);
            Find("Card Modern Chair").onClick.Invoke();
            Assert.IsFalse(m_Hud.CatalogVisible);
            Assert.AreEqual(1, m_Interaction.Placement.PlacedCount, "The model appears at the circle");
            var chair = m_Interaction.Placement.PlacedItems[0];
            Assert.Less(Vector3.Distance(chair.transform.position, hit.Pose.position), 0.05f);
            Assert.AreSame(chair, m_Interaction.Selection.Selected);
            Assert.IsTrue(m_Hud.EditBarVisible);
            Assert.IsNotNull(camera);
        }

        [UnityTest]
        public IEnumerator DragHandle_ShortSwipeSpringsBack_LongSwipeClosesTheSheet()
        {
            m_Hud.OpenCatalog();
            var gesture = Object.FindAnyObjectByType<SheetDismissGesture>();
            Assert.IsNotNull(gesture);
            yield return new WaitForSecondsRealtime(0.4f); // open slide-up
            Assert.AreEqual(0f, gesture.Offset, 1f);

            gesture.DragBy(+200f, 0.016f);
            Assert.AreEqual(0f, gesture.Offset, 0.01f, "The sheet never moves above its rest position");

            gesture.DragBy(-gesture.DismissDistance * 0.4f, 0.2f);
            gesture.Release();
            yield return new WaitForSecondsRealtime(0.4f);
            Assert.IsTrue(m_Hud.CatalogVisible, "A short, slow swipe springs back");
            Assert.AreEqual(0f, gesture.Offset, 1f);

            gesture.DragBy(-gesture.DismissDistance - 20f, 0.3f);
            gesture.Release();
            yield return new WaitForSecondsRealtime(0.5f);
            Assert.IsFalse(m_Hud.CatalogVisible, "A long swipe closes the sheet");

            m_Hud.OpenCatalog();
            yield return new WaitForSecondsRealtime(0.4f);
            Assert.AreEqual(0f, gesture.Offset, 1f, "Reopening restores the sheet position");
            Find("Close Catalogue Button").onClick.Invoke();
            Assert.IsFalse(m_Hud.CatalogVisible, "Done still closes the sheet");
        }

        [UnityTest]
        public IEnumerator Shutter_SavesAPhoto_WithoutLeavingTheHudHidden()
        {
            var photo = Object.FindAnyObjectByType<ARPhotoCapture>();
            var reticle = Object.FindAnyObjectByType<PlacementReticle>();
            var canvas = m_Hud.GetComponent<Canvas>();
            var chair = m_Interaction.Placement.PlaceAt(m_Interaction.Placement.Catalog.FindById("modern-chair"),
                new SurfaceHit(new Pose(new Vector3(0.3f, 0f, 0.5f), Quaternion.identity), null, 1f));
            m_Interaction.Selection.Select(chair);
            string message = null;
            photo.Completed += (ok, text) => message = text;

            Find("Shutter Button").onClick.Invoke();
            Assert.IsTrue(photo.IsCapturing);
            var timeout = Time.realtimeSinceStartup + 5f;
            while (message == null && Time.realtimeSinceStartup < timeout)
                yield return null;
            if (message == null && Application.isBatchMode)
                Assert.Ignore("End-of-frame screen capture is not delivered in this batch-mode run; verify on the iPhone.");

            Assert.IsNotNull(message, "The shutter reports a result");
            Assert.IsFalse(photo.IsCapturing);
            Assert.IsTrue(canvas.enabled, "The HUD is visible again after the shot");
            Assert.IsFalse(reticle.Suppressed, "The centre circle is back");
            Assert.AreSame(chair, m_Interaction.Selection.Selected, "The selection is restored");
            Assert.IsTrue(File.Exists(photo.LastSavedPath), message);
            Assert.Greater(new FileInfo(photo.LastSavedPath).Length, 1000);
            Assert.Greater(photo.LastPhotoWidth, 0);
            File.Delete(photo.LastSavedPath);
        }

        [Test]
        public void Scale_GoesDownTo30Percent_AndPickingStillWorks()
        {
            var shelf = m_Interaction.Placement.PlaceAt(m_Interaction.Placement.Catalog.FindById("bookshelf"),
                new SurfaceHit(new Pose(new Vector3(-0.5f, 0f, 0f), Quaternion.identity), null, 1f));
            Assert.AreEqual(FurnitureScaleLimits.Min, shelf.MinScale, 1e-5f);
            m_Interaction.Selection.Select(shelf);
            var owner = new object();
            Assert.IsTrue(m_Interaction.Transformer.TryBegin(shelf, ManipulationKind.Scale, owner));
            m_Interaction.Transformer.ScaleFromStart(owner, 0.01f);
            m_Interaction.Transformer.End(owner);
            Assert.AreEqual(0.3f, shelf.transform.localScale.x, 1e-4f, "Clamped at 30 %, not 50 %");
            Physics.SyncTransforms();
            var bounds = shelf.GetComponentInChildren<Collider>().bounds;
            var camera = m_Interaction.ViewCamera;
            var ray = new Ray(camera.transform.position, (bounds.center - camera.transform.position).normalized);
            Assert.IsTrue(Physics.Raycast(ray, out var hit, 100f, m_Interaction.FurnitureMask), "The scaled collider is still pickable");
            Assert.AreSame(shelf, hit.collider.GetComponentInParent<PlacedFurniture>());
            m_Interaction.Selection.Deselect();
            m_Interaction.Selection.Select(shelf);
            var label = m_Hud.GetComponentsInChildren<TMPro.TMP_Text>(true).First(t => t.name == "Selection Label");
            StringAssert.Contains("30%", label.text);
        }
    }
}
