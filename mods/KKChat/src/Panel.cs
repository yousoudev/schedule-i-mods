using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Il2CppScheduleOne;
using Il2CppScheduleOne.PlayerScripts;
using Il2CppScheduleOne.State;
using Il2CppScheduleOne.UI;
using Il2CppScheduleOne.UI.Phone;
using Il2CppTMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using NativeState = Il2CppScheduleOne.State.State;

namespace KKChat;

internal sealed class Panel
{
    const float Margin = 12, Pad = 6, Gutter = 10;
    static readonly Vector2 BottomLeft = Vector2.zero, BottomRight = new(1, 0), TopLeft = new(0, 1);
    readonly HUD hud;
    readonly RectTransform canvas, root, viewport, fieldBox, track, thumb;
    readonly TMP_FontAsset font;
    readonly TMP_InputField field;
    readonly TextMeshProUGUI measure, status;
    readonly Il2CppStructArray<Vector3> corners = new(4);
    readonly RectTransform[] obstacles;
    readonly List<Row> rows = new();
    readonly List<Slot> slots = new();
    readonly Dictionary<long, Row> cache = new();
    readonly float line;
    Replica model;
    int revision = -1, closedFrame = -1;
    bool awaitEscapeRelease;
    float width, total, viewHeight, scrollTop, dragOffset;
    bool open, dragging, wasEligible;
    uint waitingFor;
    int shownStatus = int.MinValue;
    NativeState state;
    GameObject oldSelection;
    CharacterInterface character;

    internal bool Capturing => open || awaitEscapeRelease || closedFrame == Time.frameCount;
    internal bool Alive(HUD current) => root && hud && hud.Pointer == current.Pointer && canvas == current.canvasRect;

    sealed class Row
    {
        internal long Id;
        internal string Markup;
        internal double Arrival;
        internal bool System;
        internal float Y, Height;
    }
    sealed class Slot
    {
        internal RectTransform Rect, Above, Below;
        internal CanvasGroup Group;
        internal TextMeshProUGUI Text;
        internal long Id;
        internal float Width, Y = float.NaN, Alpha = -1;
    }

    internal Panel(HUD hud)
    {
        this.hud = hud;
        canvas = hud.canvasRect;
        font = ChatFont.For(hud.topScreenText ? hud.topScreenText.font : TMP_Settings.defaultFontAsset);
        root = Box("KKChat", canvas, BottomRight);
        try
        {
            root.SetAsLastSibling();
            viewport = Box("History", root, BottomLeft);
            viewport.gameObject.AddComponent<RectMask2D>();
            measure = Label("Measure", root);
            measure.gameObject.SetActive(false);
            line = Mathf.Max(16, Mathf.Ceil(measure.GetPreferredValues("Ag", 512, 1024).y));
            fieldBox = Box("Input", root, BottomLeft);
            var bg = Fill(fieldBox, new Color(.04f, .05f, .06f, .80f));
            bg.raycastTarget = true;
            var clip = Box("Text area", fieldBox, BottomLeft);
            Stretch(clip, Pad, 0, Pad, 0);
            clip.gameObject.AddComponent<RectMask2D>();
            var text = Label("Message", clip);
            Stretch(text.rectTransform, 0, 0, 0, 0);
            text.rectTransform.pivot = new(.5f, .5f);
            text.alignment = TextAlignmentOptions.Left;
            text.enableWordWrapping = false;
            text.richText = false;
            field = fieldBox.gameObject.AddComponent<TMP_InputField>();
            field.targetGraphic = bg;
            field.textViewport = clip;
            field.textComponent = text;
            field.richText = false;
            field.lineType = TMP_InputField.LineType.SingleLine;
            field.onFocusSelectAll = false;
            status = Label("Send status", fieldBox);
            status.alignment = TextAlignmentOptions.Right;
            status.fontSize = 14;
            status.enableWordWrapping = false;
            status.color = new Color(1, .56f, .52f);
            Stretch(status.rectTransform, Pad, 0, Pad, 0);
            status.gameObject.SetActive(false);
            fieldBox.gameObject.SetActive(false);
            track = Box("Scroll track", root, BottomLeft);
            Fill(track, new Color(.1f, .12f, .14f, .5f));
            thumb = Box("Scroll thumb", track, BottomLeft);
            Fill(thumb, new Color(.78f, .81f, .82f, .74f));
            track.gameObject.SetActive(false);
            obstacles = new[] { hud.HotbarContainer, hud.cashSlotContainer, hud.onlineBalanceContainer };
            if (GameplayMenuInterface.InstanceExists)
                character = GameplayMenuInterface.Instance.CharacterInterface;
            Mod.Trace("Attached to HUD using " + (font ? font.name : "default TMP font") + ".");
        }
        catch { Object.Destroy(root.gameObject); throw; }
    }

