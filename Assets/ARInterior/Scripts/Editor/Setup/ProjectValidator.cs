using System;
using System.Collections.Generic;
using System.Linq;
using ARInterior.AR;
using ARInterior.Demo;
using ARInterior.Furniture;
using ARInterior.Interaction;
using ARInterior.Rendering;
using ARInterior.UI;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using UnityEngine.XR.ARFoundation;

namespace ARInterior.EditorTools.Setup
{
    /// <summary>
    /// Static project checks: catalogue → prefab resolution, model dimensions/pivots/colliders/materials,
    /// outline shader and colour, URP + AR background feature, XR loader, Android settings, build scenes and
    /// null references in every project component of both scenes.
    /// </summary>
    public static class ProjectValidator
    {
        const float DimensionTolerance = 0.04f;

        /// <summary>Serialized references that may legitimately be empty.</summary>
        // Scan references are AR-only (null in the demo scene); the AR checks below require them explicitly.
        static readonly HashSet<string> OptionalReferences = new HashSet<string>
        {
            "m_EventSystem", "m_Icon", "m_Scanner", "m_ScanPreviewButton", "m_MethodButton", "m_RoomButton"
        };

        [MenuItem("AR Interior/3. Validate Project", priority = 2)]
        public static void ValidateMenu()
        {
            var problems = Validate();
            LogReport(problems);
            EditorUtility.DisplayDialog("AR Interior Design",
                problems.Count == 0 ? "Validation passed." : $"{problems.Count} problem(s) found. See the Console.", "OK");
        }

        public static void ValidateBatch()
        {
            var exitCode = 1;
            try
            {
                var problems = Validate();
                LogReport(problems);
                exitCode = problems.Count == 0 ? 0 : 2;
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }

            EditorApplication.Exit(exitCode);
        }

        public static void LogReport(List<string> problems)
        {
            if (problems.Count == 0)
            {
                Debug.Log("[ARInterior] Validation PASSED: no problems found.");
                return;
            }

            Debug.LogError($"[ARInterior] Validation FAILED with {problems.Count} problem(s):\n - " + string.Join("\n - ", problems));
        }

        public static List<string> Validate()
        {
            var problems = new List<string>();
            ValidateCatalogue(problems);
            ValidateRendering(problems);
            ValidatePlatform(problems);
            ValidateScenes(problems);
            return problems;
        }

        public static void ValidateCatalogue(List<string> problems)
        {
            var catalog = AssetDatabase.LoadAssetAtPath<FurnitureCatalog>(SetupPaths.Catalog);
            if (catalog == null)
            {
                problems.Add($"Catalogue missing at {SetupPaths.Catalog}");
                return;
            }

            problems.AddRange(catalog.Validate());
            if (catalog.Items.Count < 5)
                problems.Add($"Catalogue has {catalog.Items.Count} items; at least 5 are required");

            foreach (var definition in catalog.Items.Where(d => d != null && d.Prefab != null))
                ValidateFurniturePrefab(definition, problems);
        }

