using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace ARInterior.EditorTools.Setup
{
    /// <summary>
    /// Builds the iOS Xcode project (ARKit, Metal, IL2CPP ARM64) after validating the project. Xcode then signs the
    /// app and installs it on the iPhone (Unity cannot do that step).
    /// Batch: Unity -batchmode -projectPath P -buildTarget iOS -executeMethod ARInterior.EditorTools.Setup.IOSBuilder.BuildXcodeBatch
    /// </summary>
    public static class IOSBuilder
    {
        [MenuItem("AR Interior/5. Build iOS Xcode project", priority = 4)]
        public static void BuildXcodeMenu()
        {
            var report = BuildXcodeProject();
            EditorUtility.DisplayDialog("AR Interior Design",
                report != null && report.summary.result == BuildResult.Succeeded
                    ? $"Xcode project built: {SetupPaths.XcodeProjectPath}\nOpen Unity-iPhone.xcodeproj, choose your team, connect the iPhone and press Run."
                    : "The iOS build failed. See the Console.", "OK");
        }

        public static void BuildXcodeBatch()
        {
            var exitCode = 1;
            try
            {
                var report = BuildXcodeProject();
                exitCode = report != null && report.summary.result == BuildResult.Succeeded ? 0 : 3;
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }

            EditorApplication.Exit(exitCode);
        }

        public static BuildReport BuildXcodeProject()
        {
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.iOS, BuildTarget.iOS))
            {
                Debug.LogError("[ARInterior] iOS Build Support is not installed for this Unity version. " +
                               "Unity Hub → Installs → 6000.6.5f1 → Add modules → iOS Build Support.");
                return null;
            }

            var problems = ProjectValidator.Validate();
            ProjectValidator.LogReport(problems);
            if (problems.Count > 0)
            {
                Debug.LogError("[ARInterior] Build aborted: fix the validation problems first.");
                return null;
            }

            var output = Path.GetFullPath(Path.Combine(Application.dataPath, "..", SetupPaths.XcodeProjectPath));
            Directory.CreateDirectory(output);

            var options = new BuildPlayerOptions
            {
                scenes = new[] { SetupPaths.MainScene, SetupPaths.DemoScene },
                locationPathName = output,
                target = BuildTarget.iOS,
                targetGroup = BuildTargetGroup.iOS,
                // Replace (not append) so stale native files from older ARKit versions never linger.
                options = BuildOptions.None
            };

            var report = BuildPipeline.BuildPlayer(options);
            var summary = report.summary;
            Debug.Log($"[ARInterior] iOS build result: {summary.result}, errors: {summary.totalErrors}, warnings: {summary.totalWarnings}, " +
                      $"time: {summary.totalTime}, output: {summary.outputPath}");
            if (summary.result == BuildResult.Succeeded)
            {
                var project = Path.Combine(output, "Unity-iPhone.xcodeproj");
                if (!Directory.Exists(project))
                    Debug.LogError($"[ARInterior] Build reported success but the Xcode project is missing: {project}");
                else
                    Debug.Log($"[ARInterior] Xcode project OK: {project}");
            }

            return report;
        }
    }
}
