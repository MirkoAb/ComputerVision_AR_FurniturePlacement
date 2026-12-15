using ARInterior.AR;
using ARInterior.Core;
using ARInterior.Demo;
using ARInterior.EditorTools.Modeling;
using ARInterior.Furniture;
using ARInterior.Interaction;
using ARInterior.Rendering;
using ARInterior.UI;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace ARInterior.EditorTools.Setup
{
    /// <summary>Everything the scene builders need, produced by earlier setup steps.</summary>
    public sealed class SceneContext
    {
        public FurnitureCatalog Catalog;
        public Material OutlineMaterial;
        public Material MaskMaterial;
        public Material GizmoMaterial;
        public GameObject PlanePrefab;
        public GameObject ScanMeshPrefab;
        public Material ReticleMaterial;
        public Mesh GizmoArrowMesh;
        public MaterialLibrary.Result Materials;
        public UIBuilder.Style UIStyle;
    }

    /// <summary>
    /// Generates MainARScene (AR Foundation session, XR Origin, plane detection, anchors) and DemoScene
    /// (virtual room for the Editor and non-AR devices). Both share the same interaction systems and HUD.
    /// Scenes are rebuilt from scratch on every run, so repeated runs never duplicate objects.
    /// </summary>
    public static class SceneBuilder
    {
        static readonly Color GizmoX = new Color(0.95f, 0.27f, 0.27f);
        static readonly Color GizmoY = new Color(0.36f, 0.86f, 0.36f);
        static readonly Color GizmoZ = new Color(0.32f, 0.56f, 1f);

        public static void BuildMainARScene(SceneContext context)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            ConfigureLighting(new Color(0.62f, 0.62f, 0.64f), new Color(0.5f, 0.5f, 0.5f), new Color(0.32f, 0.3f, 0.28f));

            new GameObject("AR Session", typeof(ARSession), typeof(ARInputManager));

            var originGo = new GameObject("XR Origin (AR)", typeof(XROrigin), typeof(ARPlaneManager),
                typeof(ARRaycastManager), typeof(ARAnchorManager));
            var offset = new GameObject("Camera Offset");
            offset.transform.SetParent(originGo.transform, false);
            var camera = CreateARCamera(offset.transform);
            var origin = originGo.GetComponent<XROrigin>();
            origin.CameraFloorOffsetObject = offset;
            origin.Camera = camera;
            // Handheld AR: the AR session already reports the real camera height above the tracked world. XROrigin's
            // default 1.1176 m offset is applied whenever the platform reports the Device/Unbounded tracking origin
            // (ARKit does, ARCore did not), which lifted the virtual camera 1.12 m above the real one on iPhone:
            // planes and furniture then appeared to float or sit in the wrong place.
            origin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.NotSpecified;
            origin.CameraYOffset = 0f;

            var planeManager = originGo.GetComponent<ARPlaneManager>();
            planeManager.planePrefab = context.PlanePrefab;
            // Walls are detected too (scan model, status); placement only accepts horizontal-up planes.
            planeManager.requestedDetectionMode = PlaneDetectionMode.Horizontal | PlaneDetectionMode.Vertical;
            var raycastManager = originGo.GetComponent<ARRaycastManager>();
            var anchorManager = originGo.GetComponent<ARAnchorManager>();

            // LiDAR Scene Reconstruction. The manager must be a child of the XR Origin (add the component only after
            // parenting: its OnValidate rejects other hierarchies). It is saved disabled; LiDARSceneScanner enables it
            // automatically as soon as the AR session provides a meshing subsystem, and keeps it running. ARKit ignores the bounding volume
            // (scale 10 is AR Foundation's default). Collider data is all the app needs, so no normals/UVs/colours.
            var meshingGo = new GameObject("Scene Reconstruction (LiDAR)");
            meshingGo.transform.SetParent(originGo.transform, false);
            meshingGo.transform.localScale = Vector3.one * 10f;
            var meshManager = meshingGo.AddComponent<ARMeshManager>();
            meshManager.meshPrefab = context.ScanMeshPrefab.GetComponent<MeshFilter>();
            meshManager.normals = false;
            meshManager.tangents = false;
            meshManager.textureCoordinates = false;
            meshManager.colors = false;
            meshManager.enabled = false;

            CreateSun();

            var placedRoot = new GameObject("Placed Furniture").transform;
            var app = new GameObject("AR Interior App");
            var status = app.AddComponent<ARSessionStatusProvider>();
            status.Configure(planeManager, camera.GetComponent<AROcclusionManager>(), camera.GetComponent<ARCameraBackground>());
            status.SetIOSBackgroundMaterial(MaterialLibrary.BuildARKitBackgroundMaterial());
            var surfaces = app.AddComponent<ARPlaneSurfaceProvider>();
            surfaces.Configure(raycastManager, planeManager, anchorManager);
            surfaces.SetPlacedObjectsRoot(placedRoot);
            surfaces.ConfigureSceneMesh(camera, 1 << SetupPaths.ScanMeshLayer);
            var scanner = app.AddComponent<LiDARSceneScanner>();
            scanner.Configure(meshManager, planeManager, camera.GetComponent<AROcclusionManager>());

            BuildSharedSystems(context, app, camera, surfaces, status, SetupPaths.DemoSceneName, "Demo", scanner);
            EditorSceneManager.SaveScene(scene, SetupPaths.MainScene);
        }

        public static void BuildDemoScene(SceneContext context)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            ConfigureLighting(new Color(0.70f, 0.72f, 0.76f), new Color(0.52f, 0.50f, 0.47f), new Color(0.30f, 0.27f, 0.24f));

            var cameraGo = new GameObject("Main Camera", typeof(Camera), typeof(UniversalAdditionalCameraData),
                typeof(DemoCameraController));
            cameraGo.tag = "MainCamera";
            var camera = cameraGo.GetComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.11f, 0.12f, 0.14f);
            camera.nearClipPlane = 0.05f;
            camera.farClipPlane = 60f;
            camera.fieldOfView = 55f;
            cameraGo.transform.SetPositionAndRotation(new Vector3(1.4f, 3.47f, 3.85f), Quaternion.Euler(35f, 200f, 0f));

            CreateSun();
            BuildDemoRoom(context);

            var placedRoot = new GameObject("Placed Furniture").transform;
            var app = new GameObject("AR Interior App");
            var status = app.AddComponent<DemoStatusProvider>();
            var surfaces = app.AddComponent<PhysicsSurfaceProvider>();
            surfaces.Configure(camera, 1 << SetupPaths.DemoSurfaceLayer);
            surfaces.SetPlacedObjectsRoot(placedRoot);

            BuildSharedSystems(context, app, camera, surfaces, status, SetupPaths.MainSceneName, "AR");
            EditorSceneManager.SaveScene(scene, SetupPaths.DemoScene);
        }

        static void BuildSharedSystems(SceneContext context, GameObject app, Camera camera, SurfaceProvider surfaces,
            ExperienceStatusProvider status, string alternateScene, string alternateLabel, SceneScanProvider scanner = null)
        {
            var transformer = app.AddComponent<TransformController>();
            var outline = app.AddComponent<SelectionOutline>();
            outline.Configure(context.OutlineMaterial, context.MaskMaterial, SetupPaths.OutlineColor, 5f);
            var selection = app.AddComponent<SelectionManager>();
            SerializedFields.Set(selection, "m_Outline", outline);

            // NewScene unloads unreferenced assets, so reload the catalogue instead of reusing a stale handle.
            var catalog = AssetDatabase.LoadAssetAtPath<FurnitureCatalog>(SetupPaths.Catalog);
            if (catalog == null)
                throw new System.InvalidOperationException($"Furniture catalogue not found at {SetupPaths.Catalog}.");

            var placement = app.AddComponent<PlacementController>();
            SerializedFields.Set(placement, "m_Catalog", catalog);
            SerializedFields.Set(placement, "m_SurfaceProvider", surfaces);
            SerializedFields.Set(placement, "m_Camera", camera);
            // AR scene: new models start at 50 % (Reset size → 100 % = real size). Demo scene keeps real size.
            SerializedFields.SetFloat(placement, "m_InitialScale", scanner != null ? 0.5f : 1f);

            var gizmo = BuildMoveGizmo(context, camera);

            var interaction = app.AddComponent<InteractionController>();
            SerializedFields.Set(interaction, "m_Camera", camera);
            SerializedFields.Set(interaction, "m_SurfaceProvider", surfaces);
            SerializedFields.Set(interaction, "m_StatusProvider", status);
            SerializedFields.Set(interaction, "m_Selection", selection);
            SerializedFields.Set(interaction, "m_Transformer", transformer);
            SerializedFields.Set(interaction, "m_Placement", placement);
            SerializedFields.Set(interaction, "m_MoveGizmo", gizmo);
            SerializedFields.SetMask(interaction, "m_FurnitureMask", 1 << SetupPaths.FurnitureLayer);

            var router = app.AddComponent<TouchInputRouter>();
            SerializedFields.Set(router, "m_Interaction", interaction);

            var eventSystem = UIBuilder.CreateEventSystem();
            SerializedFields.Set(router, "m_EventSystem", eventSystem);
            var reticle = app.AddComponent<PlacementReticle>();
            reticle.Configure(interaction, context.ReticleMaterial);

            // Shutter: photo of the AR frame (camera + furniture, HUD hidden); configured by the HUD builder.
            var photo = app.AddComponent<ARInterior.Capture.ARPhotoCapture>();

            UIBuilder.Build(context.UIStyle, interaction, catalog, alternateScene, alternateLabel, scanner, reticle, photo);
        }

        static Camera CreateARCamera(Transform parent)
        {
            var cameraGo = new GameObject("Main Camera", typeof(Camera), typeof(UniversalAdditionalCameraData),
                typeof(ARCameraManager), typeof(ARCameraBackground), typeof(AROcclusionManager), typeof(TrackedPoseDriver));
            cameraGo.transform.SetParent(parent, false);
            cameraGo.tag = "MainCamera";
            var camera = cameraGo.GetComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.nearClipPlane = 0.05f;
            camera.farClipPlane = 30f;

            // Real-world occlusion (hands, people, real furniture): with environment depth enabled, ARCore's
            // camera-background shader writes the measured depth into the depth buffer, so every depth-tested
            // virtual object is hidden behind closer real surfaces. Works for all current and future models
            // without per-object setup. Best mode + temporal smoothing give cleaner, more stable edges.
            var occlusion = cameraGo.GetComponent<AROcclusionManager>();
            occlusion.requestedEnvironmentDepthMode = EnvironmentDepthMode.Best;
            occlusion.environmentDepthTemporalSmoothingRequested = true;
            occlusion.requestedOcclusionPreferenceMode = OcclusionPreferenceMode.PreferEnvironmentOcclusion;
            // iOS: People Occlusion (ARKit person segmentation, crisp hand/body masks) is requested too; LiDAR scene
            // depth stays the default source and the diagnostics panel switches between them. ARCore ignores these.
            occlusion.requestedHumanStencilMode = HumanSegmentationStencilMode.Best;
            occlusion.requestedHumanDepthMode = HumanSegmentationDepthMode.Best;

            // v1.2.0: ARCore background copy with an occlusion margin, so depth noise where furniture touches the
            // floor does not punch holes into it. ARCore-only; ARSessionStatusProvider reverts to the platform
            // material on other platforms.
            var background = cameraGo.GetComponent<ARCameraBackground>();
            background.useCustomMaterial = true;
            background.customMaterial = MaterialLibrary.BuildARBackgroundMaterial();

            // Same bindings as AR Foundation's "XR Origin (Mobile AR)" menu item.
            var trackedPoseDriver = cameraGo.GetComponent<TrackedPoseDriver>();
            var positionAction = new InputAction("Position", binding: "<XRHMD>/centerEyePosition", expectedControlType: "Vector3");
            positionAction.AddBinding("<HandheldARInputDevice>/devicePosition");
            var rotationAction = new InputAction("Rotation", binding: "<XRHMD>/centerEyeRotation", expectedControlType: "Quaternion");
            rotationAction.AddBinding("<HandheldARInputDevice>/deviceRotation");
            trackedPoseDriver.positionInput = new InputActionProperty(positionAction);
            trackedPoseDriver.rotationInput = new InputActionProperty(rotationAction);
            // Rotation goes through the orientation corrector (fixes ARKit poses reported in landscape sensor
            // orientation on a portrait screen); the TrackedPoseDriver keeps the position.
            cameraGo.AddComponent<ARInterior.AR.ARPoseOrientationCorrector>().Configure(trackedPoseDriver);
            return camera;
        }

        static void CreateSun()
        {
            var lightGo = new GameObject("Directional Light", typeof(Light));
            var light = lightGo.GetComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.15f;
            light.color = new Color(1f, 0.97f, 0.92f);
            light.shadows = LightShadows.Soft;
            light.shadowStrength = 0.6f;
            lightGo.transform.rotation = Quaternion.Euler(52f, -35f, 0f);
        }

        static void ConfigureLighting(Color sky, Color equator, Color ground)
        {
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = sky;
            RenderSettings.ambientEquatorColor = equator;
            RenderSettings.ambientGroundColor = ground;
            RenderSettings.fog = false;
        }

        static AxisGizmo BuildMoveGizmo(SceneContext context, Camera camera)
        {
            var root = new GameObject("Move Gizmo");
            root.layer = SetupPaths.GizmoLayer;
            var gizmo = root.AddComponent<AxisGizmo>();
            var handles = new[]
            {
                CreateHandle(root.transform, context, TransformAxis.X, Quaternion.Euler(0f, 0f, -90f), GizmoX),
                CreateHandle(root.transform, context, TransformAxis.Y, Quaternion.identity, GizmoY),
                CreateHandle(root.transform, context, TransformAxis.Z, Quaternion.Euler(90f, 0f, 0f), GizmoZ)
            };
            gizmo.Configure(camera, handles, 1 << SetupPaths.GizmoLayer);
            root.SetActive(false);
            return gizmo;
        }

        static AxisHandle CreateHandle(Transform parent, SceneContext context, TransformAxis axis, Quaternion rotation, Color color)
        {
            var go = new GameObject($"Handle {axis}", typeof(MeshFilter), typeof(MeshRenderer), typeof(CapsuleCollider));
            go.layer = SetupPaths.GizmoLayer;
            go.transform.SetParent(parent, false);
            go.transform.localRotation = rotation;
            go.GetComponent<MeshFilter>().sharedMesh = context.GizmoArrowMesh;
            var meshRenderer = go.GetComponent<MeshRenderer>();
            meshRenderer.sharedMaterial = context.GizmoMaterial;
            meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
            meshRenderer.receiveShadows = false;
            var capsule = go.GetComponent<CapsuleCollider>();
            capsule.isTrigger = true;
            capsule.direction = 1;
            capsule.center = new Vector3(0f, 0.6f, 0f);
            capsule.height = 1.0f;
            capsule.radius = 0.16f;
            var handle = go.AddComponent<AxisHandle>();
            handle.Configure(axis, meshRenderer, color, SetupPaths.OutlineColor);
            return handle;
        }

        static void BuildDemoRoom(SceneContext context)
        {
            var room = new GameObject("Demo Room");
            var floor = new MeshBuilder();
            floor.AddBox(new Vector3(0f, -0.01f, 0f), new Vector3(6f, 0.02f, 6f));
            var rug = new MeshBuilder();
            rug.AddRoundedBox(new Vector3(0f, 0.004f, 0.4f), new Vector3(2.6f, 0.008f, 1.8f), 0.003f, 1);
            var walls = new MeshBuilder();
            walls.AddBox(new Vector3(0f, 1.3f, -3.05f), new Vector3(6.2f, 2.6f, 0.1f));
            walls.AddBox(new Vector3(-3.05f, 1.3f, 0f), new Vector3(0.1f, 2.6f, 6.2f));
            var skirting = new MeshBuilder();
            skirting.AddBox(new Vector3(0f, 0.05f, -2.99f), new Vector3(6.0f, 0.1f, 0.02f));
            skirting.AddBox(new Vector3(-2.99f, 0.05f, 0f), new Vector3(0.02f, 0.1f, 6.0f));

            var meshes = AssetUtility.WriteMeshAsset(SetupPaths.DemoRoomMesh, new (string, System.Action<Mesh>)[]
            {
                ("DemoRoom_Floor", m => floor.WriteTo(m)),
                ("DemoRoom_Rug", m => rug.WriteTo(m)),
                ("DemoRoom_Walls", m => walls.WriteTo(m)),
                ("DemoRoom_Skirting", m => skirting.WriteTo(m))
            });

            var floorGo = CreateStatic("Floor", room.transform, meshes["DemoRoom_Floor"], context.Materials.Materials[MaterialLibrary.DemoFloorKey]);
            floorGo.layer = SetupPaths.DemoSurfaceLayer;
            var floorCollider = floorGo.AddComponent<BoxCollider>();
            floorCollider.center = new Vector3(0f, -0.01f, 0f);
            floorCollider.size = new Vector3(6f, 0.02f, 6f);

            var rugGo = CreateStatic("Rug", room.transform, meshes["DemoRoom_Rug"], context.Materials.Materials[MaterialLibrary.DemoRugKey]);
            rugGo.layer = SetupPaths.DemoSurfaceLayer;
            var rugCollider = rugGo.AddComponent<BoxCollider>();
            rugCollider.center = new Vector3(0f, 0.004f, 0.4f);
            rugCollider.size = new Vector3(2.6f, 0.008f, 1.8f);

            CreateStatic("Walls", room.transform, meshes["DemoRoom_Walls"], context.Materials.Materials[MaterialLibrary.DemoWallKey]);
            CreateStatic("Skirting", room.transform, meshes["DemoRoom_Skirting"], context.Materials.Materials[MaterialKeys.WoodWalnut]);
        }

        static GameObject CreateStatic(string name, Transform parent, Mesh mesh, Material material)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var meshRenderer = go.GetComponent<MeshRenderer>();
            meshRenderer.sharedMaterial = material;
            meshRenderer.shadowCastingMode = ShadowCastingMode.On;
            meshRenderer.receiveShadows = true;
            return go;
        }

        /// <summary>
        /// AR plane prefab: ARPlane only. Plane data (pose, boundary, alignment, classification) lives in ARPlane and
        /// plane raycasts go through the AR subsystem, so no mesh, renderer or boundary line is needed: the user sees
        /// the plain camera image while planes are still detected and tracked.
        /// </summary>
        public static GameObject BuildPlanePrefab()
        {
            var go = new GameObject("AR Plane (hidden)", typeof(ARPlane));
            try
            {
                AssetUtility.EnsureFolder(SetupPaths.ARPrefabs);
                var prefab = PrefabUtility.SaveAsPrefabAsset(go, SetupPaths.PlanePrefab, out var success);
                if (!success)
                    throw new System.InvalidOperationException("Saving the AR plane prefab failed.");
                return prefab;
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        /// <summary>
        /// One LiDAR mesh chunk: MeshFilter (geometry) + MeshCollider (raycasts, baked asynchronously by AR Foundation)
        /// on the ScanMesh layer. The MeshRenderer is disabled: it only serves the diagnostics preview.
        /// </summary>
        public static GameObject BuildScanMeshPrefab(Material previewMaterial)
        {
            var go = new GameObject("LiDAR Mesh Chunk", typeof(MeshFilter), typeof(MeshCollider), typeof(MeshRenderer));
            try
            {
                go.layer = SetupPaths.ScanMeshLayer;
                var meshRenderer = go.GetComponent<MeshRenderer>();
                meshRenderer.sharedMaterial = previewMaterial;
                meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
                meshRenderer.receiveShadows = false;
                meshRenderer.enabled = false;

                AssetUtility.EnsureFolder(SetupPaths.ARPrefabs);
                var prefab = PrefabUtility.SaveAsPrefabAsset(go, SetupPaths.ScanMeshPrefab, out var success);
                if (!success)
                    throw new System.InvalidOperationException("Saving the LiDAR mesh chunk prefab failed.");
                return prefab;
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
        }

        public static Mesh BuildGizmoArrowMesh()
        {
            var arrow = new MeshBuilder();
            arrow.AddCylinder(new Vector3(0f, 0.15f, 0f), 0.035f, 0.68f, 12);
            arrow.AddFrustum(new Vector3(0f, 0.83f, 0f), 0.095f, 0f, 0.27f, 16, true, false, Quaternion.identity);
            var meshes = AssetUtility.WriteMeshAsset(SetupPaths.GizmoMesh, new (string, System.Action<Mesh>)[]
            {
                ("MoveGizmoArrow", m => arrow.WriteTo(m, true))
            });
            return meshes["MoveGizmoArrow"];
        }

        public static Scene OpenScene(string path) => EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
    }
}
