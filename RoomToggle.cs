using System;
using Il2CppCommon.Prefabs.CommonButton;
using Il2CppCysharp.Threading.Tasks;
using Il2CppInterop.Runtime;
using Il2CppTMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace WholeRoomBoundingBoxEnlarger
{
    internal sealed class RoomToggle
    {
        private const float HoverDelay = 1f;
        private const float FadeDuration = 0.2f;
        // Unity's ColorBlock default, used only when the native button carries
        // no usable duration.
        private const float DefaultIconFadeDuration = 0.1f;
        private static readonly Il2CppSystem.Action<Il2CppSystem.Exception> IgnoreAudioError =
            DelegateSupport.ConvertDelegate<Il2CppSystem.Action<Il2CppSystem.Exception>>(
                (Action<Il2CppSystem.Exception>)(_ => { }));
        private GameObject root;
        private Button button;
        private CommonButtonBehaviour soundTemplate;
        private TextMeshProUGUI label;
        private RectTransform menuRect;
        private Vector2 originalMenuSize;
        private Vector2 expandedMenuSize;
        private Image menuBackground;
        private Sprite originalBackgroundSprite;
        private Sprite slicedBackgroundSprite;
        private Image.Type originalBackgroundType;
        private float originalBackgroundMultiplier;
        private GameObject originalIcon;
        private GameObject expandedIcon;
        private Image[] originalIconLines;
        private Image[] expandedIconLines;
        private float iconFadeDuration = DefaultIconFadeDuration;
        // 0 is white, 1 is HoverIconColor. Both states are always tinted
        // together, so switching size mid-hover cannot lose the tint.
        private float iconTint;
        private float appliedIconTint;
        private static readonly Color HoverIconColor = new Color(0.65f, 0.65f, 0.65f, 1f);
        private RectTransform tooltip;
        private CanvasGroup tooltipCanvas;
        // Native callbacks must stay alive as long as the UI.
        private UnityAction listener;
        private UnityAction<BaseEventData> enterListener;
        private UnityAction<BaseEventData> exitListener;
        private bool? displayed;
        private bool pointerInside;
        private float hoverStartedAt;
        public bool IsAlive => root != null;

        public static RoomToggle Create(Transform menu, Action onClick)
        {
            var template = menu.Find("P_SwitchVolumetricLightButtonObject");
            if (template == null) return null;
            var originalButton = template.Find("CircleIconButton/CommonButton/Button");
            var sourceImage = originalButton == null ? null : originalButton.GetComponent<Image>();
            var sourceTip = template.Find("P_HoveredTipsObject");
            var sourceTipBackground = sourceTip == null ? null : sourceTip.Find("BG")?.GetComponent<Image>();
            var sourceText = sourceTip == null ? null : sourceTip.GetComponentInChildren<TextMeshProUGUI>(true);
            if (sourceImage == null || sourceTipBackground == null ||
                sourceText == null || sourceText.font == null) return null;

            var ui = new RoomToggle();
            try
            {
                // Only standard Unity components: no cloned game logic or persistent events.
                var rect = MakeRect("WholeRoomBoundsToggle", menu);
                ui.root = rect.gameObject;
                ui.root.SetActive(false);
                var size = template.GetComponent<RectTransform>().rect.size;
                if (size.x <= 0f || size.y <= 0f) size = new Vector2(24f, 24f);
                rect.sizeDelta = size;
                var layout = ui.root.AddComponent<LayoutElement>();
                layout.minWidth = layout.preferredWidth = size.x;
                layout.minHeight = layout.preferredHeight = size.y;
                layout.flexibleWidth = 0f;

                var background = ui.root.AddComponent<Image>();
                background.sprite = sourceImage.sprite;
                background.type = sourceImage.type;
                background.color = sourceImage.color;
                background.pixelsPerUnitMultiplier = sourceImage.pixelsPerUnitMultiplier;
                background.raycastTarget = true;
                ui.button = ui.root.AddComponent<Button>();
                ui.button.targetGraphic = background;
                var sourceButton = originalButton.GetComponent<Button>();
                if (sourceButton != null)
                {
                    var colors = sourceButton.colors;
                    ui.button.colors = colors;
                    // The background darkens through Selectable's own ColorTint.
                    // Reusing its duration keeps the icon in step with it.
                    if (colors.fadeDuration > 0f) ui.iconFadeDuration = colors.fadeDuration;
                }
                ui.button.transition = Selectable.Transition.ColorTint;
                ui.soundTemplate = originalButton.parent.GetComponent<CommonButtonBehaviour>();
                ui.listener = DelegateSupport.ConvertDelegate<UnityAction>((Action)(() =>
                {
                    ui.PlayClickSound();
                    onClick();
                }));
                ui.button.onClick.AddListener(ui.listener);

                // Build both states once at their final dimensions. Switching
                // visibility does not scale the strokes, so both stay 1.5 wide.
                ui.originalIcon = CreateCubeIcon(rect, "BoundsIconOriginal", 17f).gameObject;
                ui.expandedIcon = CreateCubeIcon(rect, "BoundsIconExpanded", 25f).gameObject;
                ui.originalIconLines = ui.originalIcon.GetComponentsInChildren<Image>(true).ToArray();
                ui.expandedIconLines = ui.expandedIcon.GetComponentsInChildren<Image>(true).ToArray();
                ui.originalIcon.SetActive(false);
                ui.expandedIcon.SetActive(false);

                // Match the game's P_HoveredTipsObject: centered 62 units below
                // the button, 36 high, 24 units of horizontal text padding.
                var tip = MakeRect("P_HoveredTipsObject", rect);
                ui.tooltip = tip;
                tip.anchoredPosition = new Vector2(0f, -62f);
                tip.sizeDelta = new Vector2(68f, 36f);
                var tipLayout = tip.gameObject.AddComponent<HorizontalLayoutGroup>();
                tipLayout.padding = new RectOffset(24, 24, 0, 0);
                tipLayout.spacing = 0f;
                tipLayout.childAlignment = TextAnchor.MiddleCenter;
                tipLayout.childControlWidth = true;
                tipLayout.childControlHeight = false;
                tipLayout.childForceExpandWidth = false;
                tipLayout.childForceExpandHeight = false;
                var tipElement = tip.gameObject.AddComponent<LayoutElement>();
                tipElement.minWidth = 68f;
                tipElement.preferredHeight = 36f;
                var tipFitter = tip.gameObject.AddComponent<ContentSizeFitter>();
                tipFitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
                tipFitter.verticalFit = ContentSizeFitter.FitMode.Unconstrained;

                // Native P_HoveredTipsObject uses a stretched BG child that is
                // excluded from layout, so it always follows the fitted width.
                var tipBackgroundRect = MakeRect("BG", tip);
                tipBackgroundRect.anchorMin = Vector2.zero;
                tipBackgroundRect.anchorMax = Vector2.one;
                tipBackgroundRect.offsetMin = Vector2.zero;
                tipBackgroundRect.offsetMax = Vector2.zero;
                var tipBackground = tipBackgroundRect.gameObject.AddComponent<Image>();
                tipBackground.sprite = sourceTipBackground.sprite;
                tipBackground.type = sourceTipBackground.type;
                tipBackground.color = sourceTipBackground.color;
                tipBackground.pixelsPerUnitMultiplier = sourceTipBackground.pixelsPerUnitMultiplier;
                tipBackground.raycastTarget = false;
                var backgroundLayout = tipBackgroundRect.gameObject.AddComponent<LayoutElement>();
                backgroundLayout.ignoreLayout = true;
                ui.tooltipCanvas = tip.gameObject.AddComponent<CanvasGroup>();
                ui.tooltipCanvas.alpha = 0f;
                ui.tooltipCanvas.interactable = false;
                ui.tooltipCanvas.blocksRaycasts = false;

                var textContainer = MakeRect("CommonLocalizeText", tip);
                var textLayout = textContainer.gameObject.AddComponent<VerticalLayoutGroup>();
                textLayout.padding = new RectOffset(0, 0, 0, 0);
                textLayout.spacing = 0f;
                textLayout.childAlignment = TextAnchor.MiddleCenter;
                textLayout.childControlWidth = true;
                textLayout.childControlHeight = false;
                textLayout.childForceExpandWidth = false;
                textLayout.childForceExpandHeight = false;
                var textRect = MakeRect("Text (TMP)", textContainer);
                textRect.sizeDelta = new Vector2(0f, 36f);
                ui.label = textRect.gameObject.AddComponent<TextMeshProUGUI>();
                ui.label.font = sourceText.font;
                ui.label.fontSharedMaterial = sourceText.fontSharedMaterial;
                ui.label.fontSize = sourceText.fontSize;
                ui.label.fontStyle = sourceText.fontStyle;
                ui.label.alignment = sourceText.alignment;
                // Both translations are deliberately one line. This also keeps
                // an inactive TMP object from wrapping before its first layout pass.
                ui.label.enableWordWrapping = false;
                ui.label.overflowMode = sourceText.overflowMode;
                ui.label.raycastTarget = false;
                ui.label.color = sourceText.color;
                ui.label.text = "房间边界";
                tip.gameObject.SetActive(false);
                var trigger = ui.root.AddComponent<EventTrigger>();
                ui.enterListener = DelegateSupport.ConvertDelegate<UnityAction<BaseEventData>>(
                    (Action<BaseEventData>)(_ => ui.BeginHover()));
                ui.exitListener = DelegateSupport.ConvertDelegate<UnityAction<BaseEventData>>(
                    (Action<BaseEventData>)(_ => ui.EndHover()));
                AddTrigger(trigger, EventTriggerType.PointerEnter, ui.enterListener);
                AddTrigger(trigger, EventTriggerType.PointerExit, ui.exitListener);

                ui.menuRect = menu.GetComponent<RectTransform>();
                ui.originalMenuSize = ui.menuRect.sizeDelta;
                var group = menu.GetComponent<HorizontalLayoutGroup>();
                ui.expandedMenuSize = ui.originalMenuSize + new Vector2(size.x + (group == null ? 0f : group.spacing), 0f);
                ui.PrepareBackground(menu);
                ui.menuRect.sizeDelta = ui.expandedMenuSize;
                ui.root.SetActive(true);
                LayoutRebuilder.MarkLayoutForRebuild(ui.menuRect);
                return ui;
            }
            catch
            {
                ui.Destroy();
                throw;
            }
        }

        private void PlayClickSound()
        {
            // Use the already-injected native button's audio path only. Invoking
            // its onClick would also toggle volumetric lighting.
            if (soundTemplate == null) return;
            try
            {
                UniTaskExtensions.Forget(
                    soundTemplate.PlaySoundAsync(soundTemplate.destroyCancellationToken),
                    IgnoreAudioError, true);
            }
            catch { } // Audio failure must not prevent changing room bounds.
        }

        private static RectTransform MakeRect(string name, Transform parent)
        {
            var go = new GameObject(name);
            go.layer = parent.gameObject.layer;
            var rect = go.AddComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = Vector2.zero;
            return rect;
        }

        private static Image MakeLine(Transform parent, string name, Vector2 from, Vector2 to)
        {
            var rect = MakeRect(name, parent);
            Vector2 delta = to - from;
            rect.anchoredPosition = (from + to) * 0.5f;
            rect.sizeDelta = new Vector2(delta.magnitude, 1.5f);
            rect.localRotation = Quaternion.Euler(0f, 0f,
                Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg);
            var image = rect.gameObject.AddComponent<Image>();
            image.raycastTarget = false;
            return image;
        }

        private static RectTransform CreateCubeIcon(Transform parent, string name, float size)
        {
            var icon = MakeRect(name, parent);
            icon.sizeDelta = new Vector2(size, size);
            float s = size / 15f;

            // A five-unit diagonal projection makes the top and right faces broad.
            var frontBL = new Vector2(-7.5f, -7.5f) * s;
            var frontBR = new Vector2(2.5f, -7.5f) * s;
            var frontTR = new Vector2(2.5f, 2.5f) * s;
            var frontTL = new Vector2(-7.5f, 2.5f) * s;
            var backBL = new Vector2(-2.5f, -2.5f) * s;
            var backBR = new Vector2(7.5f, -2.5f) * s;
            var backTR = new Vector2(7.5f, 7.5f) * s;
            var backTL = new Vector2(-2.5f, 7.5f) * s;

            AddBrokenEdge(icon, "FrontBottom", frontBL, frontBR);
            AddBrokenEdge(icon, "FrontRight", frontBR, frontTR);
            AddBrokenEdge(icon, "FrontTop", frontTR, frontTL);
            AddBrokenEdge(icon, "FrontLeft", frontTL, frontBL);
            // backBL is occluded by the front face; omit the three pieces at it.
            AddBrokenEdge(icon, "BackBottom", backBL, backBR, false, true);
            AddBrokenEdge(icon, "BackRight", backBR, backTR);
            AddBrokenEdge(icon, "BackTop", backTR, backTL);
            AddBrokenEdge(icon, "BackLeft", backTL, backBL, true, false);
            AddBrokenEdge(icon, "LinkBottomLeft", frontBL, backBL, true, false);
            AddBrokenEdge(icon, "LinkBottomRight", frontBR, backBR);
            AddBrokenEdge(icon, "LinkTopRight", frontTR, backTR);
            AddBrokenEdge(icon, "LinkTopLeft", frontTL, backTL);
            return icon;
        }

        private static void AddBrokenEdge(Transform icon, string name,
            Vector2 from, Vector2 to, bool drawFrom = true, bool drawTo = true)
        {
            // Keep only the 30% nearest each vertex. Adjacent pieces meet into
            // corner brackets while the middle of every cube edge remains open.
            Vector2 firstEnd = Vector2.Lerp(from, to, 0.3f);
            Vector2 secondStart = Vector2.Lerp(from, to, 0.7f);
            if (drawFrom)
                MakeLine(icon, name + "A", from, firstEnd);
            if (drawTo)
                MakeLine(icon, name + "B", secondStart, to);
        }

        private void PrepareBackground(Transform menu)
        {
            var node = menu.Find("Background");
            if (node == null) return;
            var image = node.GetComponent<Image>();
            if (image == null || image.sprite == null || image.type != Image.Type.Simple) return;

            var source = image.sprite;
            var rect = image.rectTransform.rect;
            if (rect.width <= 0f || rect.height <= 0f) return;

            // T_AmbientMenu_Inside is a 512x133 image with the separator baked
            // into its center. Simple stretches that line away from Spacer when
            // a button is appended. Preserve the left half INCLUDING the line,
            // stretch only flat pixels to its right, and preserve the right cap.
            float leftWidth = rect.width * 0.5f + rect.height * 0.25f;
            float rightWidth = rect.height * 0.5f;
            if (leftWidth + rightWidth >= rect.width) return;
            var textureRect = source.textureRect;
            float pixelsPerUnit = textureRect.width / rect.width;
            float referencePixelsPerUnit = image.canvas == null ? 100f : image.canvas.referencePixelsPerUnit;

            menuBackground = image;
            originalBackgroundSprite = source;
            originalBackgroundType = image.type;
            originalBackgroundMultiplier = image.pixelsPerUnitMultiplier;
            // A separate Sprite keeps the shared game asset unchanged. Vertical
            // borders stay zero, retaining the original full-height rendering.
            slicedBackgroundSprite = Sprite.Create(source.texture, textureRect,
                new Vector2(0.5f, 0.5f), pixelsPerUnit * referencePixelsPerUnit,
                0, SpriteMeshType.FullRect,
                new Vector4(leftWidth * pixelsPerUnit, 0f, rightWidth * pixelsPerUnit, 0f));
            slicedBackgroundSprite.name = "WholeRoomBounds_EnvironmentBackground";
            image.sprite = slicedBackgroundSprite;
            image.type = Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = 1f;
        }

        private static void AddTrigger(EventTrigger trigger, EventTriggerType type, UnityAction<BaseEventData> callback)
        {
            var entry = new EventTrigger.Entry { eventID = type };
            entry.callback.AddListener(callback);
            trigger.triggers.Add(entry);
        }

        private void BeginHover()
        {
            pointerInside = true;
            hoverStartedAt = Time.realtimeSinceStartup;
            if (tooltipCanvas != null) tooltipCanvas.alpha = 0f;
            if (tooltip != null) tooltip.gameObject.SetActive(false);
        }

        private void EndHover()
        {
            pointerInside = false;
        }

        private void UpdateIconTint(float unscaledDeltaTime)
        {
            float target = pointerInside ? 1f : 0f;
            if (iconTint == target) return;
            iconTint = iconFadeDuration <= 0f
                ? target
                : Mathf.MoveTowards(iconTint, target, unscaledDeltaTime / iconFadeDuration);
            // Writes only while the value actually moves, so a resting pointer
            // costs a float compare per frame.
            if (iconTint == appliedIconTint) return;
            appliedIconTint = iconTint;
            SetIconColor(Color.Lerp(Color.white, HoverIconColor, iconTint));
        }

        private void SetIconColor(Color color)
        {
            // Both states are cached once; no hierarchy searches on hover.
            ApplyIconColor(originalIconLines, color);
            ApplyIconColor(expandedIconLines, color);
        }

        private static void ApplyIconColor(Image[] lines, Color color)
        {
            if (lines == null) return;
            for (int i = 0; i < lines.Length; i++)
                if (lines[i] != null) lines[i].color = color;
        }

        public void UpdateHover(float now, float unscaledDeltaTime)
        {
            if (!IsAlive) return;
            // A hidden menu may not deliver PointerExit. Drop the hover state
            // first, then let the tint keep fading out on its own.
            if (!root.activeInHierarchy && pointerInside) EndHover();
            UpdateIconTint(unscaledDeltaTime);
            if (tooltip == null || tooltipCanvas == null) return;
            if (!root.activeInHierarchy)
            {
                if (tooltip.gameObject.activeSelf)
                {
                    tooltipCanvas.alpha = 0f;
                    tooltip.gameObject.SetActive(false);
                }
                return;
            }

            if (pointerInside)
            {
                float elapsed = now - hoverStartedAt;
                if (elapsed < HoverDelay) return;

                if (!tooltip.gameObject.activeSelf)
                {
                    tooltip.gameObject.SetActive(true);
                    // Rebuild the nested layout before alpha rises above zero.
                    var textContainer = label.rectTransform.parent as RectTransform;
                    if (textContainer != null)
                        LayoutRebuilder.ForceRebuildLayoutImmediate(textContainer);
                    LayoutRebuilder.ForceRebuildLayoutImmediate(tooltip);
                }
                tooltipCanvas.alpha = Mathf.MoveTowards(
                    tooltipCanvas.alpha, 1f, unscaledDeltaTime / FadeDuration);
                return;
            }

            if (!tooltip.gameObject.activeSelf) return;
            tooltipCanvas.alpha = Mathf.MoveTowards(
                tooltipCanvas.alpha, 0f, unscaledDeltaTime / FadeDuration);
            if (tooltipCanvas.alpha <= 0f)
                tooltip.gameObject.SetActive(false);
        }

        public void Refresh(bool enabled)
        {
            if (!IsAlive) return;

            if (displayed != enabled)
            {
                originalIcon.SetActive(!enabled);
                expandedIcon.SetActive(enabled);
                displayed = enabled;
            }
        }

        public void Destroy()
        {
            if (button != null && listener != null) button.onClick.RemoveListener(listener);
            if (root != null)
            {
                root.SetActive(false);
                UnityEngine.Object.Destroy(root);
            }
            // Avoid undoing a later layout change made by another mod.
            if (menuRect != null && menuRect.sizeDelta == expandedMenuSize)
                menuRect.sizeDelta = originalMenuSize;
            if (menuBackground != null && menuBackground.sprite == slicedBackgroundSprite)
            {
                menuBackground.sprite = originalBackgroundSprite;
                menuBackground.type = originalBackgroundType;
                menuBackground.pixelsPerUnitMultiplier = originalBackgroundMultiplier;
            }
            if (slicedBackgroundSprite != null) UnityEngine.Object.Destroy(slicedBackgroundSprite);
            slicedBackgroundSprite = null;
            root = null;
            originalIconLines = expandedIconLines = null;
            soundTemplate = null;
            listener = null;
            enterListener = exitListener = null;
        }
    }
}
