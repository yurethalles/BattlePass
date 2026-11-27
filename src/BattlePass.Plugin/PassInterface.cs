using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Newtonsoft.Json;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace DornBattlePass
{
    public sealed class PassShortcutDrag : MonoBehaviour, IPointerDownHandler, IPointerEnterHandler, IPointerExitHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        public RectTransform Area;
        public Action<Vector2> SavePosition;
        private Vector2 offset;
        private RectTransform self;
        private bool moved;
        private Image icon;
        public bool WasDragged { get { return moved; } }
        public void OnPointerDown(PointerEventData eventData) { moved = false; }
        public void OnPointerEnter(PointerEventData eventData)
        {
            if (icon == null) icon = GetComponent<Image>();
            if (icon != null) icon.color = new Color(1f, 0.85f, 0.58f, 1f);
            transform.localScale = Vector3.one * 1.12f;
        }
        public void OnPointerExit(PointerEventData eventData)
        {
            if (icon != null) icon.color = Color.white;
            transform.localScale = Vector3.one;
        }
        public void OnBeginDrag(PointerEventData eventData)
        {
            moved = true;
            eventData.eligibleForClick = false;
            self = (RectTransform)transform;
            Vector2 point;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(Area, eventData.position, eventData.pressEventCamera, out point))
                offset = self.anchoredPosition - (point - Area.rect.min);
        }
        public void OnDrag(PointerEventData eventData)
        {
            Vector2 point;
            if (self == null || !RectTransformUtility.ScreenPointToLocalPointInRectangle(Area, eventData.position, eventData.pressEventCamera, out point)) return;
            var pos = point - Area.rect.min + offset;
            var bounds = Area.rect;
            self.anchoredPosition = new Vector2(Mathf.Clamp(pos.x, 20, Mathf.Max(20, bounds.width - 20)), Mathf.Clamp(pos.y, 20, Mathf.Max(20, bounds.height - 20)));
        }
        public void OnEndDrag(PointerEventData eventData)
        {
            if (self != null && SavePosition != null) SavePosition(self.anchoredPosition);
        }
    }

    public sealed class CarouselScroll : ScrollRect
    {
        public const float CardStep = 220f;
        public float Target;
        public bool Dragging;
        public override void OnBeginDrag(PointerEventData eventData) { Dragging = true; base.OnBeginDrag(eventData); }
        public override void OnEndDrag(PointerEventData eventData) { base.OnEndDrag(eventData); Dragging = false; Snap(0); }
        public override void OnScroll(PointerEventData eventData)
        {
            var delta = Mathf.Abs(eventData.scrollDelta.y) > Mathf.Abs(eventData.scrollDelta.x)
                ? eventData.scrollDelta.y : eventData.scrollDelta.x;
            if (!Mathf.Approximately(delta, 0f)) Snap(delta > 0 ? -1 : 1);
        }
        public void Snap(int direction)
        {
            StopMovement();
            var max = Mathf.Max(0, content.rect.width - viewport.rect.width);
            var current = direction == 0 ? -content.anchoredPosition.x : Target;
            Target = Mathf.Clamp(Mathf.Round(current / CardStep) * CardStep + direction * CardStep, 0, max);
        }
        protected override void LateUpdate()
        {
            base.LateUpdate();
            if (!Dragging && content != null)
                content.anchoredPosition = new Vector2(Mathf.Lerp(content.anchoredPosition.x, -Target, 1f - Mathf.Exp(-12f * Time.unscaledDeltaTime)), content.anchoredPosition.y);
        }
    }

    public sealed class RewardListScroll : ScrollRect
    {
        public CarouselScroll Outer;
        private bool dragOuter;

        private bool ScrollItems(PointerEventData eventData)
        {
            return (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)) &&
                   content != null && viewport != null && content.rect.height > viewport.rect.height;
        }

        public override void OnScroll(PointerEventData eventData)
        {
            if (ScrollItems(eventData)) base.OnScroll(eventData);
            else if (Outer != null) Outer.OnScroll(eventData);
        }

        public override void OnInitializePotentialDrag(PointerEventData eventData)
        {
            dragOuter = !ScrollItems(eventData) && Outer != null;
            if (dragOuter) Outer.OnInitializePotentialDrag(eventData);
            else base.OnInitializePotentialDrag(eventData);
        }

        public override void OnBeginDrag(PointerEventData eventData)
        {
            if (dragOuter && Outer != null) Outer.OnBeginDrag(eventData);
            else base.OnBeginDrag(eventData);
        }

        public override void OnDrag(PointerEventData eventData)
        {
            if (dragOuter && Outer != null) Outer.OnDrag(eventData);
            else base.OnDrag(eventData);
        }

        public override void OnEndDrag(PointerEventData eventData)
        {
            if (dragOuter && Outer != null) Outer.OnEndDrag(eventData);
            else base.OnEndDrag(eventData);
            dragOuter = false;
        }
    }

    public sealed partial class Plugin
    {
        private static bool PassOpen;
        private static int passClosedFrame = -1;
        private GameObject passCanvas, floatingCanvas, rewardDetails;
        private Button floatingButton, claimAllButton, previousLevelsButton, nextLevelsButton;
        private float claimAllCooldown;
        private Texture2D shortcutTexture;
        private Sprite shortcutSprite, badgeSprite;
        private Texture2D badgeTexture;
        private GameObject notificationBadge;
        private TMP_Text notificationText;
        private float nextBadgeUpdate;
        private bool badgeErrorLogged;
        private BepInEx.Configuration.ConfigEntry<float> shortcutX, shortcutY;
        private BepInEx.Configuration.ConfigEntry<bool> shortcutMoved;
        private RectTransform passPanel, trackContent;
        private TMP_Text passTitle, passSubtitle, progressText;
        private Image progressFill;
        private CarouselScroll trackScroll;
        private Sprite woodSprite, slotSprite;
        private Sprite cardSprite;
        private Texture2D cardTexture;
        private Color woodColor;
        private Material woodMaterial;
        private Image.Type woodImageType;
        private TMP_Text nativeText;
        private Button nativeButton;
        private string renderedState;
        private string passUiLanguage;
        private float nextUiRefresh;
        private float openedAt;
        private float nextCanvasOrderCheck;
        private bool centerCurrentLevelOnOpen;
        private CanvasGroup passFade;
        private CursorLockMode previousCursorLock;
        private bool previousCursorVisible;
        private readonly List<Image> availableGlows = new List<Image>();
        private static readonly Color Gold = new Color(1f, 0.78f, 0.35f);
        private static readonly Color Parchment = new Color(0.94f, 0.88f, 0.73f);

        private void SetPassVisible(bool visible)
        {
            if (visible == showWindow) return;
            if (visible && (ZNet.instance == null || ZNet.instance.IsServer())) return;
            if (visible && !CreatePassUi()) return;
            // The inventory can have its own canvas and input handlers above other UI.
            // Close it before presenting the pass so the overlay receives clicks.
            if (visible && InventoryGui.instance != null && InventoryGui.IsVisible())
                InventoryGui.instance.Hide();
            if (visible)
            {
                previousCursorLock = Cursor.lockState;
                previousCursorVisible = Cursor.visible;
            }
            showWindow = PassOpen = visible;
            if (!visible) passClosedFrame = Time.frameCount;
            if (!visible && rewardDetails != null) { Destroy(rewardDetails); rewardDetails = null; }
            if (passCanvas != null) passCanvas.SetActive(visible);
            if (floatingButton != null) floatingButton.gameObject.SetActive(!visible);
            if (visible) { openedAt = Time.unscaledTime; passFade.alpha = 0; renderedState = null; centerCurrentLevelOnOpen = true; nextUiRefresh = 0; RaisePassCanvas(); FreeCursor(); }
            else { Cursor.lockState = previousCursorLock; Cursor.visible = previousCursorVisible; }
        }

        private static void FreeCursor() { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
        private void LateUpdate()
        {
            if (!PassOpen) return;
            FreeCursor();
            if (Time.unscaledTime >= nextCanvasOrderCheck) RaisePassCanvas();
        }

        private void RaisePassCanvas()
        {
            nextCanvasOrderCheck = Time.unscaledTime + 0.5f;
            if (passCanvas == null) return;
            var pass = passCanvas.GetComponent<Canvas>();
            if (pass == null) return;
            int highest = 1099;
            foreach (var other in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            {
                if (other == null || !other.isActiveAndEnabled || other.renderMode != RenderMode.ScreenSpaceOverlay ||
                    other.transform == passCanvas.transform || other.transform.IsChildOf(passCanvas.transform)) continue;
                if (other.sortingOrder > highest) highest = other.sortingOrder;
            }
            pass.sortingOrder = highest < short.MaxValue ? highest + 1 : short.MaxValue;
            pass.transform.SetAsLastSibling();
        }

        // Let Valheim resume its own cursor handling immediately after closing.
        [HarmonyPatch(typeof(GameCamera), "UpdateMouseCapture")]
        private static class PassCursorPatch
        {
            private static bool Prefix() { if (!PassOpen) return true; FreeCursor(); return false; }
        }
        [HarmonyPatch(typeof(PlayerController), "TakeInput")]
        private static class PassInputPatch
        {
            private static void Postfix(ref bool __result) { if (PassOpen) __result = false; }
        }
        [HarmonyPatch(typeof(GameCamera), "UpdateCamera")]
        private static class PassCameraPatch
        {
            private static bool Prefix() { return !PassOpen; }
        }

        [HarmonyPatch(typeof(Menu), "Update")]
        private static class PassMenuPatch
        {
            private static bool Prefix() { return !PassOpen && Time.frameCount != passClosedFrame; }
        }

        private RectTransform UiRect(string name, Transform parent, float x, float y, float width, float height)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0, 1);
            rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(width, height);
            return rect;
        }

        private Image UiImage(RectTransform rect, Sprite sprite, Color color)
        {
            var image = rect.gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.type = sprite == null ? Image.Type.Simple : Image.Type.Sliced;
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private Sprite CardSprite()
        {
            if (cardSprite != null) return cardSprite;
            const int size = 32;
            const float radius = 7f;
            cardTexture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            cardTexture.name = "BattlePassRoundedCard";
            for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                var dx = Mathf.Max(radius - (x + 0.5f), 0, (x + 0.5f) - (size - radius));
                var dy = Mathf.Max(radius - (y + 0.5f), 0, (y + 0.5f) - (size - radius));
                var alpha = Mathf.Clamp01(radius + 0.5f - Mathf.Sqrt(dx * dx + dy * dy));
                cardTexture.SetPixel(x, y, new Color(1, 1, 1, alpha));
            }
            cardTexture.Apply();
            cardSprite = Sprite.Create(cardTexture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(8, 8, 8, 8));
            return cardSprite;
        }

        private TMP_Text UiText(string value, Transform parent, float x, float y, float width, float height, int size, Color color)
        {
            var rect = UiRect("Label", parent, x, y, width, height);
            rect.gameObject.SetActive(false);
            var text = rect.gameObject.AddComponent<TextMeshProUGUI>();
            text.font = nativeText.font;
            text.fontSharedMaterial = nativeText.fontSharedMaterial;
            text.text = value;
            text.fontSize = size;
            text.color = color;
            text.richText = false;
            text.alignment = TextAlignmentOptions.Midline;
            text.textWrappingMode = TextWrappingModes.Normal;
            text.raycastTarget = false;
            rect.gameObject.SetActive(true);
            return text;
        }

        private Button UiButton(string label, Transform parent, float x, float y, float width, Action action)
        {
            var button = Instantiate(nativeButton, parent, false);
            button.name = "BattlePassButton";
            button.onClick = new Button.ButtonClickedEvent();
            button.onClick.AddListener(() => action());
            var rect = (RectTransform)button.transform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
            rect.anchoredPosition = new Vector2(x, -y);
            rect.sizeDelta = new Vector2(width, 36);
            // Remove the template's localization so it cannot restore its original label.
            foreach (var localize in button.GetComponentsInChildren<Localize>(true)) Destroy(localize);
            var text = button.GetComponentInChildren<TMP_Text>(true);
            if (text != null) { text.text = label; text.richText = false; }
            button.gameObject.SetActive(true);
            return button;
        }

        private bool CreatePassUi()
        {
            var currentLanguage = CurrentLanguage();
            if (passCanvas != null && string.Equals(passUiLanguage, currentLanguage, StringComparison.OrdinalIgnoreCase)) return true;
            if (passCanvas != null)
            {
                passCanvas.SetActive(false);
                Destroy(passCanvas);
                passCanvas = null;
                claimAllButton = null;
                availableGlows.Clear();
            }
            var inventory = InventoryGui.instance;
            if (inventory == null) { Logger.LogWarning(Tr("Open the pass after joining a world.", "Abra o passe depois de entrar no mundo.")); return false; }
            nativeText = inventory.GetComponentsInChildren<TMP_Text>(true).FirstOrDefault(t => t.font != null);
            nativeButton = inventory.m_takeAllButton;
            var images = inventory.GetComponentsInChildren<Image>(true);
            // Mask sprites only describe the panel silhouette and must never be
            // displayed as a background. Restrict candidates to inventory panels.
            var wood = images.Where(i => i.sprite != null && i.color.a > 0.5f)
                .Where(i =>
                {
                    var name = (i.sprite.name + " " + i.name).ToLowerInvariant();
                    return name.Contains("woodpanel") && !name.Contains("mask") &&
                        !name.Contains("button") && !name.Contains("highlight") &&
                        !name.Contains("glow") && !name.Contains("select");
                })
                .OrderByDescending(i => i.sprite.name.Equals("woodpanel_playerinventory", StringComparison.OrdinalIgnoreCase))
                .ThenByDescending(i => i.rectTransform.rect.width * i.rectTransform.rect.height)
                .FirstOrDefault();
            woodSprite = wood == null ? null : wood.sprite;
            woodColor = wood == null ? new Color(0.14f, 0.095f, 0.055f, 0.98f) : wood.color;
            woodMaterial = wood == null ? null : wood.material;
            woodImageType = wood != null && wood.type == Image.Type.Sliced && wood.sprite.border != Vector4.zero
                ? Image.Type.Sliced : Image.Type.Simple;
            slotSprite = null;
            if (nativeText == null || nativeButton == null)
            { Logger.LogWarning(Tr("Inventory interface is not ready; try opening the pass again.", "Recursos nativos do inventário ainda indisponíveis; tente abrir o passe novamente.")); return false; }
            if (wood == null) Logger.LogWarning(Tr("Native wood background not found; using dark fallback.", "Fundo de madeira nativo não identificado; usando fundo escuro de reserva."));
            else Logger.LogInfo(Tr("Battle Pass native background: ", "Interface do passe usando fundo nativo: ") + wood.sprite.name + " / " + wood.name);
            passCanvas = new GameObject("DornBattlePassUI", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = passCanvas.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1100;
            var scaler = passCanvas.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 800);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            var shade = UiRect("Backdrop", passCanvas.transform, 0, 0, 0, 0);
            shade.anchorMin = Vector2.zero; shade.anchorMax = Vector2.one; shade.offsetMin = shade.offsetMax = Vector2.zero;
            UiImage(shade, null, new Color(0, 0, 0, 0.65f)).raycastTarget = true;
            passPanel = UiRect("WoodPanel", passCanvas.transform, 0, 0, 1180, 735);
            passPanel.anchorMin = passPanel.anchorMax = passPanel.pivot = new Vector2(0.5f, 0.5f);
            var panelImage = UiImage(passPanel, woodSprite, woodColor);
            panelImage.type = woodImageType;
            if (woodMaterial != null) panelImage.material = woodMaterial;
            panelImage.raycastTarget = true;
            passFade = passPanel.gameObject.AddComponent<CanvasGroup>();
            passSubtitle = UiText("BATTLE PASS", passPanel, 140, 18, 900, 30, 19, Gold);
            passTitle = UiText(Tr("Battle Pass", "Passe de recompensas"), passPanel, 140, 50, 900, 48, 32, Gold);
            UiButton(Tr("Close", "Fechar"), passPanel, 1010, 30, 130, () => SetPassVisible(false));
            progressText = UiText("", passPanel, 40, 104, 1100, 32, 18, Parchment);
            UiImage(UiRect("ProgressBackground", passPanel, 40, 138, 1100, 8), null, new Color(0.08f, 0.055f, 0.025f));
            progressFill = UiImage(UiRect("Progress", passPanel, 40, 138, 0, 8), null, Gold);
            DrawTrackHeading(Tr("FREE", "GRATUITO"), 159, false);
            DrawTrackHeading("VIP", 396, true);

            var scrollRoot = UiRect("RewardsScroll", passPanel, 41, 186, 1098, 447);
            trackScroll = scrollRoot.gameObject.AddComponent<CarouselScroll>();
            var viewport = UiRect("Viewport", scrollRoot, 0, 0, 1098, 447);
            UiImage(viewport, null, Color.clear).raycastTarget = true;
            viewport.gameObject.AddComponent<RectMask2D>();
            trackContent = UiRect("Levels", viewport, 0, 0, 1098, 447);
            trackScroll.viewport = viewport; trackScroll.content = trackContent;
            trackScroll.horizontal = true; trackScroll.vertical = false;
            trackScroll.movementType = ScrollRect.MovementType.Clamped;
            trackScroll.scrollSensitivity = 38;
            // Native button visuals for horizontal navigation, including mouse-only use.
            previousLevelsButton = UiButton("◀", passPanel, 40, 645, 66, () => trackScroll.Snap(-1));
            nextLevelsButton = UiButton("▶", passPanel, 1074, 645, 66, () => trackScroll.Snap(1));
            previousLevelsButton.gameObject.AddComponent<CanvasGroup>();
            nextLevelsButton.gameObject.AddComponent<CanvasGroup>();
            claimAllButton = UiButton(Tr("Claim all", "Resgatar todos"), passPanel, 480, 645, 220, RequestAllMailClaims);
            UiText(Tr("Drag or scroll to browse levels \u2022 Esc closes", "Arraste ou use o scroll do mouse para explorar os n\u00edveis \u2022 Esc fecha"), passPanel, 185, 684, 810, 30, 15, Parchment);
            passCanvas.SetActive(false);
            passUiLanguage = currentLanguage;
            return true;
        }

        private void DrawTrackHeading(string label, float y, bool vip)
        {
            var frame = CardSprite();
            var accent = vip ? new Color(0.80f, 0.51f, 0.16f, 0.9f) : new Color(0.68f, 0.58f, 0.43f, 0.8f);
            UiImage(UiRect("TrackHeadingLineLeft", passPanel, 41, y + 12, 400, 2), null, accent);
            UiImage(UiRect("TrackHeadingLineRight", passPanel, 739, y + 12, 400, 2), null, accent);
            UiImage(UiRect("TrackHeadingFrame", passPanel, 441, y, 298, 25), frame, accent);
            UiImage(UiRect("TrackHeadingInset", passPanel, 443, y + 2, 294, 21), frame, vip ? new Color(0.20f, 0.105f, 0.035f, 0.98f) : new Color(0.16f, 0.12f, 0.085f, 0.98f));
            UiText(label, passPanel, 443, y - 1, 294, 27, 20, vip ? Gold : Parchment);
        }

        private void UpdateFloatingButton()
        {
            if (Player.m_localPlayer == null || ZNet.instance == null || ZNet.instance.IsServer())
            {
                if (showWindow) SetPassVisible(false);
                if (floatingCanvas != null) floatingCanvas.SetActive(false);
                return;
            }
            if (floatingCanvas == null)
            {
                var inventory = InventoryGui.instance;
                if (inventory == null || inventory.m_takeAllButton == null) return;
                nativeButton = inventory.m_takeAllButton;
                floatingCanvas = new GameObject("BattlePassShortcut", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
                var canvas = floatingCanvas.GetComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 1000;
                var scaler = floatingCanvas.GetComponent<CanvasScaler>();
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1280, 800);
                scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
                var shortcut = UiRect("BattlePassIcon", floatingCanvas.transform, 0, 0, 64, 64);
                var image = shortcut.gameObject.AddComponent<Image>();
                using (var source = typeof(Plugin).Assembly.GetManifestResourceStream("BattlePass.Icon.png"))
                {
                    if (source == null) { Logger.LogError(Tr("Battle Pass icon not found.", "Icone do passe nao encontrado.")); Destroy(floatingCanvas); floatingCanvas = null; return; }
                    using (var bytes = new System.IO.MemoryStream())
                    {
                        source.CopyTo(bytes);
                        shortcutTexture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                        if (!(bool)Type.GetType("UnityEngine.ImageConversion, UnityEngine.ImageConversionModule").GetMethod("LoadImage", new[] { typeof(Texture2D), typeof(byte[]), typeof(bool) }).Invoke(null, new object[] { shortcutTexture, bytes.ToArray(), false })) { Logger.LogError(Tr("Failed to load Battle Pass icon.", "Falha ao carregar icone do passe.")); Destroy(floatingCanvas); floatingCanvas = null; Destroy(shortcutTexture); shortcutTexture = null; return; }
                    }
                }
                shortcutSprite = Sprite.Create(shortcutTexture, new Rect(0, 0, shortcutTexture.width, shortcutTexture.height), new Vector2(0.5f, 0.5f));
                image.sprite = shortcutSprite;
                image.preserveAspect = true;
                image.raycastTarget = true;
                floatingButton = shortcut.gameObject.AddComponent<Button>();
                floatingButton.targetGraphic = image;

                var rect = (RectTransform)floatingButton.transform;
                rect.anchorMin = rect.anchorMax = new Vector2(0f, 0f);
                rect.pivot = new Vector2(0.5f, 0.5f);
                var oldX = legacyConfig.Bind("Atalho", "Distancia esquerda", 48f, "").Value;
                var oldY = legacyConfig.Bind("Atalho", "Distancia inferior", 215f, "").Value;
                var oldMoved = legacyConfig.Bind("Atalho", "Posicao personalizada", false, "").Value;
                shortcutX = Config.Bind("Shortcut", "Distance from left", oldX, "Horizontal position of the pass icon.");
                shortcutY = Config.Bind("Shortcut", "Distance from bottom", oldY, "Vertical position of the pass icon.");
                shortcutMoved = Config.Bind("Shortcut", "Custom position", oldMoved, "Set automatically when the icon is dragged.");
                rect.anchoredPosition = new Vector2(shortcutX.Value, shortcutY.Value);
                rect.sizeDelta = new Vector2(40, 40);
                var drag = floatingButton.gameObject.AddComponent<PassShortcutDrag>();
                floatingButton.onClick.AddListener(() => { if (!drag.WasDragged) SetPassVisible(true); });
                drag.Area = (RectTransform)floatingCanvas.transform;
                drag.SavePosition = position => { shortcutX.Value = position.x; shortcutY.Value = position.y; shortcutMoved.Value = true; };
                CreateNotificationBadge(shortcut);
            }
            if (!floatingCanvas.activeSelf) floatingCanvas.SetActive(true);
            if (!shortcutMoved.Value && Hud.instance != null && Hud.instance.m_foodIcons != null && Hud.instance.m_foodIcons.Length > 0 && Hud.instance.m_foodIcons[0] != null)
            {
                var foodRect = Hud.instance.m_foodIcons[0].rectTransform;
                var foodCanvas = foodRect.GetComponentInParent<Canvas>();
                var camera = foodCanvas != null && foodCanvas.renderMode != RenderMode.ScreenSpaceOverlay ? foodCanvas.worldCamera : null;
                var center = RectTransformUtility.WorldToScreenPoint(camera, foodRect.TransformPoint(foodRect.rect.center));
                var top = center.y;
                var corners = new Vector3[4];
                foreach (var food in Hud.instance.m_foodIcons)
                {
                    if (food == null) continue;
                    food.rectTransform.GetWorldCorners(corners);
                    foreach (var corner in corners)
                        top = Mathf.Max(top, RectTransformUtility.WorldToScreenPoint(camera, corner).y);
                }
                var area = (RectTransform)floatingCanvas.transform;
                Vector2 local;
                if (RectTransformUtility.ScreenPointToLocalPointInRectangle(area, new Vector2(center.x, top), null, out local))
                {
                    var position = local - area.rect.min + new Vector2(0, 34);
                    position.x = Mathf.Clamp(position.x, 20, Mathf.Max(20, area.rect.width - 20));
                    position.y = Mathf.Clamp(position.y, 20, Mathf.Max(20, area.rect.height - 20));
                    ((RectTransform)floatingButton.transform).anchoredPosition = position;
                }
            }
            if (floatingButton.gameObject.activeSelf == showWindow) floatingButton.gameObject.SetActive(!showWindow);
            if (Time.unscaledTime >= nextBadgeUpdate)
            {
                nextBadgeUpdate = Time.unscaledTime + 0.5f;
                UpdateNotificationBadge();
            }
        }

        private void CreateNotificationBadge(RectTransform shortcut)
        {
            nativeText = InventoryGui.instance.GetComponentsInChildren<TMP_Text>(true).FirstOrDefault(t => t.font != null);
            if (nativeText == null) { Logger.LogWarning(Tr("Reward counter font unavailable.", "Fonte do contador de recompensas indispon\u00edvel.")); return; }
            const int size = 32;
            badgeTexture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            for (var y = 0; y < size; y++) for (var x = 0; x < size; x++)
            {
                var dx = x - 15.5f; var dy = y - 15.5f;
                var radius = Mathf.Sqrt(dx * dx + dy * dy);
                badgeTexture.SetPixel(x, y, radius > 15 ? Color.clear : radius > 13 ? new Color(0.98f, 0.76f, 0.35f) : new Color(0.65f, 0.08f, 0.06f));
            }
            badgeTexture.Apply();
            badgeSprite = Sprite.Create(badgeTexture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
            var rect = UiRect("PendingRewards", shortcut, 24, -4, 22, 22);
            notificationBadge = rect.gameObject;
            var image = UiImage(rect, badgeSprite, Color.white);
            image.type = Image.Type.Simple;
            notificationText = UiText("", rect, 0, 0, 22, 22, 13, Color.white);
            notificationText.alignment = TextAlignmentOptions.Center;
            notificationText.fontStyle = FontStyles.Bold;
            notificationBadge.SetActive(false);
        }

        private void UpdateNotificationBadge()
        {
            if (notificationBadge == null) return;
            if (!mailStateReady || pass == null || Player.m_localPlayer == null || ZNet.instance == null)
            { notificationBadge.SetActive(false); return; }
            try
            {
                var claims = mailBlocked;
                if (claims == null) throw new InvalidOperationException(Tr("Invalid reward claim data.", "Registro de resgates inv\u00e1lido."));
                var xp = CurrentXp(Player.m_localPlayer);
                var count = 0;
                foreach (var level in pass.levels)
                {
                    if (xp < level.requiredXp) continue;
                    foreach (var track in new[] { new { Name = "free", Items = level.free }, new { Name = "vip", Items = level.vip } })
                    {
                        if (track.Items == null || (track.Name == "vip" && (!vipStatusKnown || !vipAuthorized))) continue;
                        for (var i = 0; i < track.Items.Count; i++)
                            if (!claims.Contains(track.Name + ":" + level.level + ":" + i)) count++;
                    }
                }
                notificationBadge.SetActive(count > 0);
                if (count > 0) notificationText.text = count > 99 ? "99+" : count.ToString();
                badgeErrorLogged = false;
            }
            catch (Exception e)
            {
                notificationBadge.SetActive(false);
                if (!badgeErrorLogged) { Logger.LogWarning(Tr("Could not calculate pending rewards: ", "N\u00e3o foi poss\u00edvel calcular as recompensas pendentes: ") + e.Message); badgeErrorLogged = true; }
            }
        }

        private void UpdatePassUi()
        {
            if (!showWindow) return;
            if (Player.m_localPlayer == null || passCanvas == null) { SetPassVisible(false); return; }
            FreeCursor();
            UpdateCarouselButtons();
            if (claimAllButton != null)
            {
                try
                {
                    var player = Player.m_localPlayer;
                    var xp = pass != null && player != null ? CurrentXp(player) : 0;
                    claimAllButton.interactable = mailStateReady && pass != null && Time.unscaledTime >= claimAllCooldown &&
                        pass.levels.Any(level => xp >= level.requiredXp &&
                            new[] { false, true }.Any(vip => (!vip || (vipStatusKnown && vipAuthorized)) &&
                                (vip ? level.vip : level.free) != null &&
                                Enumerable.Range(0, (vip ? level.vip : level.free).Count).Any(i => !mailBlocked.Contains(ClientClaimKey(vip, level.level, i)))));
                }
                catch (Exception) { claimAllButton.interactable = false; }
            }
            var reveal = Mathf.SmoothStep(0, 1, (Time.unscaledTime - openedAt) / 0.2f);
            passFade.alpha = reveal;
            passPanel.localScale = Vector3.one * Mathf.Lerp(0.98f, 1f, reveal);
            foreach (var glow in availableGlows)
                if (glow != null) glow.color = new Color(1f, 0.73f, 0.24f, 0.025f + 0.025f * (1 + Mathf.Sin(Time.unscaledTime * 2f)));
            if (Time.unscaledTime < nextUiRefresh) return;
            nextUiRefresh = Time.unscaledTime + 0.25f;
            try
            {
                string raw;
                raw = JsonConvert.SerializeObject(mailBlocked);
                var xp = CurrentXp(Player.m_localPlayer);
                var state = ConfigData.Value + "|" + xp + "|" + raw;
                if (state == renderedState) return;
                var claims = raw == null ? new HashSet<string>() : JsonConvert.DeserializeObject<HashSet<string>>(raw);
                if (claims == null) throw new InvalidOperationException(Tr("Invalid reward claim data.", "Registro de resgates inv\u00e1lido."));
                RebuildTracks(xp, claims);
                renderedState = state;
            }
            catch (Exception e) { progressText.text = Tr("Could not load progress.", "N\u00e3o foi poss\u00edvel ler o progresso."); Logger.LogWarning(e.Message); }
        }

        private void UpdateCarouselButtons()
        {
            if (trackScroll == null || trackContent == null || trackScroll.viewport == null || previousLevelsButton == null || nextLevelsButton == null) return;
            var max = Mathf.Max(0, trackContent.rect.width - trackScroll.viewport.rect.width);
            var position = trackScroll.Dragging ? Mathf.Clamp(-trackContent.anchoredPosition.x, 0, max) : Mathf.Clamp(trackScroll.Target, 0, max);
            SetCarouselButtonState(previousLevelsButton, position > 0.5f);
            SetCarouselButtonState(nextLevelsButton, position < max - 0.5f);
        }

        private static void SetCarouselButtonState(Button button, bool enabled)
        {
            button.interactable = enabled;
            var group = button.GetComponent<CanvasGroup>();
            if (group != null) group.alpha = enabled ? 1f : 0.35f;
        }

        private void RebuildTracks(long xp, HashSet<string> claims)
        {
            foreach (Transform child in trackContent) { child.gameObject.SetActive(false); Destroy(child.gameObject); }
            availableGlows.Clear();
            passTitle.text = pass == null ? Tr("Waiting for server configuration", "Aguardando configuração do servidor") :
                pass.name == "Battle Pass - Season 1" ? Tr("Battle Pass - Season 1", "Passe de batalha - Temporada 1") : pass.name;
            passSubtitle.text = pass == null || string.IsNullOrWhiteSpace(pass.subtitle) ? "BATTLE PASS" : pass.subtitle;
            if (pass == null) { progressText.text = Tr("Battle Pass unavailable", "Passe indispon\u00edvel"); return; }
            var unlocked = pass.levels.Count(l => xp >= l.requiredXp);
            var next = pass.levels.FirstOrDefault(l => xp < l.requiredXp);
            long previous = unlocked == 0 ? 0 : pass.levels[unlocked - 1].requiredXp;
            var fraction = next == null ? 1 : Mathf.Clamp01((float)((double)(xp - previous) / (next.requiredXp - previous)));
            progressFill.rectTransform.sizeDelta = new Vector2(1100 * fraction, 8);
            progressText.text = Tr("LEVEL ", "N\u00cdVEL ") + unlocked + "   •   " + xp.ToString("N0") + " XP   •   " + (next == null ? Tr("All levels unlocked", "Todos os n\u00edveis desbloqueados") : (next.requiredXp - xp).ToString("N0") + Tr(" XP to next level", " XP para o pr\u00f3ximo n\u00edvel"));
            trackContent.sizeDelta = new Vector2(Mathf.Max(1098, pass.levels.Count * CarouselScroll.CardStep - 2), 447);
            var maxScroll = Mathf.Max(0, trackContent.sizeDelta.x - 1098);
            if (centerCurrentLevelOnOpen && pass.levels.Count > 0)
            {
                var currentLevelIndex = Mathf.Max(0, unlocked - 1);
                trackScroll.Target = Mathf.Clamp((currentLevelIndex - 2) * CarouselScroll.CardStep, 0, maxScroll);
                trackScroll.StopMovement();
                trackContent.anchoredPosition = new Vector2(-trackScroll.Target, trackContent.anchoredPosition.y);
                centerCurrentLevelOnOpen = false;
            }
            else trackScroll.Target = Mathf.Clamp(trackScroll.Target, 0, maxScroll);
            for (var i = 0; i < pass.levels.Count; i++)
            {
                DrawNativeCard(pass.levels[i], false, i * CarouselScroll.CardStep, 0, xp, claims);
                DrawNativeCard(pass.levels[i], true, i * CarouselScroll.CardStep, 237, xp, claims);
            }
        }

        private void DrawNativeCard(Level level, bool vip, float x, float y, long xp, HashSet<string> claims)
        {
            var card = UiRect("Level" + level.level + (vip ? "VIP" : "Free"), trackContent, x, y, 218, 210);
            var frame = CardSprite();
            UiImage(card, frame, vip ? new Color(0.53f, 0.34f, 0.12f, 0.9f) : new Color(0.38f, 0.31f, 0.23f, 0.85f));
            UiImage(UiRect("CardInset", card, 2, 2, 214, 206), frame, vip ? new Color(0.12f, 0.075f, 0.035f, 0.96f) : new Color(0.09f, 0.075f, 0.065f, 0.96f));
            UiImage(UiRect("HeaderAccent", card, 27, 58, 164, 2), null, vip ? new Color(0.75f, 0.52f, 0.20f, 0.7f) : new Color(0.62f, 0.52f, 0.38f, 0.5f));
            var rewards = vip ? level.vip : level.free;
            var complete = rewards != null && rewards.Count > 0;
            if (complete) for (var i = 0; i < rewards.Count; i++)
                if (!claims.Contains(ClientClaimKey(vip, level.level, i))) complete = false;
            var available = mailStateReady && (!vip || (vipStatusKnown && vipAuthorized)) && !complete && xp >= level.requiredXp && rewards != null && rewards.Count > 0;
            if (available) availableGlows.Add(UiImage(UiRect("RuneGlow", card, 2, 2, 214, 206), frame, new Color(1, 0.7f, 0.2f, 0.15f)));
            UiText(Tr("LEVEL ", "N\u00cdVEL ") + level.level, card, 12, 8, 194, 28, 19, Gold);
            UiText(level.requiredXp.ToString("N0") + " XP", card, 12, 35, 194, 22, 14, Parchment);
            // Each card has its own vertical reward viewport, so long lists remain reachable.
            var rewardRoot = UiRect("Items", card, 10, 64, 198, 86);
            var rewardScroll = rewardRoot.gameObject.AddComponent<RewardListScroll>();
            rewardScroll.Outer = trackScroll;
            var view = UiRect("ItemViewport", rewardRoot, 0, 0, 198, 86);
            UiImage(view, null, new Color(0, 0, 0, 0.15f)).raycastTarget = true;
            view.gameObject.AddComponent<RectMask2D>();
            var content = UiRect("ItemContent", view, 0, 0, 198, Mathf.Max(86, (rewards == null ? 0 : rewards.Count) * 44));
            rewardScroll.viewport = view; rewardScroll.content = content;
            rewardScroll.horizontal = false; rewardScroll.vertical = true; rewardScroll.scrollSensitivity = 22;
            rewardScroll.movementType = ScrollRect.MovementType.Clamped;
            if (rewards == null || rewards.Count == 0) UiText(Tr("No reward", "Sem recompensa"), content, 4, 0, 185, 42, 14, Parchment);
            else for (var i = 0; i < Math.Min(rewards.Count, rewards.Count > 2 ? 1 : 2); i++)
            {
                var reward = rewards[i];
                var prefab = ZNetScene.instance == null ? null : ZNetScene.instance.GetPrefab(reward.prefab);
                var drop = prefab == null ? null : prefab.GetComponent<ItemDrop>();
                var slot = UiRect("ItemSlot", content, 2, i * 44, 38, 38);
                UiImage(slot, slotSprite, new Color(0.08f, 0.055f, 0.03f, 0.65f));
                if (drop != null && drop.m_itemData.m_shared.m_icons.Length > 0)
                { var icon = UiImage(UiRect("Icon", slot, 2, 2, 34, 34), drop.m_itemData.GetIcon(), Color.white); icon.type = Image.Type.Simple; icon.preserveAspect = true; }
                var name = drop == null ? reward.prefab : Localization.instance.Localize(drop.m_itemData.m_shared.m_name);
                UiText(reward.amount + " × " + name, content, 45, i * 44, 147, 40, 14, Parchment);
            }
            if (rewards != null && rewards.Count > 2)
            {
                var more = UiButton(Tr("View all (", "Ver todos (") + rewards.Count + ")", card, 30, 112, 158, () => ShowRewardDetails(level, vip));
                ((RectTransform)more.transform).sizeDelta = new Vector2(158, 27);
            }
            if (available) UiButton(Tr("Claim", "Resgatar"), card, 14, 163, 190, () => { RequestMailClaim(level, vip); renderedState = null; });
            else UiText(!mailStateReady ? Tr("Syncing...", "Sincronizando...") : complete && Enumerable.Range(0, rewards.Count).Any(i => mailPending.Contains(ClientClaimKey(vip, level.level, i))) ? Tr("Pending: contact admin", "Pendente: contate admin") : complete ? Tr("Sent to mailbox", "Enviado ao correio") : vip && !vipStatusKnown ? Tr("Checking VIP...", "Verificando VIP...") : vip && !vipAuthorized ? Tr("VIP access required", "VIP n\u00e3o autorizado") : xp < level.requiredXp ? Tr("Locked", "Bloqueado") : Tr("No reward", "Sem recompensa"), card, 12, 162, 194, 38, 16, complete ? Gold : Parchment);
        }

        private void ShowRewardDetails(Level level, bool vip)
        {
            if (rewardDetails != null) Destroy(rewardDetails);
            var overlay = UiRect("RewardDetailsOverlay", passCanvas.transform, 0, 0, 0, 0);
            rewardDetails = overlay.gameObject;
            overlay.anchorMin = Vector2.zero; overlay.anchorMax = Vector2.one;
            overlay.offsetMin = overlay.offsetMax = Vector2.zero;
            UiImage(overlay, null, new Color(0, 0, 0, 0.72f)).raycastTarget = true;
            var panel = UiRect("RewardDetailsPanel", overlay, 0, 0, 620, 560);
            panel.anchorMin = panel.anchorMax = panel.pivot = new Vector2(0.5f, 0.5f);
            var background = UiImage(panel, woodSprite, woodColor);
            background.type = woodImageType;
            if (woodMaterial != null) background.material = woodMaterial;
            background.raycastTarget = true;
            UiText(Tr("Rewards - Level ", "Recompensas - N\u00edvel ") + level.level + (vip ? " / VIP" : Tr(" / Free", " / Gr\u00e1tis")), panel, 25, 22, 435, 45, 23, Gold);
            UiButton(Tr("Close", "Fechar"), panel, 480, 25, 115, () => { Destroy(rewardDetails); rewardDetails = null; });
            var root = UiRect("RewardList", panel, 30, 85, 560, 425);
            var scroll = root.gameObject.AddComponent<ScrollRect>();
            var view = UiRect("Viewport", root, 0, 0, 560, 425);
            UiImage(view, null, new Color(0, 0, 0, 0.25f)).raycastTarget = true;
            view.gameObject.AddComponent<RectMask2D>();
            var rewards = vip ? level.vip : level.free;
            var content = UiRect("Contents", view, 0, 0, 550, Mathf.Max(425, rewards.Count * 60));
            scroll.viewport = view; scroll.content = content;
            scroll.horizontal = false; scroll.vertical = true; scroll.scrollSensitivity = 35;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            for (var i = 0; i < rewards.Count; i++)
            {
                var reward = rewards[i];
                var prefab = ZNetScene.instance == null ? null : ZNetScene.instance.GetPrefab(reward.prefab);
                var drop = prefab == null ? null : prefab.GetComponent<ItemDrop>();
                var row = UiRect("Reward", content, 5, i * 60, 535, 56);
                UiImage(row, null, new Color(0.08f, 0.055f, 0.03f, 0.6f));
                if (drop != null && drop.m_itemData.m_shared.m_icons != null && drop.m_itemData.m_shared.m_icons.Length > 0)
                {
                    var icon = UiImage(UiRect("Icon", row, 5, 5, 46, 46), drop.m_itemData.GetIcon(), Color.white);
                    icon.type = Image.Type.Simple; icon.preserveAspect = true;
                }
                var name = drop == null || Localization.instance == null ? reward.prefab : Localization.instance.Localize(drop.m_itemData.m_shared.m_name);
                UiText(reward.amount + " × " + name + (reward.quality > 1 ? Tr("  (quality ", "  (qualidade ") + reward.quality + ")" : ""), row, 60, 4, 465, 48, 17, Parchment);
            }
            UiText(Tr("Scroll to see all items", "Use o scroll do mouse para ver todos os itens"), panel, 35, 516, 550, 28, 14, Parchment);
        }

        private void DestroyPassUi()
        {
            if (showWindow) SetPassVisible(false);
            PassOpen = false;
            if (passCanvas != null) Destroy(passCanvas);
            if (floatingCanvas != null) Destroy(floatingCanvas);
            if (badgeSprite != null) Destroy(badgeSprite);
            if (badgeTexture != null) Destroy(badgeTexture);
            if (shortcutSprite != null) Destroy(shortcutSprite);
            if (shortcutTexture != null) Destroy(shortcutTexture);
            if (cardSprite != null) Destroy(cardSprite);
            if (cardTexture != null) Destroy(cardTexture);
            availableGlows.Clear();
        }
    }
}