    static RectTransform Box(string name, Transform parent, Vector2 anchor)
    {
        var obj = new GameObject(name, new Il2CppSystem.Type[] { Il2CppType.Of<RectTransform>() });
        var rect = obj.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
        rect.sizeDelta = Vector2.zero;
        rect.anchoredPosition = Vector2.zero;
        return rect;
    }
    static void Stretch(RectTransform r, float left, float bottom, float right, float top)
    {
        r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one;
        r.offsetMin = new(left, bottom); r.offsetMax = new(-right, -top);
    }
    static Image Fill(RectTransform r, Color color)
    {
        var image = r.gameObject.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return image;
    }
    internal void CenterCaret(TMP_InputField input, VertexHelper vertices)
    {
        if (!open || input.Pointer != field.Pointer || vertices.currentVertCount != 4 || !field.caretRectTrans) return;
        // TMP uses the adjacent glyph's ascender and descender, including fallback fonts.
        // Keep its horizontal placement and blink, and center the four caret vertices in the field.
        var caret = field.caretRectTrans;
        float center = caret.InverseTransformPoint(fieldBox.TransformPoint(fieldBox.rect.center)).y;
        float half = Mathf.Min(field.textComponent.fontSize, fieldBox.rect.height - 2) / 2;
        UIVertex vertex = default;
        vertices.PopulateUIVertex(ref vertex, 0);
        float firstY = vertex.position.y;
        vertices.PopulateUIVertex(ref vertex, 2);
        float middle = (firstY + vertex.position.y) / 2;
        for (int i = 0; i < 4; i++)
        {
            vertices.PopulateUIVertex(ref vertex, i);
            var position = vertex.position;
            position.y = position.y > middle ? center + half : center - half;
            vertex.position = position;
            vertices.SetUIVertex(vertex, i);
        }
    }
    TextMeshProUGUI Label(string name, Transform parent)
    {
        var label = Box(name, parent, TopLeft).gameObject.AddComponent<TextMeshProUGUI>();
        if (font) label.font = font;
        label.fontSize = 18;
        label.enableAutoSizing = false;
        label.richText = true;
        label.parseCtrlCharacters = false;
        label.color = new Color(.94f, .95f, .95f);
        label.raycastTarget = false;
        label.alignment = TextAlignmentOptions.TopLeft;
        label.overflowMode = TextOverflowModes.Overflow;
        return label;
    }

    bool OtherUI()
    {
        if ((PauseMenu.InstanceExists && PauseMenu.Instance.IsPaused) ||
            (CallNotification.InstanceExists && CallNotification.Instance.IsOpen) ||
            (CallInterface.InstanceExists && CallInterface.Instance.IsOpen) ||
            (DialogueCanvas.InstanceExists && DialogueCanvas.Instance.IsOpen) ||
            (TextInputScreen.InstanceExists && TextInputScreen.Instance.IsOpen) ||
            (Phone.InstanceExists && Phone.Instance.IsOpen)) return true;
        var hints = HintDisplay.InstanceExists ? HintDisplay.Instance : null;
        return hints && hints.IsOpen && hints.InputPromptObj && hints.InputPromptObj._isActive;
    }
    bool Eligible()
    {
        if (!Application.isFocused || !Player.Local || !Player.Local.OnFootState || !SceneState.Current ||
            !EventSystem.current || GameInput.IsTyping || OtherUI()) return false;
        var selected = EventSystem.current.currentSelectedGameObject;
        if (selected && selected.activeInHierarchy)
        {
            var control = selected.GetComponentInParent<Selectable>();
            if (control && control.IsInteractable()) return false;
        }
        var active = SceneState.ActiveState;
        if (active == null) return false;
        var board = Player.Local.ActiveSkateboard;
        if (board && board.Equippable && board.Equippable.State && active.Pointer == board.Equippable.State.Pointer) return true;
        if (active.Pointer == Player.Local.OnFootState.Pointer || (Player.LocalPlayerState &&
            active.Pointer == Player.LocalPlayerState.Pointer)) return true;
        // Only the plain character inventory may coexist. A sub-dialog has a different active state.
        return character && character.IsOpen && character.State && active.Pointer == character.State.Pointer &&
            !selected;
    }

