using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.XR.ARCore;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.ARCore;
using UnityEngine.XR.Management;

namespace ARInterior.EditorTools.Setup
{
    /// <summary>
    /// Layers, player settings for iOS (primary, ARKit + LiDAR) and Android (ARCore), XR Plug-in Management loaders
    /// and the build scene list.
    /// </summary>
    public static class PlatformSetup
    {
        public const AndroidSdkVersions MinimumSdk = AndroidSdkVersions.AndroidApiLevel26;
        const string XRSettingsFolder = "Assets/XR";
        const string XRSettingsAsset = XRSettingsFolder + "/XRGeneralSettingsPerBuildTarget.asset";
        const string ARCoreSettingsAsset = XRSettingsFolder + "/Settings/ARCoreSettings.asset";

        // Referenced by name so the editor assembly does not depend on the ARKit package's assembly layout.
        public const string ARKitLoaderTypeName = "UnityEngine.XR.ARKit.ARKitLoader";
        public const string ARKitLoaderDefine = "UNITY_XR_ARKIT_LOADER_ENABLED";
        public const string MinimumIOSVersion = "16.0";
        public const string Version = "1.5.0";
        public const int BuildNumber = 6;
        public const string CameraUsageDescription =
            "The camera shows your room so you can place virtual furniture in it.";

        public static void ConfigureLayers()
        {
            var tagManager = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset").FirstOrDefault();
            if (tagManager == null)
                throw new System.InvalidOperationException("TagManager.asset could not be loaded.");
            var serialized = new SerializedObject(tagManager);
            var layers = serialized.FindProperty("layers");
            SetLayer(layers, SetupPaths.FurnitureLayer, SetupPaths.FurnitureLayerName);
            SetLayer(layers, SetupPaths.GizmoLayer, SetupPaths.GizmoLayerName);
            SetLayer(layers, SetupPaths.DemoSurfaceLayer, SetupPaths.DemoSurfaceLayerName);
            SetLayer(layers, SetupPaths.ScanMeshLayer, SetupPaths.ScanMeshLayerName);
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        static void SetLayer(SerializedProperty layers, int index, string name)
        {
            var element = layers.GetArrayElementAtIndex(index);
            if (!string.IsNullOrEmpty(element.stringValue) && element.stringValue != name)
                throw new System.InvalidOperationException($"Layer {index} is already used by '{element.stringValue}'.");
            element.stringValue = name;
        }

        public static void ConfigurePlayerSettings()
        {
            PlayerSettings.companyName = SetupPaths.CompanyName;
            PlayerSettings.productName = SetupPaths.ProductName;
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, SetupPaths.ApplicationIdentifier);
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.iOS, SetupPaths.ApplicationIdentifier);
            PlayerSettings.bundleVersion = Version;
            PlayerSettings.Android.bundleVersionCode = BuildNumber;

            // iOS (primary platform since 1.3.0): ARKit, Metal, IL2CPP/ARM64 (Unity defaults), camera permission text.
            PlayerSettings.iOS.buildNumber = BuildNumber.ToString();
            PlayerSettings.iOS.targetOSVersionString = MinimumIOSVersion;
            PlayerSettings.iOS.cameraUsageDescription = CameraUsageDescription;
            PlayerSettings.iOS.targetDevice = iOSTargetDevice.iPhoneAndiPad;
            PlayerSettings.iOS.appleEnableAutomaticSigning = true;
            // Pinned explicitly (these are Unity's iOS defaults): IL2CPP is the only iOS backend, every ARKit device is
            // ARM64, and ARKit's camera background and LiDAR depth need Metal.
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.iOS, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetArchitecture(NamedBuildTarget.iOS, IOSArchitectureARM64);
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.iOS, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.iOS, new[] { GraphicsDeviceType.Metal });
            // Full-screen camera view: the home indicator fades out until the user touches the bottom edge.
            PlayerSettings.iOS.hideHomeButton = true;