        public static void ValidateFurniturePrefab(FurnitureDefinition definition, List<string> problems)
        {
            var prefab = definition.Prefab;
            var id = definition.Id;
            if (prefab.FurnitureId != id)
                problems.Add($"{id}: prefab id '{prefab.FurnitureId}' does not match its catalogue entry");
            if (definition.Thumbnail == null)
                problems.Add($"{id}: no thumbnail");

            var renderers = prefab.Renderers;
            if (renderers == null || renderers.Length < 3)
                problems.Add($"{id}: needs at least 3 renderers (multi-part model), found {renderers?.Length ?? 0}");

            var hasBounds = false;
            var bounds = new Bounds();
            foreach (var r in renderers ?? Array.Empty<Renderer>())
            {
                if (r == null)
                {
                    problems.Add($"{id}: null renderer reference");
                    continue;
                }

                if (r.sharedMaterials.Length == 0 || r.sharedMaterials.Any(m => m == null))
                    problems.Add($"{id}/{r.name}: missing material");
                else if (r.sharedMaterials.Any(m => m.renderQueue > (int)RenderQueue.GeometryLast))
                    problems.Add($"{id}/{r.name}: materials must be opaque or alpha-tested (queue <= {(int)RenderQueue.GeometryLast}) so AR depth occlusion can hide them behind real objects");
                var filter = r.GetComponent<MeshFilter>();
                if (filter == null || filter.sharedMesh == null || filter.sharedMesh.vertexCount == 0)
                {
                    problems.Add($"{id}/{r.name}: missing mesh");
                    continue;
                }

                if (filter.sharedMesh.subMeshCount != 1)
                    problems.Add($"{id}/{r.name}: expected one sub-mesh per component (outline relies on it)");

                var meshBounds = filter.sharedMesh.bounds;
                var local = TransformBounds(r.transform, prefab.transform, meshBounds);
                if (!hasBounds)
                {
                    bounds = local;
                    hasBounds = true;
                }
                else
                {
                    bounds.Encapsulate(local);
                }
            }

            if (hasBounds)
            {
                var size = bounds.size;
                var expected = definition.Dimensions;
                if (Mathf.Abs(size.x - expected.x) > DimensionTolerance ||
                    Mathf.Abs(size.y - expected.y) > DimensionTolerance ||
                    Mathf.Abs(size.z - expected.z) > DimensionTolerance)
                {
                    problems.Add($"{id}: geometry size {size:F3} differs from declared dimensions {expected:F3}");
                }

                if (Mathf.Abs(bounds.min.y) > 0.005f)
                    problems.Add($"{id}: pivot is not at floor level (min y = {bounds.min.y:F3})");
                if (Mathf.Abs(bounds.center.x) > 0.03f || Mathf.Abs(bounds.center.z) > 0.03f)
                    problems.Add($"{id}: pivot is not centred on the footprint (centre {bounds.center:F3})");
            }

            var collider = prefab.SelectionCollider;
            if (collider == null || !collider.enabled || collider.isTrigger)
                problems.Add($"{id}: needs an enabled, non-trigger BoxCollider");
            else if (hasBounds && (collider.size - bounds.size).magnitude > 0.01f)
                problems.Add($"{id}: collider size {collider.size:F3} does not match the model bounds {bounds.size:F3}");

            if (prefab.gameObject.layer != SetupPaths.FurnitureLayer)
                problems.Add($"{id}: root is not on the Furniture layer");
            if (prefab.MinScale <= 0f || prefab.MaxScale < prefab.MinScale || prefab.MinScale > 1f || prefab.MaxScale < 1f)
                problems.Add($"{id}: invalid scale limits [{prefab.MinScale}, {prefab.MaxScale}]");
            if (!Mathf.Approximately(prefab.MinScale, FurnitureScaleLimits.Min))
                problems.Add($"{id}: minimum scale must be {FurnitureScaleLimits.Min:P0} (is {prefab.MinScale:P0})");
        }

        static Bounds TransformBounds(Transform from, Transform to, Bounds bounds)
        {
            var matrix = to.worldToLocalMatrix * from.localToWorldMatrix;
            var result = new Bounds(matrix.MultiplyPoint3x4(bounds.center), Vector3.zero);
            var e = bounds.extents;
            for (var i = 0; i < 8; i++)
            {
                var corner = bounds.center + new Vector3((i & 1) == 0 ? -e.x : e.x, (i & 2) == 0 ? -e.y : e.y, (i & 4) == 0 ? -e.z : e.z);
                result.Encapsulate(matrix.MultiplyPoint3x4(corner));
            }

            return result;
        }

        public static void ValidateRendering(List<string> problems)
        {
            if (GraphicsSettings.defaultRenderPipeline == null)
                problems.Add("No render pipeline asset assigned in Graphics settings");
            if (!RenderPipelineSetup.HasBackgroundFeature())
                problems.Add("URP renderer must contain exactly one ARBackgroundRendererFeature");

            var outline = AssetDatabase.LoadAssetAtPath<Material>(SetupPaths.OutlineMaterial);
            if (outline == null)
            {
                problems.Add("Outline material missing");
            }
            else
            {
                if (outline.shader == null || outline.shader.name != SetupPaths.OutlineShader)
                    problems.Add("Outline material does not use the outline shader");
                else if (ShaderUtil.ShaderHasError(outline.shader))
                    problems.Add("Outline shader has compile errors");
                var color = outline.GetColor("_OutlineColor");
                if (!Approximately(color, SetupPaths.OutlineColor))
                    problems.Add($"Outline colour is {color}, expected #FFB000");
            }

            foreach (var shaderName in new[] { SetupPaths.MaskShader, SetupPaths.UnlitColorShader, SetupPaths.PlaneGridShader })
            {
                var shader = Shader.Find(shaderName);
                if (shader == null)
                    problems.Add($"Shader '{shaderName}' missing");
                else if (ShaderUtil.ShaderHasError(shader))
                    problems.Add($"Shader '{shaderName}' has compile errors");
            }
        }

