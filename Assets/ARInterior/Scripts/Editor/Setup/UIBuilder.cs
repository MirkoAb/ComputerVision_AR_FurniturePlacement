using System.Collections.Generic;
using ARInterior.Capture;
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
    /// UX reference (v1.5): iOS Measure — compact controls, the camera owns the screen, neutral dark translucent
    /// fills, one accent colour, a dark "Add Furniture" sheet and an opaque grouped diagnostics panel.
    /// One iOS point ≈ 2.77 canvas units (1080 / 390).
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
        }

        // Neutral palette over the camera: dark translucent fills (no blur), white glyphs, one accent (#FFB000,
        // the selection outline colour). "On" = white fill with a dark glyph. Panels (catalogue, diagnostics) are the
        // same dark tone, nearly opaque, so text never sits directly on the camera image.
        static readonly Color HudFill = new Color(0.07f, 0.07f, 0.08f, 0.6f);
        static readonly Color HudOn = new Color(1f, 1f, 1f, 0.92f);
        static readonly Color HudGlyph = Color.white;
        static readonly Color HudGlyphOn = new Color32(0x1C, 0x1C, 0x1E, 0xFF);
        static readonly Color HudSecondary = new Color(1f, 1f, 1f, 0.62f);
        static readonly Color HudTrack = new Color(1f, 1f, 1f, 0.14f);
        static readonly Color Accent = new Color32(0xFF, 0xB0, 0x00, 0xFF);
        static readonly Color DarkRed = new Color32(0xFF, 0x45, 0x3A, 0xFF);
        static readonly Color PanelFill = new Color(0.09f, 0.09f, 0.1f, 0.94f);
        static readonly Color SheetSeparator = new Color(1f, 1f, 1f, 0.1f);
        static readonly Color ArmedRow = new Color(1f, 1f, 1f, 0.1f);
        static readonly Color Clear = new Color(1f, 1f, 1f, 0f);

        const int UILayer = 5;
        const float Pt = 2.77f;

        /// <param name="scanner">AR scene: the room scanner (status line, mesh preview toggle). Demo scene: null.</param>
        /// <param name="reticle">Centre circle (hidden while a photo is taken).</param>
        /// <param name="photo">Shutter target; configured here with the HUD canvas and the flash overlay.</param>
        public static ARInteriorHUD Build(Style style, InteractionController interaction, FurnitureCatalog catalog,
            string alternateSceneName, string alternateSceneLabel, SceneScanProvider scanner, PlacementReticle reticle,
            ARPhotoCapture photo)
        {
            if (style.Font == null)
                throw new System.InvalidOperationException("TextMeshPro font asset missing; import TMP Essential Resources first.");
            if (style.Capsule == null || style.IconPlus == null || style.Circle == null)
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

            // Layout (iOS Measure as UX reference, not a copy): the camera owns the screen. Top: 36 pt row (scene
            // switch only when relevant · status capsule · info). Centre: the 3D centre circle (PlacementReticle).
            // Bottom: + (catalogue) in the middle, shutter on the right; contextual edit bar above while something is
            // selected. All informational pills are centre-anchored and sized to their text (TextPillFitter), so they
            // stay symmetric on every iPhone. Neutral dark translucent fills, no blur.

            // ---------------------------------------------------------------- top row: switch · status · info
            var topBar = CreateRect("Top Bar", safeArea);
            Anchor(topBar, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -10f * Pt), new Vector2(-32f * Pt, 36f * Pt));

            var switchButton = CreateCapsuleTextButton("Switch Scene Button", topBar, style, scanner == null ? alternateSceneLabel : "Demo", 13f,
                HudFill, HudOn, HudGlyph, HudGlyphOn, 36f * Pt);
            Anchor((RectTransform)switchButton.transform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(64f * Pt, 36f * Pt));

            // Status capsule: dot on the left inside a symmetric padding, both lines centred.
            var statusPill = CreateCapsulePanel("Status Pill", topBar, style, HudFill, 36f * Pt, false);
            Anchor(statusPill, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(150f * Pt, 36f * Pt));
            var dot = CreateImage("Status Dot", statusPill, style.Circle, HudOn, false);
            Anchor(dot.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(12f * Pt, 0f), new Vector2(7f * Pt, 7f * Pt));
            var title = CreateText("Title", statusPill, style, "AR Interior", 12f * Pt, FontStyles.Bold, TextAlignmentOptions.Bottom, HudGlyph);
            title.rectTransform.anchorMin = new Vector2(0f, 0.5f);
            title.rectTransform.anchorMax = new Vector2(1f, 1f);
            title.rectTransform.offsetMin = new Vector2(26f * Pt, 0f);
            title.rectTransform.offsetMax = new Vector2(-26f * Pt, -3f * Pt);
            var statusLabel = CreateText("Status Label", statusPill, style, "Starting AR…", 11f * Pt, FontStyles.Normal, TextAlignmentOptions.Top, HudSecondary);
            statusLabel.rectTransform.anchorMin = new Vector2(0f, 0f);
            statusLabel.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            statusLabel.rectTransform.offsetMin = new Vector2(26f * Pt, 3f * Pt);
            statusLabel.rectTransform.offsetMax = new Vector2(-26f * Pt, 0f);
            statusPill.gameObject.AddComponent<TextPillFitter>().Configure(new TMP_Text[] { title, statusLabel },
                new Vector2(52f * Pt, 0f), 120f * Pt, 230f * Pt, false, 0f);

            var diagnosticsButton = CreateCircleTextButton("Diagnostics Button", topBar, style, "i", 15f, HudFill, HudOn, HudGlyph, HudGlyphOn, 36f * Pt);
            Anchor((RectTransform)diagnosticsButton.transform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), Vector2.zero, new Vector2(36f * Pt, 36f * Pt));

            // Selected object name (touch-transparent, contextual), centred under the status capsule.
            var selectionPill = CreateCapsulePanel("Selection Pill", safeArea, style, HudFill, 26f * Pt, false);
            Anchor(selectionPill, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -54f * Pt), new Vector2(160f * Pt, 26f * Pt));
            var selectionLabel = CreateText("Selection Label", selectionPill, style, "Nothing Selected", 12f * Pt, FontStyles.Bold, TextAlignmentOptions.Center, HudGlyph);
            Stretch(selectionLabel.rectTransform);
            selectionLabel.rectTransform.offsetMin = new Vector2(14f * Pt, 0f);
            selectionLabel.rectTransform.offsetMax = new Vector2(-14f * Pt, 0f);
            selectionPill.gameObject.AddComponent<TextPillFitter>().Configure(new TMP_Text[] { selectionLabel },
                new Vector2(28f * Pt, 0f), 80f * Pt, 280f * Pt, false, 0f);
            selectionPill.gameObject.SetActive(false);

            // ---------------------------------------------------------------- guidance (touch-transparent, hugs text)
            var guidance = CreateRoundedPanel("Guidance Banner", safeArea, style, HudFill, 12f * Pt, false);
            Anchor(guidance, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -86f * Pt), new Vector2(200f * Pt, 26f * Pt));
            var guidanceLabel = CreateText("Guidance Label", guidance, style, "Move iPhone slowly to scan the room", 13f * Pt, FontStyles.Normal, TextAlignmentOptions.Center, HudGlyph);
            guidanceLabel.textWrappingMode = TextWrappingModes.Normal;
            Stretch(guidanceLabel.rectTransform);
            guidanceLabel.rectTransform.offsetMin = new Vector2(14f * Pt, 5f * Pt);
            guidanceLabel.rectTransform.offsetMax = new Vector2(-14f * Pt, -5f * Pt);
            guidance.gameObject.AddComponent<TextPillFitter>().Configure(new TMP_Text[] { guidanceLabel },
                new Vector2(28f * Pt, 10f * Pt), 80f * Pt, 320f * Pt, true, 26f * Pt);

            // ---------------------------------------------------------------- bottom bar: + (centre) · shutter (right)
            var bottomRow = CreateRect("Bottom Controls", safeArea);
            Anchor(bottomRow, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 16f * Pt), new Vector2(-32f * Pt, 64f * Pt));

            var openCatalogButton = CreateCircleIconButton("Open Catalogue Button", bottomRow, style, style.IconPlus, 24f,
                Color.white, Color.white, HudGlyphOn, HudGlyphOn, 64f * Pt);
            Anchor((RectTransform)openCatalogButton.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(64f * Pt, 64f * Pt));

            var shutterButton = CreateShutterButton("Shutter Button", bottomRow, style, 54f * Pt);
            Anchor((RectTransform)shutterButton.transform, new Vector2(0.82f, 0.5f), new Vector2(0.82f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(54f * Pt, 54f * Pt));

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

            // ---------------------------------------------------------------- diagnostics panel (opaque, grouped)
            var diagnosticsPanel = CreateRoundedPanel("Diagnostics Panel", safeArea, style, PanelFill, 16f * Pt, true);
            diagnosticsPanel.anchorMin = Vector2.zero;
            diagnosticsPanel.anchorMax = Vector2.one;
            diagnosticsPanel.pivot = new Vector2(0.5f, 0.5f);
            diagnosticsPanel.offsetMin = new Vector2(12f * Pt, 96f * Pt);
            diagnosticsPanel.offsetMax = new Vector2(-12f * Pt, -54f * Pt);

            var diagnosticsTitle = CreateText("Diagnostics Title", diagnosticsPanel, style, "Diagnostics", 16f * Pt, FontStyles.Bold, TextAlignmentOptions.MidlineLeft, HudGlyph);
            Anchor(diagnosticsTitle.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -6f * Pt), new Vector2(-32f * Pt, 36f * Pt));
            var diagnosticsDone = CreateCapsuleTextButton("Diagnostics Done Button", diagnosticsPanel, style, "Done", 15f, Clear, Clear, Accent, Accent, 36f * Pt);
            Anchor((RectTransform)diagnosticsDone.transform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-6f * Pt, -6f * Pt), new Vector2(64f * Pt, 36f * Pt));
            var headerLine = CreateImage("Header Separator", diagnosticsPanel, null, SheetSeparator, false);
            Anchor(headerLine.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -46f * Pt), new Vector2(-32f * Pt, 2f));

            // Toggles (bottom): AR 2 × 2 + details; demo without the mesh toggle.
            var toggles = CreateRect("Diagnostics Toggles", diagnosticsPanel);
            var toggleRows = scanner != null ? 4 : 2;
            Anchor(toggles, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 12f * Pt), new Vector2(-24f * Pt, toggleRows * 30f * Pt + (toggleRows - 1) * 8f * Pt));
            var toggleLayout = toggles.gameObject.AddComponent<VerticalLayoutGroup>();
            toggleLayout.spacing = 8f * Pt;
            toggleLayout.childControlWidth = true;
            toggleLayout.childControlHeight = true;
            toggleLayout.childForceExpandWidth = true;
            toggleLayout.childForceExpandHeight = true;
            HudButton previewButton = null, methodButton = null, roomButton = null;
            HudButton smoothingButton, marginButton, sourceButton, detailsButton;
            if (scanner != null)
            {
                var row1 = CreateToggleRow("Toggle Row 1", toggles);
                previewButton = CreateDiagnosticsToggle("Scan Mesh Preview Button", row1, style, "Mesh: hidden");
                smoothingButton = CreateDiagnosticsToggle("Depth Smoothing Button", row1, style, "Smoothing: on");
                var row2 = CreateToggleRow("Toggle Row 2", toggles);
                marginButton = CreateDiagnosticsToggle("Occlusion Margin Button", row2, style, "Margin: on");
                sourceButton = CreateDiagnosticsToggle("Occlusion Source Button", row2, style, "Source: Depth");
                var row3 = CreateToggleRow("Toggle Row 3", toggles);
                methodButton = CreateDiagnosticsToggle("Placement Method Button", row3, style, "Method: M1");
                roomButton = CreateDiagnosticsToggle("Experiment Room Button", row3, style, "Room: 1");
                var row4 = CreateToggleRow("Toggle Row 4", toggles);
                detailsButton = CreateDiagnosticsToggle("Diagnostics Details Button", row4, style, "Details");
            }
            else
            {
                var row1 = CreateToggleRow("Toggle Row 1", toggles);
                smoothingButton = CreateDiagnosticsToggle("Depth Smoothing Button", row1, style, "Smoothing: on");
                marginButton = CreateDiagnosticsToggle("Occlusion Margin Button", row1, style, "Margin: on");
                var row2 = CreateToggleRow("Toggle Row 2", toggles);
                sourceButton = CreateDiagnosticsToggle("Occlusion Source Button", row2, style, "Source: Depth");
                detailsButton = CreateDiagnosticsToggle("Diagnostics Details Button", row2, style, "Details");
            }

            // Scrollable content: grouped overview, then the optional technical log.
            var diagnosticsScroll = CreateRect("Diagnostics Scroll", diagnosticsPanel);
            diagnosticsScroll.anchorMin = Vector2.zero;
            diagnosticsScroll.anchorMax = Vector2.one;
            diagnosticsScroll.offsetMin = new Vector2(16f * Pt, 12f * Pt + toggleRows * 38f * Pt + 4f * Pt);
            diagnosticsScroll.offsetMax = new Vector2(-16f * Pt, -52f * Pt);
            var diagnosticsContent = CreateScrollContent(diagnosticsScroll, 10f * Pt);
            var diagnosticsSummary = CreateText("Diagnostics Summary", diagnosticsContent, style, "AR TRACKING", 13f * Pt, FontStyles.Normal, TextAlignmentOptions.TopLeft, HudGlyph);
            diagnosticsSummary.textWrappingMode = TextWrappingModes.Normal;
            diagnosticsSummary.richText = true;
            diagnosticsSummary.lineSpacing = 8f;
            var details = CreateRect("Diagnostics Details", diagnosticsContent);
            var detailsLayout = details.gameObject.AddComponent<VerticalLayoutGroup>();
            detailsLayout.spacing = 4f * Pt;
            detailsLayout.childControlWidth = true;
            detailsLayout.childControlHeight = true;
            detailsLayout.childForceExpandWidth = true;
            detailsLayout.childForceExpandHeight = false;
            var detailsHeader = CreateText("Details Header", details, style, "TECHNICAL LOG", 10f * Pt, FontStyles.Bold, TextAlignmentOptions.TopLeft, HudSecondary);
            detailsHeader.textWrappingMode = TextWrappingModes.NoWrap;
            var diagnosticsLabel = CreateText("Diagnostics Label", details, style, "Diagnostics", 11f * Pt, FontStyles.Normal, TextAlignmentOptions.TopLeft, new Color(1f, 1f, 1f, 0.78f));
            diagnosticsLabel.textWrappingMode = TextWrappingModes.Normal;
            details.gameObject.SetActive(false);
            diagnosticsPanel.gameObject.SetActive(false);

            // ---------------------------------------------------------------- "Add Furniture" sheet (dark, compact)
            var sheetRoot = CreateRect("Catalogue", safeArea);
            Stretch(sheetRoot);
            var backdrop = CreateImage("Dimming", sheetRoot, null, new Color(0f, 0f, 0f, 0.3f), true);
            Stretch(backdrop.rectTransform);
            backdrop.rectTransform.offsetMin = new Vector2(-400f, -400f);
            backdrop.rectTransform.offsetMax = new Vector2(400f, 400f);
            // Tapping the dimmed area outside the sheet closes it. Plain Button: the dimming must not change colour.
            var backdropButton = backdrop.gameObject.AddComponent<Button>();
            backdropButton.transition = Selectable.Transition.None;
            backdropButton.targetGraphic = backdrop;

            var sheet = CreateRoundedPanel("Sheet", sheetRoot, style, PanelFill, 20f * Pt, true);
            Anchor(sheet, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 8f), new Vector2(-16f, 430f * Pt));

            // Drag handle: a generous invisible touch area around the small bar; swiping down here closes the sheet.
            var handleArea = CreateImage("Drag Handle", sheet, null, Clear, true);
            Anchor(handleArea.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(140f * Pt, 26f * Pt));
            var grabber = CreateCapsulePanel("Grabber", handleArea.rectTransform, style, new Color(1f, 1f, 1f, 0.32f), 5f * Pt, false);
            Anchor(grabber, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -7f * Pt), new Vector2(36f * Pt, 5f * Pt));
            var sheetGesture = handleArea.gameObject.AddComponent<SheetDismissGesture>();
            sheetGesture.Configure(sheet);

            var sheetTitle = CreateText("Sheet Title", sheet, style, "Add Furniture", 16f * Pt, FontStyles.Bold, TextAlignmentOptions.Center, HudGlyph);
            Anchor(sheetTitle.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -20f * Pt), new Vector2(-160f * Pt, 32f * Pt));
            var closeCatalogButton = CreateCapsuleTextButton("Close Catalogue Button", sheet, style, "Done", 15f, Clear, Clear, Accent, Accent, 32f * Pt);
            Anchor((RectTransform)closeCatalogButton.transform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-8f * Pt, -20f * Pt), new Vector2(64f * Pt, 32f * Pt));
            var hint = CreateText("Hint", sheet, style, "Pick a model: it appears at the centre circle.", 12f * Pt, FontStyles.Normal, TextAlignmentOptions.Center, HudSecondary);
            Anchor(hint.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -54f * Pt), new Vector2(-32f * Pt, 18f * Pt));
            var sheetLine = CreateImage("Header Separator", sheet, null, SheetSeparator, false);
            Anchor(sheetLine.rectTransform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -78f * Pt), new Vector2(0f, 2f));

            var scrollGo = CreateRect("Scroll View", sheet);
            scrollGo.anchorMin = Vector2.zero;
            scrollGo.anchorMax = Vector2.one;
            scrollGo.offsetMin = new Vector2(0f, 8f * Pt);
            scrollGo.offsetMax = new Vector2(0f, -80f * Pt);
            var content = CreateScrollContent(scrollGo, 0f);

            var cards = new List<CatalogItemView>();
            for (var i = 0; i < catalog.Items.Count; i++)
                cards.Add(CreateCatalogRow(content, style, catalog.Items[i], i == catalog.Items.Count - 1));

            // Shutter flash: full-screen white, above everything, never blocks touches.
            var flash = CreateImage("Photo Flash", canvasGo.transform, null, new Color(1f, 1f, 1f, 0f), false);
            Stretch(flash.rectTransform);
            flash.gameObject.SetActive(false);
            if (photo != null)
                photo.Configure(canvas, reticle, interaction.Selection, flash);

            // ---------------------------------------------------------------- wiring
            SerializedFields.Set(hud, "m_Interaction", interaction);
            SerializedFields.Set(hud, "m_StatusLabel", statusLabel);
            SerializedFields.Set(hud, "m_StatusDot", dot);
            SerializedFields.Set(hud, "m_SelectionLabel", selectionLabel);
            SerializedFields.Set(hud, "m_GuidancePanel", guidance.gameObject);
            SerializedFields.Set(hud, "m_GuidanceLabel", guidanceLabel);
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
            SerializedFields.Set(hud, "m_SheetGesture", sheetGesture);
            SerializedFields.Set(hud, "m_SwitchSceneButton", switchButton);
            SerializedFields.Set(hud, "m_DiagnosticsButton", diagnosticsButton);
            SerializedFields.Set(hud, "m_DiagnosticsPanel", diagnosticsPanel.gameObject);
            SerializedFields.Set(hud, "m_DiagnosticsLabel", diagnosticsLabel);
            SerializedFields.Set(hud, "m_DiagnosticsSummaryLabel", diagnosticsSummary);
            SerializedFields.Set(hud, "m_DiagnosticsDetails", details.gameObject);
            SerializedFields.Set(hud, "m_DiagnosticsDetailsButton", detailsButton);
            SerializedFields.Set(hud, "m_DiagnosticsDoneButton", diagnosticsDone);
            SerializedFields.Set(hud, "m_DepthSmoothingButton", smoothingButton);
            SerializedFields.Set(hud, "m_OcclusionMarginButton", marginButton);
            SerializedFields.Set(hud, "m_OcclusionSourceButton", sourceButton);
            SerializedFields.SetString(hud, "m_AlternateSceneName", alternateSceneName);
            SerializedFields.Set(hud, "m_EditBar", toolbar.gameObject);
            SerializedFields.Set(hud, "m_ShutterButton", shutterButton);
            SerializedFields.Set(hud, "m_PhotoCapture", photo);
            if (scanner != null)
            {
                SerializedFields.Set(hud, "m_Scanner", scanner);
                SerializedFields.Set(hud, "m_ScanPreviewButton", previewButton);
                SerializedFields.Set(hud, "m_MethodButton", methodButton);
                SerializedFields.Set(hud, "m_RoomButton", roomButton);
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

        /// <summary>One catalogue row: thumbnail tile, name, dimensions in metres and a small "+" glyph.</summary>
        static CatalogItemView CreateCatalogRow(RectTransform parent, Style style, FurnitureDefinition definition, bool isLast)
        {
            var row = CreateRect($"Card {definition.DisplayName}", parent);
            row.sizeDelta = new Vector2(0f, 56f * Pt);
            row.gameObject.AddComponent<LayoutElement>().preferredHeight = 56f * Pt;
            var background = row.gameObject.AddComponent<Image>();
            background.color = Clear;
            background.raycastTarget = true;
            var button = row.gameObject.AddComponent<Button>();
            ConfigureButtonTransition(button, background);

            var tile = CreateRoundedPanel("Thumbnail Tile", row, style, new Color(1f, 1f, 1f, 0.08f), 8f * Pt, false);
            Anchor(tile, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(16f * Pt, 0f), new Vector2(40f * Pt, 40f * Pt));
            var thumbnail = CreateImage("Thumbnail", tile, definition.Thumbnail, Color.white, false);
            thumbnail.preserveAspect = true;
            Anchor(thumbnail.rectTransform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(-6f * Pt, -6f * Pt));

            var nameLabel = CreateText("Name", row, style, definition.DisplayName, 15f * Pt, FontStyles.Bold, TextAlignmentOptions.BottomLeft, HudGlyph);
            Anchor(nameLabel.rectTransform, new Vector2(0f, 0.5f), new Vector2(1f, 1f), new Vector2(0f, 0.5f), new Vector2(68f * Pt, 0f), new Vector2(-116f * Pt, -6f * Pt));
            var dimensions = CreateText("Dimensions", row, style, definition.DimensionsLabel, 12f * Pt, FontStyles.Normal, TextAlignmentOptions.TopLeft, HudSecondary);
            Anchor(dimensions.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0.5f), new Vector2(0f, 0.5f), new Vector2(68f * Pt, 2f * Pt), new Vector2(-116f * Pt, -8f * Pt));

            var addGlyph = CreateImage("Add Glyph", row, style.Circle, new Color(1f, 1f, 1f, 0.14f), false);
            Anchor(addGlyph.rectTransform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-16f * Pt, 0f), new Vector2(26f * Pt, 26f * Pt));
            var plus = CreateImage("Plus", addGlyph.rectTransform, style.IconPlus, Color.white, false);
            plus.preserveAspect = true;
            Anchor(plus.rectTransform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(-14f * Pt, -14f * Pt));

            if (!isLast)
            {
                var separator = CreateImage("Separator", row, null, SheetSeparator, false);
                Anchor(separator.rectTransform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(34f * Pt, 0f), new Vector2(-68f * Pt, 2f));
            }

            var view = row.gameObject.AddComponent<CatalogItemView>();
            view.SetColors(Clear, ArmedRow, HudGlyph, Accent);
            view.Configure(definition, button, background, thumbnail, nameLabel, dimensions);
            return view;
        }

        /// <summary>Vertical ScrollRect (viewport + auto-height content) filling <paramref name="scrollRect"/>.</summary>
        static RectTransform CreateScrollContent(RectTransform scrollRect, float spacing)
        {
            var scroll = scrollRect.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Elastic;
            scroll.inertia = true;
            scroll.scrollSensitivity = 20f;

            var viewport = CreateRect("Viewport", scrollRect);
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
            var layout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = spacing;
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.viewport = viewport;
            scroll.content = content;
            return content;
        }

        static RectTransform CreateToggleRow(string name, RectTransform parent)
        {
            var row = CreateRect(name, parent);
            var layout = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 8f * Pt;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = true;
            return row;
        }

        /// <summary>Compact diagnostics switch: grey capsule, white with dark text when on.</summary>
        static HudButton CreateDiagnosticsToggle(string name, RectTransform row, Style style, string label)
        {
            var toggle = CreateCapsuleTextButton(name, row, style, label, 12f, HudTrack, HudOn, HudGlyph, HudGlyphOn, 30f * Pt);
            var element = toggle.gameObject.AddComponent<LayoutElement>();
            element.flexibleWidth = 1f;
            element.preferredHeight = 30f * Pt;
            return toggle;
        }

        /// <summary>Measure-style shutter: white disc inside a thin white ring.</summary>
        static HudButton CreateShutterButton(string name, RectTransform parent, Style style, float size)
        {
            var rect = CreateRect(name, parent);
            var ring = rect.gameObject.AddComponent<Image>();
            ring.sprite = style.Circle;
            ring.color = Color.white;
            ring.raycastTarget = true;
            var button = rect.gameObject.AddComponent<Button>();
            ConfigureButtonTransition(button, ring);
            var gap = CreateImage("Gap", rect, style.Circle, new Color(0.07f, 0.07f, 0.08f, 0.85f), false);
            Anchor(gap.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(size - 6f * Pt, size - 6f * Pt));
            var disc = CreateImage("Disc", rect, style.Circle, Color.white, false);
            Anchor(disc.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(size - 12f * Pt, size - 12f * Pt));
            var hudButton = rect.gameObject.AddComponent<HudButton>();
            hudButton.Configure(button, ring, disc, null, Color.white, Color.white, Color.white, Color.white);
            return hudButton;
        }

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
