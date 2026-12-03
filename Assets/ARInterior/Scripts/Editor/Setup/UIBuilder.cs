using System.Collections.Generic;
using ARInterior.Core;
using ARInterior.Furniture;
using ARInterior.Interaction;
using ARInterior.UI;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace ARInterior.EditorTools.Setup
{
    /// <summary>
    /// Builds the portrait mobile HUD ("AR Interior Design") with uGUI and TextMeshPro and wires every control
    /// to <see cref="ARInteriorHUD"/>. Reference resolution 1080×1920; the content sits inside the safe area.
    /// Visual language follows Apple's Human Interface Guidelines (v1.4.0): light glass-style capsules floating over
    /// the camera, system blue tint, an edit-menu style tool bar, a large "+" button and an inset-grouped
    /// "Add Furniture" sheet. One iOS point ≈ 2.77 canvas units (1080 / 390).
    /// </summary>
    public static class UIBuilder
    {
        public sealed class Style
        {
            public TMP_FontAsset Font;
            public Sprite Rounded;
            public Sprite Circle;
            public Sprite Capsule;
            public Sprite IconSelect;
            public Sprite IconMove;
            public Sprite IconRotate;
            public Sprite IconScale;
            public Sprite IconDelete;
            public Sprite IconPlus;
            public Sprite IconCatalog;
        }

        // Apple system colours (light appearance).
        // Camera HUD: neutral dark translucent fills with white glyphs (no blur); "on" = white fill, dark glyph.
        static readonly Color HudFill = new Color(0.07f, 0.07f, 0.08f, 0.55f);
        static readonly Color HudOn = new Color(1f, 1f, 1f, 0.92f);
        static readonly Color HudGlyph = Color.white;
        static readonly Color HudGlyphOn = new Color32(0x1C, 0x1C, 0x1E, 0xFF);
        static readonly Color HudSecondary = new Color(1f, 1f, 1f, 0.68f);
        static readonly Color HudTrack = new Color(1f, 1f, 1f, 0.14f);
        static readonly Color Accent = new Color32(0xFF, 0xB0, 0x00, 0xFF);
        static readonly Color DarkRed = new Color32(0xFF, 0x45, 0x3A, 0xFF);
        // Catalogue sheet (light, like a standard iOS sheet).
        static readonly Color Label = new Color32(0x00, 0x00, 0x00, 0xFF);

        static readonly Color TertiaryLabel = new Color32(0x6C, 0x6C, 0x70, 0xFF);
        static readonly Color SystemBlue = new Color32(0x00, 0x7A, 0xFF, 0xFF);

        static readonly Color Clear = new Color(1f, 1f, 1f, 0f);


        static readonly Color GroupedBackground = new Color32(0xF2, 0xF2, 0xF7, 0xFF);
        static readonly Color Separator = new Color(0.235f, 0.235f, 0.263f, 0.29f);
        static readonly Color ArmedRow = new Color(0f, 0.478f, 1f, 0.12f);
        static readonly Color Grabber = new Color32(0xC7, 0xC7, 0xCC, 0xFF);

        const int UILayer = 5;
        const float Pt = 2.77f;

        /// <param name="scanner">AR scene: the room scanner (adds the start screen, scan button and mesh preview
        /// toggle; the scene switch moves onto the start screen). Demo scene: null.</param>
        public static ARInteriorHUD Build(Style style, InteractionController interaction, FurnitureCatalog catalog,
            string alternateSceneName, string alternateSceneLabel, SceneScanProvider scanner = null)
        {
            if (style.Font == null)
                throw new System.InvalidOperationException("TextMeshPro font asset missing; import TMP Essential Resources first.");
            if (style.Capsule == null || style.IconPlus == null || style.IconCatalog == null)
                throw new System.InvalidOperationException("UI sprites missing; run UIAssets.BuildAll() first.");

            var canvasGo = new GameObject("HUD Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler),
                typeof(GraphicRaycaster));
            canvasGo.layer = UILayer;
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080f, 1920f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.3f;

            var safeArea = CreateRect("Safe Area", canvasGo.transform);
            Stretch(safeArea);
            safeArea.gameObject.AddComponent<SafeAreaFitter>();

            var hud = canvasGo.AddComponent<ARInteriorHUD>();

            // Layout (iOS Measure as UX reference, not a copy): the camera owns the screen; a thin top row (scene
            // switch only when relevant · compact status capsule · info), the centre circle in 3D (PlacementReticle),
            // and a bottom bar (catalogue · + · select) with a contextual edit bar above it while something is
            // selected. Neutral dark translucent fills, no blur. Sizes in iOS points (Pt): 36 pt top controls, 44 pt
            // side buttons, 64 pt + button.

            // ---------------------------------------------------------------- top row: switch · status · info
            var topBar = CreateRect("Top Bar", safeArea);
            Anchor(topBar, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -10f * Pt), new Vector2(-32f * Pt, 36f * Pt));

            var switchButton = CreateCapsuleTextButton("Switch Scene Button", topBar, style, scanner == null ? alternateSceneLabel : "Demo", 13f,
                HudFill, HudOn, HudGlyph, HudGlyphOn, 36f * Pt);
            Anchor((RectTransform)switchButton.transform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(64f * Pt, 36f * Pt));

            var statusPill = CreateCapsulePanel("Status Pill", topBar, style, HudFill, 36f * Pt, false);
            Anchor(statusPill, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(176f * Pt, 36f * Pt));
            var dot = CreateImage("Status Dot", statusPill, style.Circle, HudOn, false);
            Anchor(dot.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(14f * Pt, 0f), new Vector2(7f * Pt, 7f * Pt));
            var title = CreateText("Title", statusPill, style, "AR Interior", 12f * Pt, FontStyles.Bold, TextAlignmentOptions.BottomLeft, HudGlyph);
            Anchor(title.rectTransform, new Vector2(0f, 0.5f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), new Vector2(13f * Pt, -1f * Pt), new Vector2(-42f * Pt, -2f * Pt));
            var statusLabel = CreateText("Status Label", statusPill, style, "Starting AR…", 11f * Pt, FontStyles.Normal, TextAlignmentOptions.TopLeft, HudSecondary);
            Anchor(statusLabel.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(13f * Pt, 1f * Pt), new Vector2(-42f * Pt, -2f * Pt));
            statusLabel.enableAutoSizing = true;
            statusLabel.fontSizeMin = 9f * Pt;
            statusLabel.fontSizeMax = 11f * Pt;

            var diagnosticsButton = CreateCircleTextButton("Diagnostics Button", topBar, style, "i", 15f, HudFill, HudOn, HudGlyph, HudGlyphOn, 36f * Pt);
            Anchor((RectTransform)diagnosticsButton.transform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), Vector2.zero, new Vector2(36f * Pt, 36f * Pt));

            // Selected object name (touch-transparent, contextual), like the label in AR Quick Look.
            var selectionPill = CreateCapsulePanel("Selection Pill", safeArea, style, HudFill, 26f * Pt, false);
            Anchor(selectionPill, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -54f * Pt), new Vector2(210f * Pt, 26f * Pt));
            var selectionLabel = CreateText("Selection Label", selectionPill, style, "Nothing Selected", 12f * Pt, FontStyles.Bold, TextAlignmentOptions.Center, HudGlyph);
            Anchor(selectionLabel.rectTransform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(-20f * Pt, 0f));
            selectionPill.gameObject.SetActive(false);

            // Diagnostics panel: hidden by default, touch-transparent except for its buttons.
            var diagnosticsPanel = CreateRoundedPanel("Diagnostics Panel", safeArea, style, new Color(0f, 0f, 0f, 0.72f), 16f * Pt, false);
            Anchor(diagnosticsPanel, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(16f, -54f * Pt), new Vector2(760f, 640f));
            var diagnosticsLabel = CreateText("Diagnostics Label", diagnosticsPanel, style, "Diagnostics", 22f, FontStyles.Normal, TextAlignmentOptions.TopLeft, Color.white);
            diagnosticsLabel.textWrappingMode = TextWrappingModes.Normal;
            diagnosticsLabel.overflowMode = TextOverflowModes.Truncate;
            Anchor(diagnosticsLabel.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, 30f), new Vector2(-40f, -96f));
            var diagIdle = new Color(1f, 1f, 1f, 0.16f);
            var smoothingButton = CreateCapsuleTextButton("Depth Smoothing Button", diagnosticsPanel, style, "Smoothing: on", 9f, diagIdle, HudOn, Color.white, HudGlyphOn, 56f);
            Anchor((RectTransform)smoothingButton.transform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(16f, 14f), new Vector2(240f, 56f));
            var marginButton = CreateCapsuleTextButton("Occlusion Margin Button", diagnosticsPanel, style, "Margin: on", 9f, diagIdle, HudOn, Color.white, HudGlyphOn, 56f);
            Anchor((RectTransform)marginButton.transform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(268f, 14f), new Vector2(220f, 56f));
            var sourceButton = CreateCapsuleTextButton("Occlusion Source Button", diagnosticsPanel, style, "Source: Depth", 9f, diagIdle, HudOn, Color.white, HudGlyphOn, 56f);
            Anchor((RectTransform)sourceButton.transform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(500f, 14f), new Vector2(244f, 56f));
            HudButton previewButton = null;
            if (scanner != null)
            {
                // Second button row: developer preview of the hidden LiDAR mesh (proof that geometry exists).
                diagnosticsPanel.sizeDelta = new Vector2(760f, 720f);
                diagnosticsLabel.rectTransform.anchoredPosition = new Vector2(0f, 66f);
                diagnosticsLabel.rectTransform.sizeDelta = new Vector2(-40f, -168f);
                previewButton = CreateCapsuleTextButton("Scan Mesh Preview Button", diagnosticsPanel, style, "Mesh: hidden", 9f, diagIdle, HudOn, Color.white, HudGlyphOn, 56f);
                Anchor((RectTransform)previewButton.transform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(16f, 84f), new Vector2(240f, 56f));
            }
            diagnosticsPanel.gameObject.SetActive(false);

            // ---------------------------------------------------------------- guidance (touch-transparent, compact)
            var guidance = CreateRoundedPanel("Guidance Banner", safeArea, style, HudFill, 12f * Pt, false);
            Anchor(guidance, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -86f * Pt), new Vector2(300f * Pt, 60f));
            var guidanceLayout = guidance.gameObject.AddComponent<VerticalLayoutGroup>();
            guidanceLayout.padding = new RectOffset(Mathf.RoundToInt(12f * Pt), Mathf.RoundToInt(12f * Pt), Mathf.RoundToInt(6f * Pt), Mathf.RoundToInt(6f * Pt));
            guidanceLayout.childAlignment = TextAnchor.MiddleCenter;
            guidanceLayout.childControlHeight = true;
            guidanceLayout.childControlWidth = true;
            guidanceLayout.childForceExpandHeight = false;
            guidanceLayout.childForceExpandWidth = true;
            var guidanceFitter = guidance.gameObject.AddComponent<ContentSizeFitter>();
            guidanceFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var guidanceLabel = CreateText("Guidance Label", guidance, style, "Move iPhone slowly to scan the room", 13f * Pt, FontStyles.Normal, TextAlignmentOptions.Center, HudGlyph);
            guidanceLabel.textWrappingMode = TextWrappingModes.Normal;

            // ---------------------------------------------------------------- bottom bar: catalogue · + · select
            var bottomRow = CreateRect("Bottom Controls", safeArea);
            Anchor(bottomRow, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 16f * Pt), new Vector2(-32f * Pt, 64f * Pt));

            var openCatalogButton = CreateCircleIconButton("Open Catalogue Button", bottomRow, style, style.IconCatalog, 20f,
                HudFill, HudOn, HudGlyph, HudGlyphOn, 44f * Pt);
            Anchor((RectTransform)openCatalogButton.transform, new Vector2(0.2f, 0.5f), new Vector2(0.2f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(44f * Pt, 44f * Pt));

            var addButton = CreateCircleIconButton("Add Button", bottomRow, style, style.IconPlus, 24f,
                Color.white, Accent, HudGlyphOn, HudGlyphOn, 64f * Pt);
            Anchor((RectTransform)addButton.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(64f * Pt, 64f * Pt));

            var selectTool = CreateCircleIconButton("Select Tool", bottomRow, style, style.IconSelect, 20f,
                HudFill, HudOn, HudGlyph, HudGlyphOn, 44f * Pt);
            Anchor((RectTransform)selectTool.transform, new Vector2(0.8f, 0.5f), new Vector2(0.8f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(44f * Pt, 44f * Pt));

            // ---------------------------------------------------------------- contextual edit bar (selection only)
            var toolbar = CreateCapsulePanel("Tool Bar", safeArea, style, HudFill, 48f * Pt, true);
            Anchor(toolbar, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 92f * Pt), new Vector2(236f * Pt, 48f * Pt));
            var toolLayout = toolbar.gameObject.AddComponent<HorizontalLayoutGroup>();
            var inset = Mathf.RoundToInt(4f * Pt);
            toolLayout.padding = new RectOffset(inset, inset, inset, inset);
            toolLayout.spacing = 2f * Pt;
            toolLayout.childAlignment = TextAnchor.MiddleCenter;
            toolLayout.childControlWidth = true;
            toolLayout.childControlHeight = true;
            toolLayout.childForceExpandWidth = true;
            toolLayout.childForceExpandHeight = true;

            var moveTool = CreateMenuButton("Move Tool", toolbar, style, "Move", style.IconMove, HudGlyph);
            var rotateTool = CreateMenuButton("Rotate Tool", toolbar, style, "Rotate", style.IconRotate, HudGlyph);
            var scaleTool = CreateMenuButton("Scale Tool", toolbar, style, "Scale", style.IconScale, HudGlyph);
            var deleteTool = CreateMenuButton("Delete Tool", toolbar, style, "Delete", style.IconDelete, DarkRed);
            toolbar.gameObject.SetActive(false);

            // ---------------------------------------------------------------- tool options (segmented controls)
            var options = CreateRect("Tool Options", safeArea);
            Anchor(options, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 148f * Pt), new Vector2(-32f, 36f * Pt));

            var moveOptions = CreateOptionsRow("Move Options", options, style);
            AddRowLabel(moveOptions, style, "Along", 50f * Pt);
            var moveConstraintButtons = new[]
            {
                CreateSegment("Move Floor", moveOptions, style, "Floor", 52f * Pt),
                CreateSegment("Move X", moveOptions, style, "X", 34f * Pt),
                CreateSegment("Move Y", moveOptions, style, "Y", 34f * Pt),
                CreateSegment("Move Z", moveOptions, style, "Z", 34f * Pt)
            };

            var rotateOptions = CreateOptionsRow("Rotate Options", options, style);
            AddRowLabel(rotateOptions, style, "Axis", 36f * Pt);
            var rotateAxisButtons = new[]
            {
                CreateSegment("Rotate X", rotateOptions, style, "X", 34f * Pt),
                CreateSegment("Rotate Y", rotateOptions, style, "Y", 34f * Pt),
                CreateSegment("Rotate Z", rotateOptions, style, "Z", 34f * Pt)
            };
            var snapButton = CreateSegment("Snap Toggle", rotateOptions, style, "Snap 15° Off", 96f * Pt);

            var scaleOptions = CreateOptionsRow("Scale Options", options, style);
            var scaleLabel = AddRowLabel(scaleOptions, style, "Size 100%", 86f * Pt);
            var resetScaleButton = CreateSegment("Reset Size", scaleOptions, style, "Reset", 60f * Pt);

            // ---------------------------------------------------------------- "Add Furniture" sheet
            var sheetRoot = CreateRect("Catalogue", safeArea);
            Stretch(sheetRoot);
            var backdrop = CreateImage("Dimming", sheetRoot, null, new Color(0f, 0f, 0f, 0.25f), true);
            Stretch(backdrop.rectTransform);
            backdrop.rectTransform.offsetMin = new Vector2(-400f, -400f);
            backdrop.rectTransform.offsetMax = new Vector2(400f, 400f);
            // Tapping the dimmed area outside the sheet closes it, like an iOS sheet.
            // A plain Button (no label/icon, no HudButton state colours): the dimming must not change colour on tap.
            var backdropButton = backdrop.gameObject.AddComponent<Button>();
            backdropButton.transition = Selectable.Transition.None;
            backdropButton.targetGraphic = backdrop;

            var sheet = CreateRoundedPanel("Sheet", sheetRoot, style, GroupedBackground, 38f * Pt, true);
            Anchor(sheet, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 8f), new Vector2(-16f, 470f * Pt));

            var grabber = CreateCapsulePanel("Grabber", sheet, style, Grabber, 5f * Pt, false);
            Anchor(grabber, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -6f * Pt), new Vector2(36f * Pt, 5f * Pt));

            var sheetTitle = CreateText("Sheet Title", sheet, style, "Add Furniture", 17f * Pt, FontStyles.Bold, TextAlignmentOptions.Center, Label);
            Anchor(sheetTitle.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -18f * Pt), new Vector2(-200f * Pt, 44f * Pt));

            var closeCatalogButton = CreateCapsuleTextButton("Close Catalogue Button", sheet, style, "Done", 17f, Clear, Clear, SystemBlue, SystemBlue, 44f * Pt);
            closeCatalogButton.Label.fontStyle = FontStyles.Bold;
            Anchor((RectTransform)closeCatalogButton.transform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-8f * Pt, -18f * Pt), new Vector2(76f * Pt, 44f * Pt));

            var hint = CreateText("Hint", sheet, style, "Pick a model, aim the circle at a surface and tap +.", 13f * Pt, FontStyles.Normal, TextAlignmentOptions.MidlineLeft, TertiaryLabel);
            Anchor(hint.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -66f * Pt), new Vector2(-64f * Pt, 24f * Pt));

            var scrollGo = CreateRect("Scroll View", sheet);
            Anchor(scrollGo, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, -48f * Pt), new Vector2(-32f * Pt, -112f * Pt));
            var scroll = scrollGo.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Elastic;
            scroll.inertia = true;
            scroll.scrollSensitivity = 20f;

            var viewport = CreateRect("Viewport", scrollGo);
            Stretch(viewport);
            viewport.gameObject.AddComponent<RectMask2D>();
            var viewportImage = viewport.gameObject.AddComponent<Image>();
            viewportImage.color = Clear;
            viewportImage.raycastTarget = true;

            var content = CreateRect("Content", viewport);
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = Vector2.zero;
            var listBackground = content.gameObject.AddComponent<Image>();
            listBackground.sprite = style.Rounded;
            listBackground.type = Image.Type.Sliced;
            listBackground.pixelsPerUnitMultiplier = RoundedMultiplier(12f * Pt);
            listBackground.color = Color.white;
            listBackground.raycastTarget = true;
            var contentLayout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            contentLayout.padding = new RectOffset(0, 0, 0, 0);
            contentLayout.spacing = 0f;
            contentLayout.childAlignment = TextAnchor.UpperCenter;
            contentLayout.childControlWidth = true;
            contentLayout.childControlHeight = false;
            contentLayout.childForceExpandWidth = true;
            contentLayout.childForceExpandHeight = false;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.viewport = viewport;
            scroll.content = content;

            var cards = new List<CatalogItemView>();
            for (var i = 0; i < catalog.Items.Count; i++)
                cards.Add(CreateCatalogRow(content, style, catalog.Items[i], i == catalog.Items.Count - 1));

            // ---------------------------------------------------------------- wiring
            SerializedFields.Set(hud, "m_Interaction", interaction);
            SerializedFields.Set(hud, "m_StatusLabel", statusLabel);
            SerializedFields.Set(hud, "m_StatusDot", dot);
            SerializedFields.Set(hud, "m_SelectionLabel", selectionLabel);
            SerializedFields.Set(hud, "m_GuidancePanel", guidance.gameObject);
            SerializedFields.Set(hud, "m_GuidanceLabel", guidanceLabel);
            SerializedFields.Set(hud, "m_SelectTool", selectTool);
            SerializedFields.Set(hud, "m_MoveTool", moveTool);
            SerializedFields.Set(hud, "m_RotateTool", rotateTool);
            SerializedFields.Set(hud, "m_ScaleTool", scaleTool);
            SerializedFields.Set(hud, "m_DeleteTool", deleteTool);
            SerializedFields.Set(hud, "m_MoveOptions", moveOptions.gameObject);
            SerializedFields.SetArray(hud, "m_MoveConstraintButtons", moveConstraintButtons);
            SerializedFields.Set(hud, "m_RotateOptions", rotateOptions.gameObject);
            SerializedFields.SetArray(hud, "m_RotationAxisButtons", rotateAxisButtons);
            SerializedFields.Set(hud, "m_SnapButton", snapButton);
            SerializedFields.Set(hud, "m_ScaleOptions", scaleOptions.gameObject);
            SerializedFields.Set(hud, "m_ScaleLabel", scaleLabel);
            SerializedFields.Set(hud, "m_ResetScaleButton", resetScaleButton);
            SerializedFields.SetArray(hud, "m_CatalogItems", cards.ToArray());
            SerializedFields.Set(hud, "m_CatalogSheet", sheetRoot.gameObject);
            SerializedFields.Set(hud, "m_OpenCatalogButton", openCatalogButton);
            SerializedFields.Set(hud, "m_CloseCatalogButton", closeCatalogButton);
            SerializedFields.Set(hud, "m_CatalogBackdropButton", backdropButton);
            SerializedFields.Set(hud, "m_SwitchSceneButton", switchButton);
            SerializedFields.Set(hud, "m_DiagnosticsButton", diagnosticsButton);
            SerializedFields.Set(hud, "m_DiagnosticsPanel", diagnosticsPanel.gameObject);
            SerializedFields.Set(hud, "m_DiagnosticsLabel", diagnosticsLabel);
            SerializedFields.Set(hud, "m_DepthSmoothingButton", smoothingButton);
            SerializedFields.Set(hud, "m_OcclusionMarginButton", marginButton);
            SerializedFields.Set(hud, "m_OcclusionSourceButton", sourceButton);
            SerializedFields.SetString(hud, "m_AlternateSceneName", alternateSceneName);
            SerializedFields.Set(hud, "m_AddButton", addButton);
            SerializedFields.Set(hud, "m_EditBar", toolbar.gameObject);
            if (scanner != null)
            {
                SerializedFields.Set(hud, "m_Scanner", scanner);
                SerializedFields.Set(hud, "m_ScanPreviewButton", previewButton);
            }

            // Only the active tool's options are visible at runtime; start in Select mode with the sheet closed.
            moveOptions.gameObject.SetActive(false);
            rotateOptions.gameObject.SetActive(false);
            scaleOptions.gameObject.SetActive(false);
            sheetRoot.gameObject.SetActive(false);
            return hud;
        }

        public static EventSystem CreateEventSystem()
        {
            var go = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            go.GetComponent<InputSystemUIInputModule>().AssignDefaultActions();
            return go.GetComponent<EventSystem>();
        }

        // ------------------------------------------------------------------ element factories

        /// <summary>One row of the inset-grouped list: thumbnail, name, dimensions and a blue "add" glyph.</summary>
        static CatalogItemView CreateCatalogRow(RectTransform parent, Style style, FurnitureDefinition definition, bool isLast)
        {
            var row = CreateRect($"Card {definition.DisplayName}", parent);
            row.sizeDelta = new Vector2(0f, 64f * Pt);
            var background = row.gameObject.AddComponent<Image>();
            background.color = Clear;
            background.raycastTarget = true;
            var button = row.gameObject.AddComponent<Button>();
            ConfigureButtonTransition(button, background);

            var tile = CreateRoundedPanel("Thumbnail Tile", row, style, GroupedBackground, 10f * Pt, false);
            Anchor(tile, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(16f * Pt, 0f), new Vector2(44f * Pt, 44f * Pt));
            var thumbnail = CreateImage("Thumbnail", tile, definition.Thumbnail, Color.white, false);
            thumbnail.preserveAspect = true;
            Anchor(thumbnail.rectTransform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(-6f * Pt, -6f * Pt));

            var nameLabel = CreateText("Name", row, style, definition.DisplayName, 17f * Pt, FontStyles.Normal, TextAlignmentOptions.BottomLeft, Label);
            Anchor(nameLabel.rectTransform, new Vector2(0f, 0.5f), new Vector2(1f, 1f), new Vector2(0f, 0.5f), new Vector2(72f * Pt, 0f), new Vector2(-128f * Pt, -6f * Pt));
            var dimensions = CreateText("Dimensions", row, style, definition.DimensionsLabel, 13f * Pt, FontStyles.Normal, TextAlignmentOptions.TopLeft, TertiaryLabel);
            Anchor(dimensions.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0.5f), new Vector2(0f, 0.5f), new Vector2(72f * Pt, 0f), new Vector2(-128f * Pt, -6f * Pt));

            var addGlyph = CreateImage("Add Glyph", row, style.Circle, SystemBlue, false);
            Anchor(addGlyph.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-16f * Pt, 0f), new Vector2(24f * Pt, 24f * Pt));
            var plus = CreateImage("Plus", addGlyph.rectTransform, style.IconPlus, Color.white, false);
            plus.preserveAspect = true;
            Anchor(plus.rectTransform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(-10f * Pt, -10f * Pt));

            if (!isLast)
            {
                var separator = CreateImage("Separator", row, null, Separator, false);
                Anchor(separator.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(36f * Pt, 0f), new Vector2(-72f * Pt, 2f));
            }

            var view = row.gameObject.AddComponent<CatalogItemView>();
            view.SetColors(Clear, ArmedRow, Label, SystemBlue);
            view.Configure(definition, button, background, thumbnail, nameLabel, dimensions);
            return view;
        }

        /// <summary>The large white "+" button (as in Measure / AR Quick Look) with a caption underneath.</summary>
        /// <summary>Edit-bar segment: small icon above a short label; white lens with a dark glyph when active.</summary>
        static HudButton CreateMenuButton(string name, RectTransform parent, Style style, string label, Sprite icon, Color content)
        {
            var rect = CreateRect(name, parent);
            var background = rect.gameObject.AddComponent<Image>();
            SetCapsule(background, style, 40f * Pt);
            background.raycastTarget = true;
            var button = rect.gameObject.AddComponent<Button>();
            ConfigureButtonTransition(button, background);

            var iconImage = CreateImage("Icon", rect, icon, content, false);
            iconImage.preserveAspect = true;
            Anchor(iconImage.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0f), new Vector2(0f, 0f), new Vector2(16f * Pt, 16f * Pt));
            var text = CreateText("Label", rect, style, label, 10f * Pt, FontStyles.Bold, TextAlignmentOptions.Top, content);
            Anchor(text.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0.5f), new Vector2(0.5f, 1f), new Vector2(0f, -1f * Pt), new Vector2(0f, 0f));

            var hudButton = rect.gameObject.AddComponent<HudButton>();
            hudButton.Configure(button, background, iconImage, text, Clear, HudOn, content, HudGlyphOn);
            return hudButton;
        }

        /// <summary>Round icon button (Measure-style): filled circle with a centred glyph, no caption.</summary>
        static HudButton CreateCircleIconButton(string name, RectTransform parent, Style style, Sprite icon, float iconPt,
            Color idle, Color active, Color idleContent, Color activeContent, float size)
        {
            var rect = CreateRect(name, parent);
            var background = rect.gameObject.AddComponent<Image>();
            background.sprite = style.Circle;
            background.raycastTarget = true;
            var button = rect.gameObject.AddComponent<Button>();
            ConfigureButtonTransition(button, background);
            var iconImage = CreateImage("Icon", rect, icon, idleContent, false);
            iconImage.preserveAspect = true;
            Anchor(iconImage.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(iconPt * Pt, iconPt * Pt));
            var hudButton = rect.gameObject.AddComponent<HudButton>();
            hudButton.Configure(button, background, iconImage, null, idle, active, idleContent, activeContent);
            return hudButton;
        }

        static HudButton CreateCapsuleTextButton(string name, RectTransform parent, Style style, string label, float fontPt,
            Color idle, Color active, Color idleContent, Color activeContent, float height)
        {
            var rect = CreateRect(name, parent);
            var background = rect.gameObject.AddComponent<Image>();
            SetCapsule(background, style, height);
            background.raycastTarget = true;
            var button = rect.gameObject.AddComponent<Button>();
            ConfigureButtonTransition(button, background);
            var text = CreateText("Label", rect, style, label, fontPt * Pt, FontStyles.Bold, TextAlignmentOptions.Center, idleContent);
            Anchor(text.rectTransform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(-12f * Pt, 0f));
            text.enableAutoSizing = true;
            text.fontSizeMin = fontPt * Pt * 0.7f;
            text.fontSizeMax = fontPt * Pt;
            var hudButton = rect.gameObject.AddComponent<HudButton>();
            hudButton.Configure(button, background, null, text, idle, active, idleContent, activeContent);
            return hudButton;
        }

        static HudButton CreateCircleTextButton(string name, RectTransform parent, Style style, string label, float fontPt,
            Color idle, Color active, Color idleContent, Color activeContent, float size)
        {
            var rect = CreateRect(name, parent);
            var background = rect.gameObject.AddComponent<Image>();
            background.sprite = style.Circle;
            background.raycastTarget = true;
            var button = rect.gameObject.AddComponent<Button>();
            ConfigureButtonTransition(button, background);
            var text = CreateText("Label", rect, style, label, fontPt * Pt, FontStyles.Bold, TextAlignmentOptions.Center, idleContent);
            Stretch(text.rectTransform);
            var hudButton = rect.gameObject.AddComponent<HudButton>();
            hudButton.Configure(button, background, null, text, idle, active, idleContent, activeContent);
            return hudButton;
        }

        /// <summary>A glass capsule that hosts one segmented control (label + segments) for the active tool.</summary>
        static RectTransform CreateOptionsRow(string name, RectTransform parent, Style style)
        {
            var row = CreateCapsulePanel(name, parent, style, HudFill, 36f * Pt, true);
            Anchor(row, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), Vector2.zero, new Vector2(0f, 36f * Pt));
            var layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            var inset = Mathf.RoundToInt(4f * Pt);
            layout.padding = new RectOffset(Mathf.RoundToInt(14f * Pt), inset, inset, inset);
            layout.spacing = 2f * Pt;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = true;
            row.gameObject.AddComponent<ContentSizeFitter>().horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
            return row;
        }

        static TextMeshProUGUI AddRowLabel(RectTransform row, Style style, string text, float width)
        {
            var label = CreateText("Label", row, style, text, 12f * Pt, FontStyles.Bold, TextAlignmentOptions.MidlineLeft, HudSecondary);
            var element = label.gameObject.AddComponent<LayoutElement>();
            element.preferredWidth = width;
            return label;
        }

        /// <summary>Segment of an iOS segmented control: grey track when idle, white "thumb" when selected.</summary>
        static HudButton CreateSegment(string name, RectTransform row, Style style, string label, float width)
        {
            var segment = CreateCapsuleTextButton(name, row, style, label, 12f, HudTrack, HudOn, HudGlyph, HudGlyphOn, 28f * Pt);
            var element = segment.gameObject.AddComponent<LayoutElement>();
            element.preferredWidth = width;
            element.preferredHeight = 28f * Pt;
            return segment;
        }

        static RectTransform CreateCapsulePanel(string name, Transform parent, Style style, Color color, float height, bool blocksTouches)
        {
            var rect = CreateRect(name, parent);
            var image = rect.gameObject.AddComponent<Image>();
            SetCapsule(image, style, height);
            image.color = color;
            image.raycastTarget = blocksTouches;
            return rect;
        }

        static RectTransform CreateRoundedPanel(string name, Transform parent, Style style, Color color, float radius, bool blocksTouches)
        {
            var rect = CreateRect(name, parent);
            var image = rect.gameObject.AddComponent<Image>();
            image.sprite = style.Rounded;
            image.type = Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = RoundedMultiplier(radius);
            image.color = color;
            image.raycastTarget = blocksTouches;
            return rect;
        }

        /// <summary>Capsule sprite (border 48 px, 256 PPU) scaled so its corner radius is half the given height.</summary>
        static void SetCapsule(Image image, Style style, float height)
        {
            image.sprite = style.Capsule;
            image.type = Image.Type.Sliced;
            // Sliced border size on the canvas = spriteBorder / (spritePPU × multiplier) × canvasReferencePPU. Sprites are
            // imported at 100 PPU and the canvas reference is 100, so the 48 px border must become height / 2.
            // (The previous formula assumed 256 PPU: borders were 2.56× too large, overlapped and turned pills into ovals.)
            image.pixelsPerUnitMultiplier = UIAssets.CapsuleBorder / Mathf.Max(1f, height * 0.5f);
        }

        /// <summary>Rounded-panel sprite (30 px corner radius, 256 PPU) scaled to the requested canvas radius.</summary>
        static float RoundedMultiplier(float radius) => UIAssets.RoundedRadius / Mathf.Max(1f, radius);

        static Image CreateImage(string name, Transform parent, Sprite sprite, Color color, bool raycastTarget)
        {
            var rect = CreateRect(name, parent);
            var image = rect.gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.color = color;
            image.raycastTarget = raycastTarget;
            return image;
        }

        static TextMeshProUGUI CreateText(string name, Transform parent, Style style, string text, float size,
            FontStyles fontStyle, TextAlignmentOptions alignment, Color color)
        {
            var rect = CreateRect(name, parent);
            var label = rect.gameObject.AddComponent<TextMeshProUGUI>();
            label.font = style.Font;
            label.text = text;
            label.fontSize = size;
            label.fontStyle = fontStyle;
            label.alignment = alignment;
            label.color = color;
            label.raycastTarget = false;
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Ellipsis;
            return label;
        }

        static void ConfigureButtonTransition(Button button, Graphic target)
        {
            button.targetGraphic = target;
            button.transition = Selectable.Transition.ColorTint;
            var colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = Color.white;
            colors.selectedColor = Color.white;
            colors.pressedColor = new Color(0.82f, 0.82f, 0.85f, 1f);
            colors.disabledColor = new Color(0.8f, 0.8f, 0.8f, 0.6f);
            colors.fadeDuration = 0.08f;
            button.colors = colors;
            var navigation = button.navigation;
            navigation.mode = Navigation.Mode.None;
            button.navigation = navigation;
        }

        static RectTransform CreateRect(string name, Transform parent)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = UILayer;
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            return rect;
        }

        static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            rect.sizeDelta = Vector2.zero;
        }

        static void Anchor(RectTransform rect, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 position, Vector2 size)
        {
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = pivot;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }
    }
}