        public static void ValidatePlatform(List<string> problems)
        {
            if (!PlatformSetup.IsARCoreAssignedForAndroid())
                problems.Add("ARCore loader is not enabled for Android in XR Plug-in Management");
            if (!PlatformSetup.IsARKitAssignedForIOS())
                problems.Add("ARKit loader is not enabled for iOS in XR Plug-in Management");
            if (!PlatformSetup.HasARKitLoaderDefine())
                problems.Add($"iOS scripting define {PlatformSetup.ARKitLoaderDefine} is missing (ARKit native library would be left out of the build)");
            if (string.IsNullOrWhiteSpace(PlayerSettings.iOS.cameraUsageDescription))
                problems.Add("iOS camera usage description is empty (iOS terminates AR apps without it)");
            if (PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.iOS) != SetupPaths.ApplicationIdentifier)
                problems.Add("iOS bundle identifier does not match the Android application id");
            if (PlayerSettings.GetScriptingBackend(NamedBuildTarget.iOS) != ScriptingImplementation.IL2CPP)
                problems.Add("iOS scripting backend must be IL2CPP");
            if (PlayerSettings.GetArchitecture(NamedBuildTarget.iOS) != PlatformSetup.IOSArchitectureARM64)
                problems.Add("iOS architecture must be ARM64");
            var iosApis = PlayerSettings.GetGraphicsAPIs(BuildTarget.iOS);
            if (iosApis.Length == 0 || iosApis[0] != GraphicsDeviceType.Metal)
                problems.Add("Metal must be the iOS graphics API");
            if (!System.IO.File.Exists(IOSPhotoLibraryPostprocessor.NativePluginPath))
                problems.Add($"iOS photo plugin missing: {IOSPhotoLibraryPostprocessor.NativePluginPath} (shutter cannot save to Photos)");
            if (!PlatformSetup.HasAppIcon())
                problems.Add($"iOS app icon slots must use {SetupPaths.AppIcon}");
            if (PlayerSettings.Android.minSdkVersion < PlatformSetup.MinimumSdk)
                problems.Add($"Android min SDK {PlayerSettings.Android.minSdkVersion} is below {PlatformSetup.MinimumSdk}");
            if (PlayerSettings.GetScriptingBackend(NamedBuildTarget.Android) != ScriptingImplementation.IL2CPP)
                problems.Add("Android scripting backend must be IL2CPP (ARM64)");
            if ((PlayerSettings.Android.targetArchitectures & AndroidArchitecture.ARM64) == 0)
                problems.Add("ARM64 is not enabled for Android");
            var apis = PlayerSettings.GetGraphicsAPIs(BuildTarget.Android);
            if (apis.Length == 0 || apis[0] != GraphicsDeviceType.OpenGLES3)
                problems.Add("OpenGLES3 must be the first Android graphics API");
            if (PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android) != SetupPaths.ApplicationIdentifier)
                problems.Add("Android application identifier not set");

