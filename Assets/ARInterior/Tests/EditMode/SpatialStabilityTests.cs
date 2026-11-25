using System;
using System.Collections.Generic;
using ARInterior.AR;
using ARInterior.Core;
using ARInterior.Furniture;
using ARInterior.Interaction;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ARInterior.Tests
{
    /// <summary>Placement transform consistency, world/local conversion and anchor-reference lifecycle (v1.2.0).</summary>
    public class SpatialStabilityTests
    {
        readonly List<Object> m_Created = new List<Object>();
        readonly object m_Owner = new object();

        T Track<T>(T obj) where T : Object
        {
            m_Created.Add(obj);
            return obj;
        }

        PlacedFurniture CreateItem(string name)
        {
            var go = Track(new GameObject(name));
            var collider = go.AddComponent<BoxCollider>();
            var item = go.AddComponent<PlacedFurniture>();
            item.Configure("test", name, Vector3.one, collider, Array.Empty<Renderer>(), 0.5f, 2f);
            return item;
        }

        [TearDown]
        public void TearDown()
        {
            for (var i = m_Created.Count - 1; i >= 0; i--)
            {
                if (m_Created[i] != null)
                    Object.DestroyImmediate(m_Created[i]);
            }

            m_Created.Clear();
        }

        [Test]
        public void Cancel_UnderMovedAnchor_RestoresAnchorRelativePose()
        {
            var controller = Track(new GameObject("Controller")).AddComponent<TransformController>();
            var anchor = Track(new GameObject("Anchor")).transform;
            anchor.SetPositionAndRotation(new Vector3(1f, 0f, 2f), Quaternion.Euler(0f, 30f, 0f));
            var item = CreateItem("Chair");
            item.transform.SetParent(anchor, false);
            item.transform.localPosition = new Vector3(0.2f, 0f, 0.1f);
            var localRotation = Quaternion.Euler(0f, 45f, 0f);
            item.transform.localRotation = localRotation;

            Assert.IsTrue(controller.TryBegin(item, ManipulationKind.Move, m_Owner));
            controller.SetPosition(m_Owner, new Vector3(5f, 0f, 5f));
            // The AR session corrects the anchor while the gesture runs (map refinement / relocalisation).
            anchor.position += new Vector3(0.05f, 0f, -0.03f);
            controller.Cancel(m_Owner, true);

            Assert.AreSame(anchor, item.transform.parent);
            Assert.That(Vector3.Distance(new Vector3(0.2f, 0f, 0.1f), item.transform.localPosition), Is.LessThan(1e-4f));
            Assert.That(Quaternion.Angle(localRotation, item.transform.localRotation), Is.LessThan(0.01f));
            Assert.That(Vector3.Distance(anchor.TransformPoint(new Vector3(0.2f, 0f, 0.1f)), item.transform.position), Is.LessThan(1e-4f),
                "The item follows the corrected anchor instead of jumping back to a stale world pose");
        }

        [Test]
        public void Cancel_WithoutParent_RestoresWorldPose()
        {
            var controller = Track(new GameObject("Controller")).AddComponent<TransformController>();
            var item = CreateItem("Lamp");
            item.transform.SetPositionAndRotation(new Vector3(1f, 0f, 1f), Quaternion.Euler(0f, 90f, 0f));
            Assert.IsTrue(controller.TryBegin(item, ManipulationKind.Move, m_Owner));
            controller.SetPosition(m_Owner, new Vector3(3f, 0f, 3f));
            controller.Cancel(m_Owner, true);
            Assert.That(Vector3.Distance(new Vector3(1f, 0f, 1f), item.transform.position), Is.LessThan(1e-4f));
        }

        [Test]
        public void Reparenting_PreservesWorldPoseRotationAndScale()
        {
            var root = Track(new GameObject("Placed Furniture")).transform;
            var anchor = Track(new GameObject("Anchor")).transform;
            anchor.SetPositionAndRotation(new Vector3(-1f, 0.02f, 3f), Quaternion.Euler(0f, -70f, 0f));
            var item = CreateItem("Sofa");
            item.transform.SetParent(root, false);
            item.transform.SetPositionAndRotation(new Vector3(0.4f, 0f, 2.5f), Quaternion.Euler(0f, 12f, 0f));
            item.transform.localScale = Vector3.one * 1.3f;
            var worldPosition = item.transform.position;
            var worldRotation = item.transform.rotation;

            // Adopting an anchor and detaching again (what the AR surface provider does) must not move the item.
            item.transform.SetParent(anchor, true);
            Assert.That(Vector3.Distance(worldPosition, item.transform.position), Is.LessThan(1e-4f));
            item.transform.SetParent(root, true);
            Assert.That(Vector3.Distance(worldPosition, item.transform.position), Is.LessThan(1e-4f));
            Assert.That(Quaternion.Angle(worldRotation, item.transform.rotation), Is.LessThan(0.01f));
            Assert.AreEqual(1.3f, item.transform.lossyScale.x, 1e-4f);
            Assert.AreEqual(1.3f, item.transform.lossyScale.y, 1e-4f);
        }

        [Test]
        public void EndedGesture_KeepsUserRotationAndScale()
        {
            var controller = Track(new GameObject("Controller")).AddComponent<TransformController>();
            var item = CreateItem("Bookshelf");
            Assert.IsTrue(controller.TryBegin(item, ManipulationKind.Rotate, m_Owner));
            controller.RotateBy(m_Owner, 30f);
            controller.End(m_Owner);
            Assert.IsTrue(controller.TryBegin(item, ManipulationKind.Scale, m_Owner));
            controller.ScaleFromStart(m_Owner, 1.5f);
            controller.End(m_Owner);
            Assert.AreEqual(30f, item.transform.eulerAngles.y, 0.01f);
            Assert.AreEqual(1.5f, item.transform.localScale.x, 1e-4f);
            Assert.AreEqual(item.transform.localScale.x, item.transform.localScale.z, 1e-6f, "Scale stays uniform");
        }

        [Test]
        public void SurfaceProvider_WithoutAnchorManager_KeepsItemUnderRootAndReleasesCleanly()
        {
            var root = Track(new GameObject("Placed Furniture")).transform;
            var provider = Track(new GameObject("Surfaces")).AddComponent<ARPlaneSurfaceProvider>();
            provider.SetPlacedObjectsRoot(root);
            var item = CreateItem("Table");
            item.transform.position = new Vector3(0.3f, 0f, 1.1f);

            provider.AttachToSurface(item, null);
            Assert.AreSame(root, item.transform.parent);
            Assert.AreEqual(0, provider.AnchorCount);
            Assert.AreEqual(0, provider.PendingAnchorCount, "No anchor requests are queued when anchors are unavailable");
            Assert.That(Vector3.Distance(new Vector3(0.3f, 0f, 1.1f), item.transform.position), Is.LessThan(1e-5f));

            provider.AttachInPlace(item);
            provider.Release(item);
            Assert.AreEqual(0, provider.AnchorCount);
            Assert.AreEqual(0, provider.PendingAnchorCount);
        }

        [Test]
        public void DragGuard_RejectsHorizonIntersections()
        {
            var camera = new Vector3(0f, 1.4f, 0f);
            var nearRay = new Ray(camera, new Vector3(0f, -0.5f, 1f).normalized);
            Assert.IsTrue(ManipulationMath.TryIntersectHorizontalPlane(nearRay, 0f, 10f, out var near));
            Assert.AreEqual(2.8f, near.z, 1e-3f);
            var horizonRay = new Ray(camera, new Vector3(0f, -0.01f, 1f).normalized);
            Assert.IsFalse(ManipulationMath.TryIntersectHorizontalPlane(horizonRay, 0f, 10f, out _), "~140 m away: rejected");
            Assert.IsTrue(ManipulationMath.TryIntersectHorizontalPlane(horizonRay, 0f, out _), "The unbounded overload is unchanged");
        }

        [Test]
        public void DragGuard_IsWithinReach()
        {
            Assert.IsTrue(ManipulationMath.IsWithinReach(Vector3.zero, new Vector3(3f, 0f, 4f), 5f));
            Assert.IsFalse(ManipulationMath.IsWithinReach(Vector3.zero, new Vector3(3f, 0f, 4.1f), 5f));
            Assert.IsFalse(ManipulationMath.IsWithinReach(Vector3.zero, new Vector3(float.NaN, 0f, 0f), 5f));
            Assert.IsFalse(ManipulationMath.IsWithinReach(Vector3.zero, new Vector3(float.PositiveInfinity, 0f, 0f), 5f));
        }

        [Test]
        public void SelectPreferredHeight_KeepsFloorDragOnTheFloor()
        {
            var heights = new List<float> { 0.74f, 0.01f }; // table top hit first, floor behind it
            Assert.AreEqual(1, ManipulationMath.SelectPreferredHeight(heights, 0f, 0.12f));
            Assert.AreEqual(0, ManipulationMath.SelectPreferredHeight(heights, 0.75f, 0.12f));
            Assert.AreEqual(0, ManipulationMath.SelectPreferredHeight(new List<float> { 0.74f }, 0f, 0.12f),
                "With only one surface under the finger, that surface is used");
            Assert.AreEqual(-1, ManipulationMath.SelectPreferredHeight(new List<float>(), 0f, 0.12f));
        }
    }
}
