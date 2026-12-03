using System;
using System.Collections;
using System.IO;
using System.Runtime.InteropServices;
using ARInterior.Furniture;
using ARInterior.Interaction;
using UnityEngine;
using UnityEngine.UI;

namespace ARInterior.Capture
{
    /// <summary>
    /// Shutter (like the Measure shutter): saves the final AR frame — camera image plus the placed 3D furniture at
    /// their real positions and scale — without the HUD, the centre circle, the selection outline or the move gizmo.
    ///
    /// The frame is read back from the rendered screen at the end of a frame (Texture2D.ReadPixels of the back buffer), so it is exactly what
    /// the AR camera renders, including depth occlusion. On iOS the JPEG is written to the Photos library through a
    /// small native plugin (Plugins/iOS/ARInteriorPhotos.mm, add-only access, NSPhotoLibraryAddUsageDescription set
    /// by the iOS build post-processor). In the Editor and on other platforms the file is written to
    /// persistentDataPath/Photos and its path is reported.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ARPhotoCapture : MonoBehaviour
    {
        [SerializeField] Canvas m_HudCanvas;
        [SerializeField] PlacementReticle m_Reticle;
        [SerializeField] SelectionManager m_Selection;
        [Tooltip("White flash shown briefly after the shot (on the HUD canvas, not part of the photo).")]
        [SerializeField] Image m_Flash;
        [SerializeField, Range(50, 100)] int m_JpegQuality = 92;
        [SerializeField, Range(0f, 0.5f)] float m_FlashDuration = 0.18f;

        /// <summary>Raised when saving finished: success flag and a short user-facing message.</summary>
        public event Action<bool, string> Completed;

        public bool IsCapturing { get; private set; }
        public string LastSavedPath { get; private set; }
        public int LastPhotoWidth { get; private set; }
        public int LastPhotoHeight { get; private set; }

        public void Configure(Canvas hudCanvas, PlacementReticle reticle, SelectionManager selection, Image flash)
        {
            m_HudCanvas = hudCanvas;
            m_Reticle = reticle;
            m_Selection = selection;
            m_Flash = flash;
        }

        void Awake()
        {
            if (m_HudCanvas == null || m_Reticle == null || m_Selection == null)
                Debug.LogError($"{nameof(ARPhotoCapture)} on '{name}' needs the HUD canvas, the reticle and the selection manager.", this);
            if (m_Flash != null)
                m_Flash.gameObject.SetActive(false);
        }

        /// <summary>Takes a photo of the AR scene. Ignored while a previous photo is still being taken.</summary>
        public void Capture()
        {
            if (IsCapturing || !isActiveAndEnabled)
                return;
            StartCoroutine(CaptureRoutine());
        }

        IEnumerator CaptureRoutine()
        {
            IsCapturing = true;
            var selected = m_Selection != null ? m_Selection.Selected : null;
            byte[] jpeg = null;
            try
            {
                // Hide everything that is not part of the room: HUD, centre circle, outline and gizmo (deselect).
                if (selected != null)
                    m_Selection.Deselect();
                if (m_Reticle != null)
                    m_Reticle.Suppressed = true;
                if (m_HudCanvas != null)
                    m_HudCanvas.enabled = false;

                // One full frame so the reticle/outline changes are applied, then read the next rendered frame.
                yield return null;
                yield return new WaitForEndOfFrame();
                // Read the finished back buffer (camera background + 3D scene, HUD disabled). ReadPixels from the
                // screen at end of frame works on Metal/iOS and needs no extra engine module.
                var texture = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
                var previousTarget = RenderTexture.active;
                RenderTexture.active = null;
                texture.ReadPixels(new Rect(0f, 0f, Screen.width, Screen.height), 0, 0, false);
                texture.Apply(false);
                RenderTexture.active = previousTarget;
                try
                {
                    LastPhotoWidth = texture.width;
                    LastPhotoHeight = texture.height;
                    jpeg = texture.EncodeToJPG(m_JpegQuality);
                }
                finally
                {
                    Destroy(texture);
                }
            }
            finally
            {
                if (m_HudCanvas != null)
                    m_HudCanvas.enabled = true;
                if (m_Reticle != null)
                    m_Reticle.Suppressed = false;
                if (selected != null && !selected.IsBeingDestroyed && m_Selection != null)
                    m_Selection.Select(selected);
                IsCapturing = false;
            }

            if (jpeg == null || jpeg.Length == 0)
            {
                Report(false, "The photo could not be taken");
                yield break;
            }

            if (m_Flash != null)
                StartCoroutine(FlashRoutine());
            Save(jpeg);
        }

        IEnumerator FlashRoutine()
        {
            m_Flash.gameObject.SetActive(true);
            var elapsed = 0f;
            while (elapsed < m_FlashDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                var color = m_Flash.color;
                color.a = 0.6f * (1f - Mathf.Clamp01(elapsed / m_FlashDuration));
                m_Flash.color = color;
                yield return null;
            }

            m_Flash.gameObject.SetActive(false);
        }

        void Save(byte[] jpeg)
        {
#if UNITY_IOS && !UNITY_EDITOR
            ARInterior_SavePhotoToLibrary(jpeg, jpeg.Length, gameObject.name, nameof(OnNativePhotoSaved));
#else
            try
            {
                var folder = Path.Combine(Application.persistentDataPath, "Photos");
                Directory.CreateDirectory(folder);
                var path = Path.Combine(folder, $"ARInterior_{DateTime.Now:yyyyMMdd_HHmmss_fff}.jpg");
                File.WriteAllBytes(path, jpeg);
                LastSavedPath = path;
                Report(true, $"Photo saved ({Path.GetFileName(path)})");
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, this);
                Report(false, "The photo could not be saved");
            }
#endif
        }

        /// <summary>Callback from the iOS plugin (UnitySendMessage): "ok", "denied" or "error:&lt;message&gt;".</summary>
        public void OnNativePhotoSaved(string result)
        {
            if (result == "ok")
                Report(true, "Photo saved to Photos");
            else if (result == "denied")
                Report(false, "Allow photo access in Settings › AR Interior to save photos");
            else
                Report(false, "The photo could not be saved");
            if (result != "ok")
                Debug.LogWarning($"[ARInterior] Saving the photo failed: {result}", this);
        }

        void Report(bool success, string message)
        {
            Debug.Log($"[ARInterior] Photo: {message}", this);
            Completed?.Invoke(success, message);
        }

#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")]
        static extern void ARInterior_SavePhotoToLibrary(byte[] bytes, int length, string gameObjectName, string callbackMethod);
#endif
    }
}
