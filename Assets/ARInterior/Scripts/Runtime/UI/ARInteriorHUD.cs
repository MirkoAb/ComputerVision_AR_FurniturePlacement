using System.Collections.Generic;
using ARInterior.Capture;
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
        [Tooltip("Grouped overview (AR Tracking · LiDAR · Mesh · Occlusion · Scene); the full log is in the details.")]
        [SerializeField] TMP_Text m_DiagnosticsSummaryLabel;
        [SerializeField] GameObject m_DiagnosticsDetails;
        [SerializeField] HudButton m_DiagnosticsDetailsButton;
        [SerializeField] HudButton m_DiagnosticsDoneButton;
        [SerializeField] TMP_Text m_GuidanceLabel;

        [Header("Tools (tap the active tool again to return to plain selection)")]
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

        [Header("Measure-style bottom bar")]
        [Tooltip("Contextual edit bar (Move · Rotate · Scale · Delete), shown only while something is selected.")]
        [SerializeField] GameObject m_EditBar;
        [Tooltip("Shutter: saves the AR frame (camera + furniture, without HUD) as a photo.")]
        [SerializeField] HudButton m_ShutterButton;
        [SerializeField] ARPhotoCapture m_PhotoCapture;
        [Tooltip("Swipe down on the catalogue's drag handle to close it.")]
        [SerializeField] SheetDismissGesture m_SheetGesture;

        [Header("Scan (AR scene only; empty in the demo scene)")]
        [SerializeField] SceneScanProvider m_Scanner;
        [SerializeField] HudButton m_ScanPreviewButton;

        [Header("Placement experiment (AR scene only)")]
        [Tooltip("Switches M0 (ARKit planes only, baseline) and M1 (planes + LiDAR mesh).")]
        [SerializeField] HudButton m_MethodButton;
        [Tooltip("Labels trials with the room / condition 1–3.")]
        [SerializeField] HudButton m_RoomButton;

        readonly HashSet<Button> m_BoundButtons = new HashSet<Button>();
        SelectionManager m_Selection;
        PlacementController m_Placement;
        TransformController m_Transformer;
        ExperienceStatusProvider m_Status;
        bool m_IsValid;
        bool m_GuidanceShowsMessage;
        readonly System.Text.StringBuilder m_DiagnosticsText = new System.Text.StringBuilder(512);
        readonly DiagnosticsSummary m_Summary = new DiagnosticsSummary();
        readonly PlacementTrialRecorder m_Trials = new PlacementTrialRecorder();
        bool ExperimentEnabled => m_MethodButton != null;
        float m_NextDiagnosticsRefresh;

        public bool DiagnosticsVisible => m_DiagnosticsPanel != null && m_DiagnosticsPanel.activeSelf;
        public bool CatalogVisible => m_CatalogSheet != null && m_CatalogSheet.activeSelf;
        bool m_IsLoadingScene;

        /// <summary>Every button that received a runtime listener from this HUD.</summary>
        public IReadOnlyCollection<Button> BoundButtons => m_BoundButtons;

        public string AlternateSceneName => m_AlternateSceneName;

        public SceneScanProvider Scanner => m_Scanner;
        public bool EditBarVisible => m_EditBar != null && m_EditBar.activeSelf;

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

            LoadExperimentSettings();
            BindButtons();
        }

        const string MethodPrefKey = "ARInterior.Experiment.Method";
        const string RoomPrefKey = "ARInterior.Experiment.Room";

        /// <summary>
        /// On the device the trial protocol restarts the app before every trial, so the chosen method and room must
        /// survive the restart. Not loaded in the Editor, so tests always start from the defaults.
        /// </summary>
        void LoadExperimentSettings()
        {
            if (Application.isEditor)
                return;
            if (PlayerPrefs.HasKey(MethodPrefKey))
                PlacementExperiment.Method = PlayerPrefs.GetInt(MethodPrefKey) == (int)PlacementMethod.PlanesOnly
                    ? PlacementMethod.PlanesOnly
                    : PlacementMethod.PlanesAndLiDAR;
            if (PlayerPrefs.HasKey(RoomPrefKey))
            {
                var room = PlayerPrefs.GetInt(RoomPrefKey);
                PlacementExperiment.Room = room >= 1 && room <= PlacementExperiment.RoomCount ? room : 1;
            }
        }

        static void SaveExperimentSettings()
        {
            PlayerPrefs.SetInt(MethodPrefKey, (int)PlacementExperiment.Method);
            PlayerPrefs.SetInt(RoomPrefKey, PlacementExperiment.Room);
            PlayerPrefs.Save();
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
            m_Placement.ItemPlaced += OnItemPlacedForTrial;
            m_Placement.PlacementFoundNoSurface += m_Trials.RecordNoSurface;
            m_Trials.Completed += OnTrialCompleted;
            m_Interaction.ModeChanged += OnModeChanged;
            m_Interaction.SettingsChanged += RefreshTools;
            m_Interaction.MessageShown += OnMessageShown;
            m_Transformer.TransformChanged += OnTransformChanged;
            if (m_Scanner != null)
                m_Scanner.ScanStateChanged += RefreshStatus;
            if (m_PhotoCapture != null)
                m_PhotoCapture.Completed += OnPhotoCompleted;
            if (m_SheetGesture != null)
                m_SheetGesture.Dismissed += CloseCatalog;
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
            m_Placement.ItemPlaced -= OnItemPlacedForTrial;
            m_Placement.PlacementFoundNoSurface -= m_Trials.RecordNoSurface;
            m_Trials.Completed -= OnTrialCompleted;
            m_Interaction.ModeChanged -= OnModeChanged;
            m_Interaction.SettingsChanged -= RefreshTools;
            m_Interaction.MessageShown -= OnMessageShown;
            m_Transformer.TransformChanged -= OnTransformChanged;
            if (m_Scanner != null)
                m_Scanner.ScanStateChanged -= RefreshStatus;
            if (m_PhotoCapture != null)
                m_PhotoCapture.Completed -= OnPhotoCompleted;
            if (m_SheetGesture != null)
                m_SheetGesture.Dismissed -= CloseCatalog;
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
            if (m_Trials.IsActive)
                m_Trials.Tick(Time.unscaledTime);
        }

        // ------------------------------------------------------------------ binding

        void BindButtons()
        {
            Bind(m_MoveTool, () => ToggleTool(InteractionMode.Move));
            Bind(m_RotateTool, () => ToggleTool(InteractionMode.Rotate));
            Bind(m_ScaleTool, () => ToggleTool(InteractionMode.Scale));
            Bind(m_ShutterButton, TakePhoto);
            Bind(m_DiagnosticsDetailsButton, ToggleDiagnosticsDetails);
            Bind(m_DiagnosticsDoneButton, ToggleDiagnostics);
            if (m_DiagnosticsDetails != null)
                m_DiagnosticsDetails.SetActive(false);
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
                Bind(m_ScanPreviewButton, ToggleScanPreview);
            if (ExperimentEnabled)
            {
                Bind(m_MethodButton, ToggleMethod);
                Bind(m_RoomButton, NextRoom);
                RefreshExperimentLabels();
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
            if (!m_Placement.IsArmed)
            {
                m_Trials.Cancel(Time.unscaledTime);
                return;
            }
            // A trial runs from the first pick until placement or timeout: picking the model again while waiting
            // for a surface continues the same trial instead of restarting its timer.
            if (ExperimentEnabled && !m_Trials.IsActive)
                m_Trials.Begin(PlacementExperiment.Method, PlacementExperiment.Room, definition.DisplayName, Time.unscaledTime);
            // Picking a model dismisses the sheet; like Measure's add button, the model appears at the centre circle
            // when a surface is there. Otherwise it stays armed and the next tap on a surface places it.
            CloseCatalog();
            if (m_Status.Current.AllowsInteraction &&
                m_Placement.TryPlace(PlacementReticle.ScreenCentre, out var placed) && placed != null)
                m_Selection.Select(placed);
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

        /// <summary>
        /// Move / Rotate / Scale: selects the tool; tapping the active tool again returns to plain selection mode
        /// (drags no longer change the object). Replaces the former separate Select (arrow) button.
        /// </summary>
        public void ToggleTool(InteractionMode mode)
        {
            if (!m_IsValid)
                return;
            m_Interaction.SetMode(m_Interaction.Mode == mode ? InteractionMode.Select : mode);
        }

        /// <summary>Shutter: photo of the AR scene (camera + furniture). Scanning continues meanwhile.</summary>
        public void TakePhoto()
        {
            if (!m_IsValid)
                return;
            if (m_PhotoCapture == null)
            {
                m_Interaction.ShowMessage("Photo capture is not available in this scene");
                return;
            }

            m_PhotoCapture.Capture();
        }

        void OnPhotoCompleted(bool success, string message) => m_Interaction.ShowMessage(message);

        /// <summary>Shows or hides the full technical log below the overview.</summary>
        public void ToggleDiagnosticsDetails()
        {
            if (m_DiagnosticsDetails == null)
                return;
            var visible = !m_DiagnosticsDetails.activeSelf;
            m_DiagnosticsDetails.SetActive(visible);
            if (m_DiagnosticsDetailsButton != null)
            {
                m_DiagnosticsDetailsButton.SetLabel(visible ? "Hide Details" : "Details");
                m_DiagnosticsDetailsButton.SetActive(visible);
            }

            RefreshDiagnostics();
        }

        public bool DiagnosticsDetailsVisible => m_DiagnosticsDetails != null && m_DiagnosticsDetails.activeSelf;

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

        // ------------------------------------------------------------------ placement experiment (M0 vs M1)

        /// <summary>Switches the placement method between M0 (planes only) and M1 (planes + LiDAR mesh).</summary>
        public void ToggleMethod()
        {
            if (!m_IsValid)
                return;
            m_Trials.Cancel(Time.unscaledTime);
            PlacementExperiment.Method = PlacementExperiment.Method == PlacementMethod.PlanesOnly
                ? PlacementMethod.PlanesAndLiDAR
                : PlacementMethod.PlanesOnly;
            SaveExperimentSettings();
            RefreshExperimentLabels();
            m_Interaction.ShowMessage(PlacementExperiment.Describe(PlacementExperiment.Method));
            RefreshDiagnostics();
        }

        /// <summary>Moves trial labelling to the next room / condition (1 → 2 → 3 → 1).</summary>
        public void NextRoom()
        {
            if (!m_IsValid)
                return;
            m_Trials.Cancel(Time.unscaledTime);
            PlacementExperiment.Room = PlacementExperiment.NextRoom(PlacementExperiment.Room);
            SaveExperimentSettings();
            RefreshExperimentLabels();
            m_Interaction.ShowMessage($"Trials are now logged as room {PlacementExperiment.Room}");
            RefreshDiagnostics();
        }

        void RefreshExperimentLabels()
        {
            if (m_MethodButton != null)
            {
                m_MethodButton.SetLabel($"Method: {PlacementExperiment.Code(PlacementExperiment.Method)}");
                m_MethodButton.SetActive(PlacementExperiment.Method == PlacementMethod.PlanesOnly);
            }
            if (m_RoomButton != null)
                m_RoomButton.SetLabel($"Room: {PlacementExperiment.Room}");
        }

        void OnItemPlacedForTrial(PlacedFurniture item)
        {
            if (!m_Trials.IsActive)
                return;
            var surface = m_Placement.LastPlacementSurface;
            var kind = surface is UnityEngine.XR.ARFoundation.ARPlane ? "plane"
                : surface is Collider ? (m_Scanner != null ? "lidar_mesh" : "collider")
                : "other";
            m_Trials.Placed(Time.unscaledTime, kind, m_Placement.LastPlacementDistance);
        }

        void OnTrialCompleted(PlacementTrial trial)
        {
            var line = trial.ToCsv(System.DateTime.UtcNow);
            Debug.Log($"[ARInterior] Trial {line}", this);
            PlacementTrialFile.Append(line);
            if (trial.Outcome == PlacementTrialOutcome.Timeout)
                m_Interaction.ShowMessage($"Trial {trial.Index}: no placement within {m_Trials.Timeout:0} s");
            if (DiagnosticsVisible)
                RefreshDiagnostics();
        }

        void AppendExperimentSummary()
        {
            if (!ExperimentEnabled)
                return;
            m_Summary.Add(DiagnosticsSummary.Scene, "Experiment",
                $"{PlacementExperiment.Code(PlacementExperiment.Method)} · room {PlacementExperiment.Room}");
            foreach (var method in new[] { PlacementMethod.PlanesOnly, PlacementMethod.PlanesAndLiDAR })
            {
                m_Trials.GetStats(method, out var trials, out var placed, out var mean);
                var value = trials == 0 ? "no trials" : $"{placed}/{trials} placed · {mean:0.0} s";
                m_Summary.Add(DiagnosticsSummary.Scene, $"{PlacementExperiment.Code(method)} trials", value);
            }
        }

        void RefreshDiagnostics()
        {
            m_NextDiagnosticsRefresh = Time.unscaledTime + m_DiagnosticsRefreshInterval;
            if (m_DiagnosticsLabel == null || !m_IsValid)
                return;

            m_Summary.Clear();
            m_Status.AppendSummary(m_Summary);
            if (m_Scanner != null)
                m_Scanner.AppendSummary(m_Summary);
            if (m_Interaction.Surfaces != null)
                m_Interaction.Surfaces.AppendSummary(m_Summary);
            m_Summary.Add(DiagnosticsSummary.Scene, "Placed items", m_Placement.PlacedCount.ToString());
            var fps = Mathf.RoundToInt(1f / Mathf.Max(Time.smoothDeltaTime, 1e-4f));
            m_Summary.Add(DiagnosticsSummary.Scene, "Frame rate", $"{fps} FPS",
                fps >= 50 ? DiagnosticLevel.Good : fps >= 30 ? DiagnosticLevel.Warning : DiagnosticLevel.Error);
            AppendExperimentSummary();
            if (m_DiagnosticsSummaryLabel != null)
            {
                m_DiagnosticsText.Clear();
                m_Summary.AppendRichText(m_DiagnosticsText);
                m_DiagnosticsSummaryLabel.SetText(m_DiagnosticsText);
            }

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
        }

        void RefreshStatus()
        {
            var status = m_Status.Current;
            // AR: one short line from the continuous scan ("LiDAR · Scanning", "Tracking Lost"); details live in the
            // diagnostics panel. Demo: the status headline.
            if (m_StatusLabel != null)
                m_StatusLabel.text = m_Scanner != null && m_Scanner.Phase != ScanPhase.Unavailable
                    ? ScanStatusText.Title(m_Scanner.Phase, m_Scanner.Capability)
                    : status.Headline;
            if (m_StatusDot != null)
                m_StatusDot.color = StatusColor(status.State);
            if (m_SwitchSceneButton != null)
            {
                var unsupported = status.State == ExperienceState.Unsupported;
                m_SwitchSceneButton.SetActive(unsupported);
                // AR scene: the demo switch appears only when AR cannot run; the demo scene always offers "AR".
                if (m_Scanner != null)
                    m_SwitchSceneButton.gameObject.SetActive(unsupported);
            }
        }

        void RefreshSelection()
        {
            var selected = m_Selection.Selected;
            var scaleText = selected != null ? $"{selected.UniformScale * 100f:0}%" : "—";
            if (m_SelectionLabel != null)
            {
                m_SelectionLabel.text = selected != null
                    ? $"{selected.DisplayName} · {scaleText}"
                    : "Nothing Selected";
                // The name pill is contextual: shown only while something is selected.
                var pill = m_SelectionLabel.transform.parent;
                if (pill != null && pill != transform)
                    pill.gameObject.SetActive(selected != null);
            }
            if (m_ScaleLabel != null)
                m_ScaleLabel.text = $"Size {scaleText}";
        }

        void RefreshTools()
        {
            var mode = m_Interaction.Mode;

            m_MoveTool?.SetActive(mode == InteractionMode.Move);
            m_RotateTool?.SetActive(mode == InteractionMode.Rotate);
            m_ScaleTool?.SetActive(mode == InteractionMode.Scale);

            var hasSelection = m_Selection.HasSelection;
            m_DeleteTool?.SetInteractable(hasSelection);
            m_ResetScaleButton?.SetInteractable(hasSelection);

            // Contextual actions: the edit bar and the active tool's options exist only while something is selected.
            if (m_EditBar != null)
                m_EditBar.SetActive(hasSelection);
            if (m_MoveOptions != null)
                m_MoveOptions.SetActive(hasSelection && mode == InteractionMode.Move);
            if (m_RotateOptions != null)
                m_RotateOptions.SetActive(hasSelection && mode == InteractionMode.Rotate);
            if (m_ScaleOptions != null)
                m_ScaleOptions.SetActive(hasSelection && mode == InteractionMode.Scale);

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