            // ARCore (AR Foundation 6.6 on Unity 6000.5+) requires API 26 with OpenGLES3.
            PlayerSettings.Android.minSdkVersion = MinimumSdk;
            PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevelAuto;
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.OpenGLES3 });
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;
            EditorUserBuildSettings.buildAppBundle = false;

            // Input System package only (the HUD and touch router use it exclusively).
            var playerSettings = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset").FirstOrDefault();
            if (playerSettings != null)
            {
                var serialized = new SerializedObject(playerSettings);
                var inputHandler = serialized.FindProperty("activeInputHandler");
                if (inputHandler != null && inputHandler.intValue != 1)
                {
                    inputHandler.intValue = 1;
                    serialized.ApplyModifiedPropertiesWithoutUndo();
                }
            }
        }

        /// <summary>PlayerSettings architecture value for iOS ARM64.</summary>
        public const int IOSArchitectureARM64 = 1;

        /// <summary>
        /// Imports the app icon (1024 px, opaque: iOS rejects icons with alpha) and assigns it as the default icon and
        /// to every iOS icon slot (application, spotlight, settings, notification, store). iOS applies the rounded
        /// mask itself, so the artwork is a full-bleed square.
        /// </summary>
        public static void ConfigureAppIcon()
        {
            AssetDatabase.ImportAsset(SetupPaths.AppIcon, ImportAssetOptions.ForceSynchronousImport);
            var importer = AssetImporter.GetAtPath(SetupPaths.AppIcon) as TextureImporter;
            if (importer == null)
                throw new System.InvalidOperationException($"App icon not found at {SetupPaths.AppIcon}.");
            importer.textureType = TextureImporterType.Default;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.mipmapEnabled = false;
            importer.alphaSource = TextureImporterAlphaSource.None;
            importer.alphaIsTransparency = false;
            importer.sRGBTexture = true;
            importer.maxTextureSize = 1024;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();

            var icon = AssetDatabase.LoadAssetAtPath<Texture2D>(SetupPaths.AppIcon);
            if (icon == null)
                throw new System.InvalidOperationException($"App icon at {SetupPaths.AppIcon} could not be loaded as a texture.");
            PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);
            foreach (var kind in new[] { IconKind.Application, IconKind.Spotlight, IconKind.Settings, IconKind.Notification, IconKind.Store })
            {
                var sizes = PlayerSettings.GetIconSizes(NamedBuildTarget.iOS, kind);
                if (sizes.Length > 0)
                    PlayerSettings.SetIcons(NamedBuildTarget.iOS, Enumerable.Repeat(icon, sizes.Length).ToArray(), kind);
            }
        }

        /// <summary>True when every iOS application icon slot uses the project icon.</summary>
        public static bool HasAppIcon()
        {
            var icons = PlayerSettings.GetIcons(NamedBuildTarget.iOS, IconKind.Application);
            return icons.Length > 0 && icons.All(icon => icon != null && AssetDatabase.GetAssetPath(icon) == SetupPaths.AppIcon);
        }

        public static void ConfigureXR()
        {
            if (!EditorBuildSettings.TryGetConfigObject(XRGeneralSettings.settingsKey, out XRGeneralSettingsPerBuildTarget perTarget) ||
                perTarget == null)
            {
                var guids = AssetDatabase.FindAssets("t:XRGeneralSettingsPerBuildTarget");
                if (guids.Length > 0)
                {
                    perTarget = AssetDatabase.LoadAssetAtPath<XRGeneralSettingsPerBuildTarget>(AssetDatabase.GUIDToAssetPath(guids[0]));
                }
                else
                {
                    AssetUtility.EnsureFolder(XRSettingsFolder);
                    perTarget = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
                    AssetDatabase.CreateAsset(perTarget, XRSettingsAsset);
                }

                EditorBuildSettings.AddConfigObject(XRGeneralSettings.settingsKey, perTarget, true);
            }

            if (!perTarget.HasManagerSettingsForBuildTarget(BuildTargetGroup.Android))
                perTarget.CreateDefaultManagerSettingsForBuildTarget(BuildTargetGroup.Android);

            var general = perTarget.SettingsForBuildTarget(BuildTargetGroup.Android);
            general.InitManagerOnStart = true;
            var manager = general.Manager;
            if (!manager.activeLoaders.Any(loader => loader is ARCoreLoader))
            {
                if (!XRPackageMetadataStore.AssignLoader(manager, typeof(ARCoreLoader).FullName, BuildTargetGroup.Android))
                    throw new System.InvalidOperationException("Could not assign the ARCore loader for Android.");
            }

            EditorUtility.SetDirty(general);
            EditorUtility.SetDirty(manager);
            ConfigureIOSXR(perTarget);
            EditorUtility.SetDirty(perTarget);

            var arcore = ARCoreSettings.currentSettings;
            if (arcore == null)
            {
                arcore = AssetDatabase.LoadAssetAtPath<ARCoreSettings>(ARCoreSettingsAsset);
                if (arcore == null)
                {
                    AssetUtility.EnsureFolder(XRSettingsFolder + "/Settings");
                    arcore = ScriptableObject.CreateInstance<ARCoreSettings>();
                    AssetDatabase.CreateAsset(arcore, ARCoreSettingsAsset);
                }

                ARCoreSettings.currentSettings = arcore;
            }

            // Optional: devices without ARCore can still install the app and use the demo scene.
            arcore.requirement = ARCoreSettings.Requirement.Optional;
            arcore.depth = ARCoreSettings.Requirement.Optional;
            EditorUtility.SetDirty(arcore);
        }

        /// <summary>Enables the Apple ARKit loader for iOS (the package's own settings use their defaults: ARKit optional).</summary>
        public static void ConfigureIOSXR(XRGeneralSettingsPerBuildTarget perTarget)
        {
            if (!perTarget.HasManagerSettingsForBuildTarget(BuildTargetGroup.iOS))
                perTarget.CreateDefaultManagerSettingsForBuildTarget(BuildTargetGroup.iOS);

            var general = perTarget.SettingsForBuildTarget(BuildTargetGroup.iOS);
            general.InitManagerOnStart = true;
            var manager = general.Manager;
            if (!HasLoader(manager, ARKitLoaderTypeName))
            {
                if (!XRPackageMetadataStore.AssignLoader(manager, ARKitLoaderTypeName, BuildTargetGroup.iOS))
                    throw new System.InvalidOperationException("Could not assign the ARKit loader for iOS (is com.unity.xr.arkit installed?).");
            }

            EditorUtility.SetDirty(general);
            EditorUtility.SetDirty(manager);
            EnsureARKitLoaderDefine();
        }

        /// <summary>
        /// The ARKit package adds this iOS scripting define only in the interactive Editor (its LoaderEnabledCheck
        /// returns early in batch mode). Without it the ARKit build processor never runs and excludes libUnityARKit.a
        /// from the Xcode project, so on the iPhone the AR session reports Unsupported. Set it explicitly.
        /// </summary>
        public static void EnsureARKitLoaderDefine()
        {
            var defines = PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.iOS);
            var list = new List<string>(defines.Split(new[] { ';' }, System.StringSplitOptions.RemoveEmptyEntries));
            if (list.Contains(ARKitLoaderDefine))
                return;
            list.Add(ARKitLoaderDefine);
            PlayerSettings.SetScriptingDefineSymbols(NamedBuildTarget.iOS, string.Join(";", list));
        }

        public static bool HasARKitLoaderDefine() =>
            PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.iOS).Split(';').Contains(ARKitLoaderDefine);

        static bool HasLoader(XRManagerSettings manager, string typeName) =>
            manager != null && manager.activeLoaders.Any(loader => loader != null && loader.GetType().FullName == typeName);

        public static bool IsARKitAssignedForIOS()
        {
            var general = XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(BuildTargetGroup.iOS);
            return general != null && HasLoader(general.Manager, ARKitLoaderTypeName);
        }

        public static bool IsARCoreAssignedForAndroid()
        {
            var general = XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(BuildTargetGroup.Android);
            return general != null && general.Manager != null && general.Manager.activeLoaders.Any(l => l is ARCoreLoader);
        }

        public static void ConfigureBuildScenes()
        {
            var scenes = new List<EditorBuildSettingsScene>
            {
                new EditorBuildSettingsScene(SetupPaths.MainScene, true),
                new EditorBuildSettingsScene(SetupPaths.DemoScene, true)
            };
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