            var scenes = EditorBuildSettings.scenes;
            if (scenes.Length < 2 || scenes[0].path != SetupPaths.MainScene || scenes[1].path != SetupPaths.DemoScene ||
                !scenes[0].enabled || !scenes[1].enabled)
            {
                problems.Add("Build settings must list MainARScene (index 0) and DemoScene (index 1), both enabled");
            }
        }

        public static void ValidateScenes(List<string> problems)
        {
            var previous = EditorSceneManager.GetActiveScene().path;
            ValidateScene(SetupPaths.MainScene, true, problems);
            ValidateScene(SetupPaths.DemoScene, false, problems);
            if (!string.IsNullOrEmpty(previous) && previous != SetupPaths.MainScene && previous != SetupPaths.DemoScene)
                EditorSceneManager.OpenScene(previous, OpenSceneMode.Single);
        }

        static void ValidateScene(string path, bool isAR, List<string> problems)
        {
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(path) == null)
            {
                problems.Add($"Scene missing: {path}");
                return;
            }

            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            var name = scene.name;

            void RequireOne<T>() where T : Component
            {
                var count = UnityEngine.Object.FindObjectsByType<T>(FindObjectsInactive.Include).Length;
                if (count != 1)
                    problems.Add($"{name}: expected exactly one {typeof(T).Name}, found {count}");
            }

            RequireOne<InteractionController>();
            RequireOne<TouchInputRouter>();
            RequireOne<SelectionManager>();
            RequireOne<SelectionOutline>();
            RequireOne<TransformController>();
            RequireOne<PlacementController>();
            RequireOne<AxisGizmo>();
            RequireOne<ARInteriorHUD>();
            RequireOne<ARInterior.Capture.ARPhotoCapture>();
            RequireOne<PlacementReticle>();
            RequireOne<SheetDismissGesture>();
            RequireOne<UnityEngine.EventSystems.EventSystem>();
            if (isAR)
            {
                RequireOne<ARSession>();
                RequireOne<ARPlaneManager>();
                RequireOne<ARRaycastManager>();
                RequireOne<ARAnchorManager>();
                RequireOne<ARCameraBackground>();
                RequireOne<AROcclusionManager>();
                var occlusion = UnityEngine.Object.FindAnyObjectByType<AROcclusionManager>(FindObjectsInactive.Include);
                if (occlusion != null)
                {
                    if (occlusion.GetComponent<ARCameraBackground>() == null)
                        problems.Add($"{name}: AROcclusionManager must be on the AR camera next to ARCameraBackground");
                    if (!occlusion.enabled || occlusion.requestedEnvironmentDepthMode == UnityEngine.XR.ARSubsystems.EnvironmentDepthMode.Disabled)
                        problems.Add($"{name}: AROcclusionManager must be enabled with environment depth requested");
                    var background = occlusion.GetComponent<ARCameraBackground>();
                    if (background != null && (!background.useCustomMaterial || background.customMaterial == null ||
                                               background.customMaterial.shader == null ||
                                               background.customMaterial.shader.name != SetupPaths.ARBackgroundShader))
                        problems.Add($"{name}: ARCameraBackground must use the occlusion-margin material ({SetupPaths.ARBackgroundShader})");
                    var statusProvider = UnityEngine.Object.FindAnyObjectByType<ARSessionStatusProvider>(FindObjectsInactive.Include);
                    var iosMaterial = statusProvider != null
                        ? new SerializedObject(statusProvider).FindProperty("m_IOSBackgroundMaterial").objectReferenceValue as Material
                        : null;
                    if (iosMaterial == null || iosMaterial.shader == null || iosMaterial.shader.name != SetupPaths.ARKitBackgroundShader)
                        problems.Add($"{name}: ARSessionStatusProvider needs the iOS background material ({SetupPaths.ARKitBackgroundShader})");
                }
                var arCamera = UnityEngine.Object.FindAnyObjectByType<ARCameraManager>(FindObjectsInactive.Include);
                if (arCamera != null && arCamera.GetComponent<ARPoseOrientationCorrector>() == null)
                    problems.Add($"{name}: the AR camera needs an ARPoseOrientationCorrector (ARKit pose orientation fix)");
                var xrOrigin = UnityEngine.Object.FindAnyObjectByType<Unity.XR.CoreUtils.XROrigin>(FindObjectsInactive.Include);
                if (xrOrigin != null && Mathf.Abs(xrOrigin.CameraYOffset) > 1e-4f)
                    problems.Add($"{name}: XROrigin Camera Y Offset must be 0 for handheld AR (is {xrOrigin.CameraYOffset:F4}); otherwise the virtual camera floats above the real one on iOS");
                RequireOne<ARPlaneSurfaceProvider>();
                RequireOne<ARSessionStatusProvider>();
                var planeManager = UnityEngine.Object.FindAnyObjectByType<ARPlaneManager>(FindObjectsInactive.Include);
                if (planeManager != null && planeManager.planePrefab == null)
                    problems.Add($"{name}: ARPlaneManager has no plane prefab");
                if (planeManager != null && planeManager.planePrefab != null &&
                    planeManager.planePrefab.GetComponentsInChildren<Renderer>(true).Length > 0)
                    problems.Add($"{name}: the AR plane prefab must not render anything (scanning without a visible grid)");
                if (planeManager != null && (planeManager.requestedDetectionMode & UnityEngine.XR.ARSubsystems.PlaneDetectionMode.Vertical) == 0)
                    problems.Add($"{name}: plane detection must include vertical planes");

                // LiDAR scene reconstruction: geometry kept, visualisation hidden, meshing started by the scan.
                RequireOne<ARMeshManager>();
                RequireOne<LiDARSceneScanner>();
                var meshManager = UnityEngine.Object.FindAnyObjectByType<ARMeshManager>(FindObjectsInactive.Include);
                if (meshManager != null)
                {
                    if (meshManager.GetComponentInParent<Unity.XR.CoreUtils.XROrigin>(true) == null)
                        problems.Add($"{name}: ARMeshManager must be a child of the XR Origin");
                    if (meshManager.enabled)
                        problems.Add($"{name}: ARMeshManager must start disabled (LiDARSceneScanner enables it automatically once a meshing subsystem exists)");
                    var chunk = meshManager.meshPrefab;
                    if (chunk == null)
                        problems.Add($"{name}: ARMeshManager has no mesh prefab");
                    else
                    {
                        if (chunk.GetComponent<MeshCollider>() == null)
                            problems.Add($"{name}: the LiDAR mesh prefab needs a MeshCollider (raycasts on the scan mesh)");
                        if (chunk.gameObject.layer != SetupPaths.ScanMeshLayer)
                            problems.Add($"{name}: the LiDAR mesh prefab must be on the {SetupPaths.ScanMeshLayerName} layer");
                        foreach (var chunkRenderer in chunk.GetComponentsInChildren<Renderer>(true))
                        {
                            if (chunkRenderer.enabled)
                                problems.Add($"{name}: the LiDAR mesh must be hidden by default ('{chunkRenderer.name}' renderer enabled)");
                        }
                    }
                }

                var arSurfaces = UnityEngine.Object.FindAnyObjectByType<ARPlaneSurfaceProvider>(FindObjectsInactive.Include);
                if (arSurfaces != null && (new SerializedObject(arSurfaces).FindProperty("m_SceneMeshMask").intValue & (1 << SetupPaths.ScanMeshLayer)) == 0)
                    problems.Add($"{name}: ARPlaneSurfaceProvider must raycast the {SetupPaths.ScanMeshLayerName} layer");
                var furnitureMask = UnityEngine.Object.FindAnyObjectByType<InteractionController>(FindObjectsInactive.Include);
                if (furnitureMask != null && (new SerializedObject(furnitureMask).FindProperty("m_FurnitureMask").intValue & (1 << SetupPaths.ScanMeshLayer)) != 0)
                    problems.Add($"{name}: furniture picking must ignore the {SetupPaths.ScanMeshLayerName} layer");

                var arHud = UnityEngine.Object.FindAnyObjectByType<ARInteriorHUD>(FindObjectsInactive.Include);
                if (arHud != null)
                {
                    var serializedArHud = new SerializedObject(arHud);
                    foreach (var field in new[] { "m_Scanner", "m_ScanPreviewButton", "m_MethodButton", "m_RoomButton" })
                    {
                        if (serializedArHud.FindProperty(field).objectReferenceValue == null)
                            problems.Add($"{name}: ARInteriorHUD.{field} must be assigned in the AR scene");
                    }
                }
            }
            else
            {
                RequireOne<PhysicsSurfaceProvider>();
                RequireOne<DemoStatusProvider>();
            }

            // Every serialized object reference on project components must be assigned.
            foreach (var behaviour in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include))
            {
                if (behaviour == null || behaviour.GetType().Namespace == null || !behaviour.GetType().Namespace.StartsWith("ARInterior"))
                    continue;
                var serialized = new SerializedObject(behaviour);
                var property = serialized.GetIterator();
                while (property.NextVisible(true))
                {
                    if (property.propertyType != SerializedPropertyType.ObjectReference || OptionalReferences.Contains(property.name))
                        continue;
                    // Icon-only round buttons (Measure-style bottom bar) have no caption: allowed when an icon is set.
                    if (behaviour is HudButton && property.name == "m_Label" &&
                        serialized.FindProperty("m_Icon").objectReferenceValue != null)
                        continue;
                    if (property.objectReferenceValue == null)
                        problems.Add($"{name}: {behaviour.GetType().Name} on '{behaviour.name}' has an empty reference '{property.propertyPath}'");
                }
            }

            // No decorative buttons: every Button must be one the HUD binds.
            var hud = UnityEngine.Object.FindAnyObjectByType<ARInteriorHUD>(FindObjectsInactive.Include);
            if (hud != null)
            {
                var referenced = new HashSet<Button>();
                var serializedHud = new SerializedObject(hud);
                var iterator = serializedHud.GetIterator();
                while (iterator.NextVisible(true))
                {
                    if (iterator.propertyType != SerializedPropertyType.ObjectReference || iterator.objectReferenceValue == null)
                        continue;
                    if (iterator.objectReferenceValue is HudButton hudButton && hudButton.Button != null)
                        referenced.Add(hudButton.Button);
                    if (iterator.objectReferenceValue is CatalogItemView card && card.Button != null)
                        referenced.Add(card.Button);
                    // Plain Buttons the HUD references directly (e.g. the catalogue sheet's dimming backdrop).
                    if (iterator.objectReferenceValue is Button directButton)
                        referenced.Add(directButton);
                }

                foreach (var button in hud.GetComponentsInChildren<Button>(true))
                {
                    if (!referenced.Contains(button))
                        problems.Add($"{name}: button '{button.name}' is not connected to the HUD");
                }
            }
        }

        static bool Approximately(Color a, Color b) =>
            Mathf.Abs(a.r - b.r) < 0.01f && Mathf.Abs(a.g - b.g) < 0.01f && Mathf.Abs(a.b - b.b) < 0.01f;
    }
}
