using System.Collections;
using System.Collections.Generic;
using ARInterior.Core;
using ARInterior.Furniture;
using ARInterior.Interaction;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace ARInterior.UI
{
    /// <summary>
    /// Binds the mobile HUD to the interaction systems. Every button is wired here at runtime and recorded
    /// in <see cref="BoundButtons"/> so automated tests can prove no control is decorative.
    /// </summary>
    public sealed class ARInteriorHUD : MonoBehaviour
    {
        static readonly Color k_Ready = new Color32(0x34, 0xC7, 0x59, 0xFF);
        static readonly Color k_Busy = new Color32(0xFF, 0xB0, 0x00, 0xFF);
        static readonly Color k_Limited = new Color32(0xFF, 0x8C, 0x00, 0xFF);
        static readonly Color k_Error = new Color32(0xFF, 0x45, 0x3A, 0xFF);

        [Header("Systems")]
        [SerializeField] InteractionController m_Interaction;

        [Header("Status")]
        [SerializeField] TMP_Text m_StatusLabel;
        [SerializeField] Image m_StatusDot;
        [SerializeField] TMP_Text m_SelectionLabel;
        [SerializeField] GameObject m_GuidancePanel;
        [Header("Diagnostics")]
        [SerializeField] HudButton m_DiagnosticsButton;
        [SerializeField] GameObject m_DiagnosticsPanel;
        [SerializeField] TMP_Text m_DiagnosticsLabel;
        [SerializeField] HudButton m_DepthSmoothingButton;
        [SerializeField] HudButton m_OcclusionMarginButton;
        [SerializeField] HudButton m_OcclusionSourceButton;
        [SerializeField, Range(0.1f, 2f)] float m_DiagnosticsRefreshInterval = 0.25f;
        [SerializeField] TMP_Text m_GuidanceLabel;

        [Header("Tools")]
        [SerializeField] HudButton m_SelectTool;
        [SerializeField] HudButton m_MoveTool;
        [SerializeField] HudButton m_RotateTool;
        [SerializeField] HudButton m_ScaleTool;
        [SerializeField] HudButton m_DeleteTool;

        [Header("Tool options")]
        [SerializeField] GameObject m_MoveOptions;
        [Tooltip("Indexed by MoveConstraint: Surface, X, Y, Z.")]
        [SerializeField] HudButton[] m_MoveConstraintButtons = new HudButton[0];
        [SerializeField] GameObject m_RotateOptions;
        [Tooltip("Indexed by TransformAxis: X, Y, Z.")]
        [SerializeField] HudButton[] m_RotationAxisButtons = new HudButton[0];
        [SerializeField] HudButton m_SnapButton;
        [SerializeField] GameObject m_ScaleOptions;
        [SerializeField] TMP_Text m_ScaleLabel;
        [SerializeField] HudButton m_ResetScaleButton;

        [Header("Catalogue")]
        [SerializeField] CatalogItemView[] m_CatalogItems = new CatalogItemView[0];
        [Tooltip("The \"Add Furniture\" sheet (hidden until the + button is tapped).")]
        [SerializeField] GameObject m_CatalogSheet;
        [SerializeField] HudButton m_OpenCatalogButton;
        [SerializeField] HudButton m_CloseCatalogButton;
        [Tooltip("Dimmed area behind the sheet; tapping it closes the sheet.")]
        [SerializeField] Button m_CatalogBackdropButton;

        [Header("Scene switching")]
        [SerializeField] HudButton m_SwitchSceneButton;
        [SerializeField] string m_AlternateSceneName = string.Empty;

        [Header("Scan (AR scene only; empty in the demo scene)")]
        [SerializeField] TMP_Text m_TitleLabel;
        [SerializeField] SceneScanProvider m_Scanner;
        [SerializeField] GameObject m_StartScreen;
        [SerializeField] CanvasGroup m_StartScreenGroup;
        [SerializeField] HudButton m_StartScanButton;
        [SerializeField] TMP_Text m_StartCapabilityLabel;
        [SerializeField] HudButton m_ScanControlButton;
        [SerializeField] HudButton m_ScanPreviewButton;
        [SerializeField, Range(0f, 1f)] float m_StartFadeDuration = 0.3f;

        const string DefaultTitle = "AR Interior Design";

        readonly HashSet<Button> m_BoundButtons = new HashSet<Button>();
        SelectionManager m_Selection;
        PlacementController m_Placement;
        TransformController m_Transformer;
        ExperienceStatusProvider m_Status;
        bool m_IsValid;
        bool m_GuidanceShowsMessage;
        readonly System.Text.StringBuilder m_DiagnosticsText = new System.Text.StringBuilder(512);
        float m_NextDiagnosticsRefresh;

        public bool DiagnosticsVisible => m_DiagnosticsPanel != null && m_DiagnosticsPanel.activeSelf;
        public bool CatalogVisible => m_CatalogSheet != null && m_CatalogSheet.activeSelf;
        bool m_IsLoadingScene;

        /// <summary>Every button that received a runtime listener from this HUD.</summary>
        public IReadOnlyCollection<Button> BoundButtons => m_BoundButtons;

        public string AlternateSceneName => m_AlternateSceneName;

        public SceneScanProvider Scanner => m_Scanner;

        /// <summary>True while the start screen covers the camera view (AR scene, before the scan starts).</summary>
        public bool StartScreenVisible => m_StartScreen != null && m_StartScreen.activeSelf &&
                                          (m_StartScreenGroup == null || m_StartScreenGroup.blocksRaycasts);

        void Awake()
        {
            if (m_Interaction == null)
            {
                Debug.LogError($"{nameof(ARInteriorHUD)} on '{name}' has no InteractionController.", this);
                return;
            }

            m_Selection = m_Interaction.Selection;
            m_Placement = m_Interaction.Placement;
            m_Transformer = m_Interaction.Transformer;
            m_Status = m_Interaction.StatusProvider;
            m_IsValid = m_Selection != null && m_Placement != null && m_Transformer != null && m_Status != null;
            if (!m_IsValid)
            {
                Debug.LogError($"{nameof(ARInteriorHUD)}: the InteractionController is not fully configured.", this);
                return;
            }

            BindButtons();
            if (m_StartScreen != null)
                m_StartScreen.SetActive(m_Scanner != null);
        }

        void OnEnable()
        {
            if (!m_IsValid)
                return;
            m_Status.StatusChanged += OnStatusChanged;
            m_Selection.SelectionChanged += OnSelectionChanged;
            m_Placement.ArmedItemChanged += OnArmedItemChanged;
            m_Placement.ItemPlaced += OnPlacedItemsChanged;
            m_Placement.ItemRemoved += OnPlacedItemsChanged;
            m_Interaction.ModeChanged += OnModeChanged;
            m_Interaction.SettingsChanged += RefreshTools;
            m_Interaction.MessageShown += OnMessageShown;
            m_Transformer.TransformChanged += OnTransformChanged;
            if (m_Scanner != null)
                m_Scanner.ScanStateChanged += RefreshScan;
            RefreshAll();
        }

        void OnDisable()
        {
            if (!m_IsValid)
                return;
            m_Status.StatusChanged -= OnStatusChanged;
            m_Selection.SelectionChanged -= OnSelectionChanged;
            m_Placement.ArmedItemChanged -= OnArmedItemChanged;
            m_Placement.ItemPlaced -= OnPlacedItemsChanged;
            m_Placement.ItemRemoved -= OnPlacedItemsChanged;
            m_Interaction.ModeChanged -= OnModeChanged;
            m_Interaction.SettingsChanged -= RefreshTools;
            m_Interaction.MessageShown -= OnMessageShown;
            m_Transformer.TransformChanged -= OnTransformChanged;
            if (m_Scanner != null)
                m_Scanner.ScanStateChanged -= RefreshScan;
        }

        void OnDestroy()
        {
            foreach (var button in m_BoundButtons)
            {
                if (button != null)
                    button.onClick.RemoveAllListeners();
            }

            m_BoundButtons.Clear();
        }

        void Update()
        {
            // Only work done per frame: drop an expired feedback message from the banner.
            if (m_GuidanceShowsMessage && m_Interaction.ActiveMessage == null)
                RefreshGuidance();
            if (DiagnosticsVisible && Time.unscaledTime >= m_NextDiagnosticsRefresh)
                RefreshDiagnostics();
        }

        // ------------------------------------------------------------------ binding

        void BindButtons()
        {
            Bind(m_SelectTool, () => m_Interaction.SetMode(InteractionMode.Select));
            Bind(m_MoveTool, () => m_Interaction.SetMode(InteractionMode.Move));
            Bind(m_RotateTool, () => m_Interaction.SetMode(InteractionMode.Rotate));
            Bind(m_ScaleTool, () => m_Interaction.SetMode(InteractionMode.Scale));
            Bind(m_DeleteTool, m_Interaction.DeleteSelected);

            for (var i = 0; i < m_MoveConstraintButtons.Length; i++)
            {
                var constraint = (MoveConstraint)i;
                Bind(m_MoveConstraintButtons[i], () => m_Interaction.SetMoveConstraint(constraint));
            }

            for (var i = 0; i < m_RotationAxisButtons.Length; i++)
            {
                var axis = (TransformAxis)i;
                Bind(m_RotationAxisButtons[i], () => m_Interaction.SetRotationAxis(axis));
            }

            Bind(m_SnapButton, () => m_Interaction.SetSnapRotation(!m_Interaction.SnapRotation));
            Bind(m_ResetScaleButton, m_Interaction.ResetSelectedScale);
            Bind(m_OpenCatalogButton, OpenCatalog);
            Bind(m_CloseCatalogButton, CloseCatalog);
            if (m_CatalogBackdropButton != null)
            {
                m_CatalogBackdropButton.onClick.AddListener(CloseCatalog);
                m_BoundButtons.Add(m_CatalogBackdropButton);
            }
            else
            {
                Debug.LogWarning($"{nameof(ARInteriorHUD)}: the catalogue backdrop button reference is missing.", this);
            }
            if (m_CatalogSheet != null)
                m_CatalogSheet.SetActive(false);
            Bind(m_SwitchSceneButton, SwitchScene);
            Bind(m_DiagnosticsButton, ToggleDiagnostics);
            Bind(m_DepthSmoothingButton, ToggleDepthSmoothing);
            Bind(m_OcclusionMarginButton, ToggleOcclusionMargin);
            Bind(m_OcclusionSourceButton, ToggleOcclusionSource);
            if (m_Scanner != null)
            {
                Bind(m_StartScanButton, StartScan);
                Bind(m_ScanControlButton, ToggleScan);
                Bind(m_ScanPreviewButton, ToggleScanPreview);
            }
            if (m_DiagnosticsPanel != null)
                m_DiagnosticsPanel.SetActive(false);

            foreach (var item in m_CatalogItems)
            {
                if (item == null || item.Button == null)
                    continue;
                var definition = item.Definition;
                item.Button.onClick.AddListener(() => OnCatalogItemClicked(definition));
                m_BoundButtons.Add(item.Button);
            }
        }

        void Bind(HudButton hudButton, UnityEngine.Events.UnityAction action)
        {
            if (hudButton == null || hudButton.Button == null)
            {
                Debug.LogWarning($"{nameof(ARInteriorHUD)}: a HUD button reference is missing.", this);
                return;
            }

            hudButton.Button.onClick.AddListener(action);
            m_BoundButtons.Add(hudButton.Button);
        }

        void OnCatalogItemClicked(FurnitureDefinition definition)
        {
            if (definition == null)
                return;
            m_Placement.Arm(definition);
            if (m_Placement.IsArmed && m_Selection.HasSelection)
                m_Selection.Deselect();
            // Picking a model dismisses the sheet so the next tap reaches the floor.
            if (m_Placement.IsArmed)
                CloseCatalog();
        }

        /// <summary>Shows the "Add Furniture" sheet.</summary>
        public void OpenCatalog()
        {
            if (m_CatalogSheet == null)
                return;
            m_CatalogSheet.SetActive(true);
            RefreshCatalog();
        }

        /// <summary>Hides the "Add Furniture" sheet.</summary>
        public void CloseCatalog()
        {
            if (m_CatalogSheet != null)
                m_CatalogSheet.SetActive(false);
        }

        /// <summary>Shows or hides the diagnostics panel (session, tracking, planes, anchors, depth, occlusion).</summary>
        public void ToggleDiagnostics()
        {
            if (m_DiagnosticsPanel == null)
                return;
            var visible = !m_DiagnosticsPanel.activeSelf;
            m_DiagnosticsPanel.SetActive(visible);
            if (m_DiagnosticsButton != null)
                m_DiagnosticsButton.SetActive(visible);
            if (visible)
                RefreshDiagnostics();
        }

        // ------------------------------------------------------------------ scan

        /// <summary>Start button: starts the room scan and fades the start screen out.</summary>
        public void StartScan()
        {
            if (!m_IsValid || m_Scanner == null)
                return;
            if (m_Scanner.Phase == ScanPhase.Unavailable)
            {
                m_Interaction.ShowMessage("AR is not available on this device. Try the demo room.");
                return;
            }

            m_Scanner.BeginScan();
            HideStartScreen();
            RefreshScan();
        }

        /// <summary>Finish / Resume button.</summary>
        public void ToggleScan()
        {
            if (!m_IsValid || m_Scanner == null)
                return;
            switch (m_Scanner.Phase)
            {
                case ScanPhase.Scanning:
                    if (m_Scanner.FinishScan())
                        m_Interaction.ShowMessage("Finishing the scan…");
                    break;
                case ScanPhase.Completed:
                    if (m_Scanner.ResumeScan())
                        m_Interaction.ShowMessage("Scanning resumed");
                    break;
                case ScanPhase.TrackingLost:
                    m_Interaction.ShowMessage("Wait until tracking recovers, then finish the scan");
                    break;
                default:
                    m_Interaction.ShowMessage("Please wait…");
                    break;
            }

            RefreshScan();
        }

        /// <summary>Developer check that LiDAR geometry exists: shows the normally hidden scan mesh.</summary>
        public void ToggleScanPreview()
        {
            if (!m_IsValid)
                return;
            if (m_Scanner == null || !m_Scanner.TryToggleGeometryPreview(out var visible))
            {
                m_Interaction.ShowMessage("The scan mesh preview needs an iPhone with LiDAR");
                return;
            }

            if (m_ScanPreviewButton != null)
            {
                m_ScanPreviewButton.SetLabel(visible ? "Mesh: shown" : "Mesh: hidden");
                m_ScanPreviewButton.SetActive(visible);
            }

            m_Interaction.ShowMessage(visible ? "Scan mesh preview on (diagnostics only)" : "Scan mesh hidden");
            RefreshDiagnostics();
        }

        void HideStartScreen()
        {
            if (m_StartScreen == null || !m_StartScreen.activeSelf)
                return;
            if (m_StartScreenGroup != null && m_StartFadeDuration > 0f && isActiveAndEnabled)
                StartCoroutine(FadeOutStartScreen());
            else
                m_StartScreen.SetActive(false);
        }

        IEnumerator FadeOutStartScreen()
        {
            // Touches pass through immediately; only the visual fades.
            m_StartScreenGroup.interactable = false;
            m_StartScreenGroup.blocksRaycasts = false;
            var elapsed = 0f;
            while (elapsed < m_StartFadeDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                m_StartScreenGroup.alpha = 1f - Mathf.SmoothStep(0f, 1f, elapsed / m_StartFadeDuration);
                yield return null;
            }

            m_StartScreen.SetActive(false);
            m_StartScreenGroup.alpha = 1f;
            m_StartScreenGroup.interactable = true;
            m_StartScreenGroup.blocksRaycasts = true;
        }

        void RefreshScan()
        {
            var phase = m_Scanner != null ? m_Scanner.Phase : ScanPhase.Idle;
            var capability = m_Scanner != null ? m_Scanner.Capability : ScanCapability.Checking;
            if (m_TitleLabel != null)
                m_TitleLabel.text = m_Scanner != null && phase != ScanPhase.Idle
                    ? ScanStatusText.Title(phase, capability)
                    : DefaultTitle;
            if (m_Scanner == null)
                return;

            if (m_StartCapabilityLabel != null)
                m_StartCapabilityLabel.text = ScanStatusText.StartDescription(
                    phase == ScanPhase.Unavailable ? ScanCapability.Unsupported : capability);
            m_StartScanButton?.SetInteractable(phase != ScanPhase.Unavailable);

            if (m_ScanControlButton != null)
            {
                var label = ScanStatusText.ControlLabel(phase);
                m_ScanControlButton.gameObject.SetActive(label != null);
                if (label != null)
                {
                    m_ScanControlButton.SetLabel(label);
                    m_ScanControlButton.SetInteractable(ScanStatusText.ControlInteractable(phase));
                    m_ScanControlButton.SetActive(phase == ScanPhase.Scanning);
                }
            }
        }

        /// <summary>A/B test for hand occlusion: smoothed depth is stable but slow to show moving objects.</summary>
        public void ToggleDepthSmoothing()
        {
            if (!m_IsValid)
                return;
            if (!m_Status.TryToggleDepthSmoothing(out var enabled))
            {
                m_Interaction.ShowMessage("Depth smoothing can only be changed in AR mode on a device with depth");
                return;
            }

            if (m_DepthSmoothingButton != null)
            {
                m_DepthSmoothingButton.SetLabel(enabled ? "Smoothing: on" : "Smoothing: off");
                m_DepthSmoothingButton.SetActive(!enabled);
            }

            m_Interaction.ShowMessage(enabled ? "Depth smoothing on (stable, slower)" : "Depth smoothing off (raw, faster, more holes)");
            RefreshDiagnostics();
        }

        public void ToggleOcclusionSource()
        {
            if (!m_IsValid)
                return;
            if (!m_Status.TryToggleOcclusionSource(out var label))
            {
                m_Interaction.ShowMessage("People occlusion needs AR mode on an iPhone with ARKit people segmentation");
                return;
            }

            if (m_OcclusionSourceButton != null)
            {
                m_OcclusionSourceButton.SetLabel($"Source: {label}");
                m_OcclusionSourceButton.SetActive(label == "People");
            }

            m_Interaction.ShowMessage(label == "People"
                ? "People occlusion: hands and bodies hide furniture (sharp edges)"
                : "Depth occlusion: LiDAR depth (+ people mask on iPhone) hides furniture behind real objects");
            RefreshDiagnostics();
        }

        public void ToggleOcclusionMargin()
        {
            if (!m_IsValid)
                return;
            if (!m_Status.TryToggleOcclusionMargin(out var enabled))
            {
                m_Interaction.ShowMessage("The occlusion margin is available in AR mode only");
                return;
            }

            if (m_OcclusionMarginButton != null)
            {
                m_OcclusionMarginButton.SetLabel(enabled ? "Margin: on" : "Margin: off");
                m_OcclusionMarginButton.SetActive(!enabled);
            }

            m_Interaction.ShowMessage(enabled ? "Occlusion margin on (no floor holes)" : "Occlusion margin off (raw depth test)");
            RefreshDiagnostics();
        }

        void RefreshDiagnostics()
        {
            m_NextDiagnosticsRefresh = Time.unscaledTime + m_DiagnosticsRefreshInterval;
            if (m_DiagnosticsLabel == null || !m_IsValid)
                return;
            m_DiagnosticsText.Clear();
            m_Status.AppendDiagnostics(m_DiagnosticsText);
            if (m_Scanner != null)
                m_Scanner.AppendDiagnostics(m_DiagnosticsText);
            var surfaces = m_Interaction.Surfaces;
            if (surfaces != null)
                surfaces.AppendDiagnostics(m_DiagnosticsText);
            m_DiagnosticsText.Append("Placed items: ").Append(m_Placement.PlacedCount);
            m_DiagnosticsText.Append(" · FPS ").Append(Mathf.RoundToInt(1f / Mathf.Max(Time.smoothDeltaTime, 1e-4f)));
            m_DiagnosticsLabel.SetText(m_DiagnosticsText);
        }

        void SwitchScene()
        {
            if (m_IsLoadingScene)
                return;
            if (string.IsNullOrEmpty(m_AlternateSceneName) || !Application.CanStreamedLevelBeLoaded(m_AlternateSceneName))
            {
                m_Interaction.ShowMessage("The other scene is not included in this build");
                return;
            }

            m_IsLoadingScene = true;
            SceneManager.LoadSceneAsync(m_AlternateSceneName, LoadSceneMode.Single);
        }

        // ------------------------------------------------------------------ event handlers

        void OnStatusChanged(ExperienceStatus status)
        {
            RefreshStatus();
            RefreshGuidance();
        }

        void OnSelectionChanged(PlacedFurniture selected)
        {
            RefreshSelection();
            RefreshTools();
            RefreshGuidance();
        }

        void OnArmedItemChanged(FurnitureDefinition armed)
        {
            RefreshCatalog();
            RefreshGuidance();
        }

        void OnPlacedItemsChanged(PlacedFurniture item) => RefreshGuidance();

        void OnModeChanged(InteractionMode mode)
        {
            RefreshTools();
            RefreshGuidance();
        }

        void OnMessageShown(string message) => RefreshGuidance();

        void OnTransformChanged(PlacedFurniture item)
        {
            if (item == m_Selection.Selected)
                RefreshSelection();
        }

        // ------------------------------------------------------------------ refresh

        void RefreshAll()
        {
            RefreshStatus();
            RefreshSelection();
            RefreshTools();
            RefreshCatalog();
            RefreshGuidance();
            RefreshScan();
        }

        void RefreshStatus()
        {
            var status = m_Status.Current;
            if (m_StatusLabel != null)
                m_StatusLabel.text = status.Headline;
            if (m_StatusDot != null)
                m_StatusDot.color = StatusColor(status.State);
            if (m_SwitchSceneButton != null)
                m_SwitchSceneButton.SetActive(status.State == ExperienceState.Unsupported);
        }

        void RefreshSelection()
        {
            var selected = m_Selection.Selected;
            var scaleText = selected != null ? $"{selected.UniformScale * 100f:0}%" : "—";
            if (m_SelectionLabel != null)
                m_SelectionLabel.text = selected != null
                    ? $"{selected.DisplayName} · {scaleText}"
                    : "Nothing Selected";
            if (m_ScaleLabel != null)
                m_ScaleLabel.text = $"Size {scaleText}";
        }

        void RefreshTools()
        {
            var mode = m_Interaction.Mode;
            m_SelectTool?.SetActive(mode == InteractionMode.Select);
            m_MoveTool?.SetActive(mode == InteractionMode.Move);
            m_RotateTool?.SetActive(mode == InteractionMode.Rotate);
            m_ScaleTool?.SetActive(mode == InteractionMode.Scale);

            var hasSelection = m_Selection.HasSelection;
            m_DeleteTool?.SetInteractable(hasSelection);
            m_ResetScaleButton?.SetInteractable(hasSelection);

            if (m_MoveOptions != null)
                m_MoveOptions.SetActive(mode == InteractionMode.Move);
            if (m_RotateOptions != null)
                m_RotateOptions.SetActive(mode == InteractionMode.Rotate);
            if (m_ScaleOptions != null)
                m_ScaleOptions.SetActive(mode == InteractionMode.Scale);

            for (var i = 0; i < m_MoveConstraintButtons.Length; i++)
                m_MoveConstraintButtons[i]?.SetActive((int)m_Interaction.MoveConstraint == i);
            for (var i = 0; i < m_RotationAxisButtons.Length; i++)
                m_RotationAxisButtons[i]?.SetActive((int)m_Interaction.RotationAxis == i);

            if (m_SnapButton != null)
            {
                var snap = m_Interaction.SnapRotation;
                m_SnapButton.SetActive(snap);
                m_SnapButton.SetLabel(snap ? "Snap 15° On" : "Snap 15° Off");
            }
        }

        void RefreshCatalog()
        {
            var armed = m_Placement.ArmedItem;
            foreach (var item in m_CatalogItems)
            {
                if (item != null)
                    item.SetArmed(armed != null && item.Definition == armed);
            }
        }

        void RefreshGuidance()
        {
            var message = m_Interaction.ActiveMessage;
            m_GuidanceShowsMessage = message != null;
            var text = GuidanceComposer.Compose(m_Status.Current, m_Placement.ArmedItem?.DisplayName,
                m_Selection.HasSelection, m_Placement.PlacedCount, m_Interaction.Mode, message);
            if (m_GuidanceLabel != null)
                m_GuidanceLabel.text = text;
            if (m_GuidancePanel != null)
                m_GuidancePanel.SetActive(!string.IsNullOrEmpty(text));
        }

        static Color StatusColor(ExperienceState state)
        {
            switch (state)
            {
                case ExperienceState.Ready:
                case ExperienceState.Demo:
                    return k_Ready;
                case ExperienceState.TrackingLimited:
                    return k_Limited;
                case ExperienceState.Unsupported:
                    return k_Error;
                default:
                    return k_Busy;
            }
        }
    }
}