    void Open(int limit)
    {
        var parent = SceneState.Current.InGame;
        if (!parent) return;
        state = new NativeState("KKChat", parent.Cast<IStateMachine>(), StateProperties.EPreset.Unenforced, null);
        var props = SceneState.ActiveState.Properties;
        props.MouseState = StateProperties.EMouseState.Free;
        // The native typing gate neutralizes walking input and lets existing
        // axes decay normally. Disabling equipment would also dismount a board.
        if (!Player.Local.ActiveSkateboard)
            props.Equipping = StateProperties.EEquippingState.Disabled;
        props.CameraLook = StateProperties.ELookState.Locked;
        state._properties = props;
        state._customStateProperties = true;
        oldSelection = EventSystem.current.currentSelectedGameObject;
        open = true;
        root.gameObject.SetActive(true);
        state.PushToDefaultParent();
        fieldBox.gameObject.SetActive(true);
        field.readOnly = false;
        waitingFor = 0;
        shownStatus = int.MinValue;
        field.characterLimit = 2 * limit;
        field.text = "";
        field.Select();
        field.ActivateInputField();
        scrollTop = Math.Max(0, total - viewHeight);
    }

    void Close()
    {
        if (!open) return;
        open = dragging = false;
        closedFrame = Time.frameCount;
        awaitEscapeRelease = Keyboard.current?.escapeKey.isPressed == true;
        if (field)
        {
            field.DeactivateInputField();
            fieldBox.gameObject.SetActive(false);
        }
        if (state != null && SceneState.Current) state.RemoveFromDefaultParent();
        state = null;
        if (EventSystem.current && oldSelection && oldSelection.activeInHierarchy)
            EventSystem.current.SetSelectedGameObject(oldSelection);
        oldSelection = null;
        wasEligible = false;
        scrollTop = Math.Max(0, total - viewHeight);
    }

    internal void Tick(Network net)
    {
        if (!ReferenceEquals(net.View, model))
        {
            Close(); model = net.View; revision = -1; cache.Clear();
            foreach (var slot in slots) slot.Id = 0;
        }
        var keyboard = Keyboard.current;
        if (awaitEscapeRelease && keyboard?.escapeKey.isPressed != true)
        {
            closedFrame = Time.frameCount;
            awaitEscapeRelease = false;
        }
        bool enter = keyboard != null && (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame);
        if (open)
        {
            string draft = field.text;
            string limited = Rules.LimitDraft(draft, model.TextLimit);
            if (limited.Length != draft.Length) field.text = limited;
            bool cancel = keyboard != null && (keyboard.escapeKey.isPressed || keyboard.escapeKey.wasPressedThisFrame);
            if (!net.Ready || !Application.isFocused || !SceneState.Current ||
                SceneState.ActiveState?.Pointer != state.Pointer || OtherUI() || cancel) Close();
            else if (waitingFor != 0 && net.Pending != waitingFor)
            {
                waitingFor = 0;
                field.readOnly = false;
                if (net.Accepted) Close();
                else { field.Select(); field.ActivateInputField(); }
            }
            else if (enter && waitingFor == 0)
            {
                if (string.IsNullOrWhiteSpace(field.text)) Close();
                else if (net.Submit(field.text))
                {
                    waitingFor = net.Pending;
                    if (waitingFor == 0) Close();
                    else field.readOnly = true;
                }
                else { field.Select(); field.ActivateInputField(); }
            }
            else if (!field.isFocused) { field.Select(); field.ActivateInputField(); }
        }
        else
        {
            bool eligible = net.Ready && Eligible();
            // A native UI may consume Enter and disappear earlier in the same frame.
            if (enter) Mod.Trace($"Enter ready={net.Ready} eligible={eligible} previous={wasEligible} focused={Application.isFocused} typing={GameInput.IsTyping} nativeUI={OtherUI()} state={SceneState.ActiveState?.name}");
            if (eligible && wasEligible && enter) Open(model.TextLimit);
            wasEligible = eligible;
        }

        double now = Time.realtimeSinceStartupAsDouble;
        var entries = model.Rows;
        bool visible = open || (entries.Count != 0 &&
            Rules.Alpha(now - entries[^1].Arrived, Settings.Hold, Settings.Fade) > 0);
        if (root.gameObject.activeSelf != visible) root.gameObject.SetActive(visible);
        if (!visible) return;
        var bounds = canvas.rect;
        float newWidth = Mathf.Min(Mathf.Max(128, bounds.width * Settings.Width), Mathf.Max(40, bounds.width - 2 * Margin));
        bool resized = Mathf.Abs(newWidth - width) > .1f;
        width = newWidth;
        float bottom = Position(bounds);
        float inputHeight = open ? line + 8 : 0;
        viewHeight = Mathf.Max(line, Mathf.Min(Settings.Lines * line, bounds.height - bottom - inputHeight - Margin));
        root.anchoredPosition = new(-Margin, bottom);
        root.sizeDelta = new(width, viewHeight + inputHeight);
        fieldBox.sizeDelta = new(width, inputHeight);
        if (open) UpdateStatus(net, now);
        viewport.sizeDelta = new(width, viewHeight);
        viewport.anchoredPosition = new(0, inputHeight);
        if (resized || model.Revision != revision) Layout(resized);
        if (!open) scrollTop = Math.Max(0, total - viewHeight);
        Scroller(inputHeight);
        Render(now);
    }

