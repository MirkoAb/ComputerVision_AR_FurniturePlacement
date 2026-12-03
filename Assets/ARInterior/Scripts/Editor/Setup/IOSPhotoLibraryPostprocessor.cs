using System.IO;
using UnityEditor;
using UnityEditor.Callbacks;
#if UNITY_IOS
using UnityEditor.iOS.Xcode;
#endif

namespace ARInterior.EditorTools.Setup
{
    /// <summary>
    /// iOS build post-processing for the photo shutter: adds NSPhotoLibraryAddUsageDescription to Info.plist (iOS
    /// terminates an app that saves to Photos without it) and links Photos.framework for the native plugin.
    /// </summary>
    public static class IOSPhotoLibraryPostprocessor
    {
        public const string PhotoLibraryAddUsageKey = "NSPhotoLibraryAddUsageDescription";
        public const string PhotoLibraryAddUsageDescription =
            "Photos you take of your furnished room are saved to your photo library.";
        public const string NativePluginPath = "Assets/Plugins/iOS/ARInteriorPhotos.mm";

        [PostProcessBuild(100)]
        public static void OnPostprocessBuild(BuildTarget target, string pathToBuiltProject)
        {
            if (target != BuildTarget.iOS)
                return;
#if UNITY_IOS
            var plistPath = Path.Combine(pathToBuiltProject, "Info.plist");
            var plist = new PlistDocument();
            plist.ReadFromFile(plistPath);
            plist.root.SetString(PhotoLibraryAddUsageKey, PhotoLibraryAddUsageDescription);
            plist.WriteToFile(plistPath);

            var projectPath = PBXProject.GetPBXProjectPath(pathToBuiltProject);
            var project = new PBXProject();
            project.ReadFromFile(projectPath);
            project.AddFrameworkToProject(project.GetUnityFrameworkTargetGuid(), "Photos.framework", false);
            project.WriteToFile(projectPath);
#endif
        }
    }
}
