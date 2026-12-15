using System.IO;
using ARInterior.Core;
using UnityEngine;

namespace ARInterior.UI
{
    /// <summary>
    /// Appends placement trials to placement_trials.csv in the app's Documents folder. On iPhone it is copied off with
    /// Xcode → Window → Devices and Simulators → the app → Download Container (AppData/Documents).
    /// </summary>
    public static class PlacementTrialFile
    {
        public const string FileName = "placement_trials.csv";

        public static string FilePath => Path.Combine(Application.persistentDataPath, FileName);

        public static void Append(string csvLine)
        {
            var path = FilePath;
            try
            {
                if (!File.Exists(path))
                    File.WriteAllText(path, PlacementTrial.CsvHeader + "\n");
                File.AppendAllText(path, csvLine + "\n");
            }
            catch (IOException e)
            {
                Debug.LogWarning($"[ARInterior] Could not write {path}: {e.Message}");
            }
            catch (System.UnauthorizedAccessException e)
            {
                Debug.LogWarning($"[ARInterior] Could not write {path}: {e.Message}");
            }
        }
    }
}