    void UpdateStatus(Network net, double now)
    {
        int seconds = (int)Math.Ceiling(Math.Max(0, net.CooldownUntil - now));
        int value = seconds > 0 ? seconds : waitingFor != 0 ? -1 : 0;
        if (value == shownStatus) return;
        shownStatus = value;
        status.gameObject.SetActive(value != 0);
        float reserve = 0;
        if (value != 0)
        {
            status.text = seconds > 0 ? $"Slow down · {seconds}s" : "Sending…";
            reserve = Mathf.Ceil(status.preferredWidth) + Pad;
        }
        var area = field.textViewport;
        area.offsetMax = new(-Pad - reserve, area.offsetMax.y);
    }

    float Position(Rect bounds)
    {
        float bottom = Margin, left = bounds.xMax - Margin - width;
        foreach (var obstacle in obstacles)
        {
            if (!obstacle || !obstacle.gameObject.activeInHierarchy) continue;
            obstacle.GetWorldCorners(corners);
            var min = canvas.InverseTransformPoint(corners[0]);
            var max = canvas.InverseTransformPoint(corners[2]);
            if (max.x > left && min.x < bounds.xMax - Margin && max.y > bounds.yMin)
                bottom = Mathf.Max(bottom, max.y - bounds.yMin + Margin);
        }
        var discard = hud.discardSlot ? hud.discardSlot.Rect : null;
        if (discard && discard.gameObject.activeInHierarchy)
        {
            discard.GetWorldCorners(corners);
            var min = canvas.InverseTransformPoint(corners[0]);
            var max = canvas.InverseTransformPoint(corners[2]);
            // The character/phone inventory can place its discard target alongside the chat
            // column. Reserve one actual slot height above the base HUD for that local state.
            if (GameplayMenu.InstanceExists && GameplayMenu.Instance.IsOpen)
                bottom = Mathf.Max(bottom + Mathf.Abs(max.y - min.y) + Margin, max.y - bounds.yMin + Margin);
            else if (max.x > left && min.x < bounds.xMax - Margin)
                bottom = Mathf.Max(bottom, max.y - bounds.yMin + Margin);
        }
        return Mathf.Min(bottom, Mathf.Max(Margin, bounds.height - 2 * line - Margin));
    }

    void Layout(bool resized)
    {
        bool pinned = !open || scrollTop >= Math.Max(0, total - viewHeight) - 1;
        long anchor = 0;
        float within = 0;
        if (!pinned)
            foreach (var r in rows)
                if (r.Y + r.Height > scrollTop) { anchor = r.Id; within = scrollTop - r.Y; break; }
        rows.Clear();
        if (resized) cache.Clear();
        total = 0;
        foreach (var (item, arrived) in model.Rows)
        {
            if (!cache.TryGetValue(item.Sequence, out var r))
            {
                string markup = Rules.Markup(item);
                r = new Row { Id = item.Sequence, Markup = markup, System = item.System };
                float h = measure.GetPreferredValues(markup, Math.Max(8, width - Pad * 2 - Gutter), 65536).y;
                r.Height = Mathf.Max(line, Mathf.Ceil(h)) + (item.System ? 6 : 0);
                cache[item.Sequence] = r;
            }
            r.Arrival = arrived;
            r.Y = total;
            rows.Add(r);
            total += r.Height;
        }
        if (cache.Count > rows.Count)
        {
            long first = rows.Count > 0 ? rows[0].Id : long.MaxValue;
            foreach (long id in new List<long>(cache.Keys)) if (id < first) cache.Remove(id);
        }
        scrollTop = pinned ? Math.Max(0, total - viewHeight) :
            cache.TryGetValue(anchor, out var saved) ? saved.Y + Mathf.Min(within, saved.Height - 1) : 0;
        revision = model.Revision;
    }

    void Scroller(float inputHeight)
    {
        float range = Math.Max(0, total - viewHeight);
        bool show = open && range > .5f;
        track.gameObject.SetActive(show);
        if (!show) { dragging = false; return; }
        track.anchoredPosition = new(width - 6, inputHeight);
        track.sizeDelta = new(4, viewHeight);
        float knob = Mathf.Clamp(viewHeight * viewHeight / total, 12, viewHeight);
        float travel = viewHeight - knob;
        var mouse = Mouse.current;
        if (mouse != null)
        {
            float wheel = mouse.scroll.ReadValue().y;
            if (wheel != 0) scrollTop -= Math.Sign(wheel) * line * 2;
            var camera = hud.canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : hud.canvas.worldCamera;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(track, mouse.position.ReadValue(), camera, out var pt))
            {
                float y = viewHeight - pt.y, start = travel * scrollTop / range;
                if (mouse.leftButton.wasPressedThisFrame && pt.x >= -5 && pt.x <= 9 && y >= 0 && y <= viewHeight)
                {
                    dragging = true;
                    dragOffset = y >= start && y <= start + knob ? y - start : knob / 2;
                }
                if (!mouse.leftButton.isPressed) dragging = false;
                if (dragging && travel > 0) scrollTop = range * (y - dragOffset) / travel;
            }
        }
        scrollTop = Mathf.Clamp(scrollTop, 0, range);
        thumb.sizeDelta = new(4, knob);
        thumb.anchoredPosition = new(0, travel * (1 - scrollTop / range));
    }

    Slot NewSlot()
    {
        var r = Box("Message", viewport, TopLeft);
        Fill(r, new Color(.045f, .055f, .065f, Settings.Opacity));
        var s = new Slot { Rect = r, Group = r.gameObject.AddComponent<CanvasGroup>(), Text = Label("Text", r) };
        s.Group.blocksRaycasts = false;
        s.Group.interactable = false;
        s.Above = Box("Separator", r, TopLeft);
        s.Below = Box("Separator", r, BottomLeft);
        foreach (var edge in new[] { s.Above, s.Below }) Fill(edge, new Color(.8f, .85f, .88f, .28f));
        slots.Add(s);
        return s;
    }
    void Render(double now)
    {
        int used = 0;
        // Binary search the first visible message. Only eight lines' worth of objects are active.
        int lo = 0, hi = rows.Count;
        while (lo < hi)
        {
            int mid = (lo + hi) / 2;
            if (rows[mid].Y + rows[mid].Height <= scrollTop) lo = mid + 1; else hi = mid;
        }
        for (int i = lo; i < rows.Count; i++)
        {
            var r = rows[i];
            if (r.Y >= scrollTop + viewHeight) break;
            float alpha = open ? 1 : Rules.Alpha(now - r.Arrival, Settings.Hold, Settings.Fade);
            if (alpha <= 0) continue;
            var s = used < slots.Count ? slots[used] : NewSlot();
            used++;
            if (!s.Rect.gameObject.activeSelf) s.Rect.gameObject.SetActive(true);
            if (s.Alpha != alpha) { s.Group.alpha = alpha; s.Alpha = alpha; }
            float y = scrollTop - r.Y - Math.Max(0, viewHeight - total);
            if (s.Y != y) { s.Rect.anchoredPosition = new(0, y); s.Y = y; }
            if (s.Id != r.Id || s.Width != width)
            {
                s.Rect.sizeDelta = new(width, r.Height);
                s.Text.text = r.Markup;
                s.Id = r.Id;
                s.Width = width;
                s.Above.gameObject.SetActive(r.System);
                s.Below.gameObject.SetActive(r.System);
                Stretch(s.Text.rectTransform, Pad, r.System ? 3 : 0, Pad + Gutter, r.System ? 3 : 0);
                if (r.System)
                {
                    s.Above.sizeDelta = s.Below.sizeDelta = new(width - 2 * Pad - Gutter, 1);
                    s.Above.anchoredPosition = new(Pad, -1);
                    s.Below.anchoredPosition = new(Pad, 1);
                }
            }
        }
        for (int i = used; i < slots.Count; i++)
            if (slots[i].Rect.gameObject.activeSelf) slots[i].Rect.gameObject.SetActive(false);
    }

    internal void Dispose() { try { Close(); } finally { if (root) Object.Destroy(root.gameObject); } }
}




