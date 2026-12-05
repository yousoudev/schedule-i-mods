using System;
using System.Collections.Generic;
using System.Globalization;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Il2CppScheduleOne.UI;
using Il2CppScheduleOne.UI.Items;
using Il2CppTMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace S1DealerTracker;

internal sealed class TrackerPanel
{
    const float Icon = 37, Portrait = 40, Gap = 2;
    const float BadgePadX = 2, BadgePadY = 1;
    internal readonly RectTransform Root;
    readonly HUD hud;
    readonly RectTransform canvas;
    readonly TextMeshProUGUI quantityTemplate;
    readonly Image background;
    readonly List<Row> rows = new();
    readonly List<Graphic> obstacles = new();
    readonly Il2CppStructArray<Vector3> corners = new(4);
    LayoutState previous;
    int revision = -1;

    sealed class Cell
    {
        internal RectTransform Rect;
        internal Image Icon;
        internal RectTransform Badge;
        internal TextMeshProUGUI Label;
        internal long Units = -1;
    }
    sealed class Row
    {
        internal RectTransform Rect;
        internal Image Face;
        internal readonly List<Cell> Cells = new();
    }
    readonly record struct LayoutState(float Width, float Height, float X, float Y, float Scale, float Alpha, int Columns);

    internal TrackerPanel(HUD hud)
    {
        this.hud = hud;
        canvas = hud.canvasRect;
        quantityTemplate = ItemUIManager.Instance.DefaultItemUIPrefab.QuantityLabel;
        Root = Box("S1DealerTracker", canvas);
        try
        {
            var group = Root.gameObject.AddComponent<CanvasGroup>();
            group.interactable = group.blocksRaycasts = false;
            background = Root.gameObject.AddComponent<Image>();
            background.raycastTarget = false;
            var source = hud.topScreenText_Background ? hud.topScreenText_Background.GetComponent<Image>() : null;
            if (source)
            {
                background.material = source.material;
                background.color = source.color;
            }
            else background.color = hud.blackOverlay.color;
            for (int i = 0; i < canvas.childCount; i++)
            {
                var rect = canvas.GetChild(i).TryCast<RectTransform>();
                if (!rect || rect == Root || rect.anchorMin.x < .8f || rect.anchorMin.y < .8f) continue;
                foreach (var g in rect.GetComponentsInChildren<Graphic>(true)) obstacles.Add(g);
            }
            if (hud.CrimeStatusUI && hud.CrimeStatusUI.CrimeStatusContainer)
                foreach (var g in hud.CrimeStatusUI.CrimeStatusContainer.GetComponentsInChildren<Graphic>(true))
                    obstacles.Add(g);
            Root.gameObject.SetActive(false);
        }
        catch { Object.Destroy(Root.gameObject); throw; }
    }

    static RectTransform Box(string name, RectTransform parent)
    {
        var obj = new GameObject(name, new Il2CppSystem.Type[] { Il2CppType.Of<RectTransform>() });
        var rect = obj.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one;
        rect.localScale = Vector3.one;
        return rect;
    }

    static Image NewImage(string name, RectTransform parent)
    {
        var image = Box(name, parent).gameObject.AddComponent<Image>();
        image.preserveAspect = true;
        image.raycastTarget = false;
        return image;
    }

    Row NewRow()
    {
        var row = new Row { Rect = Box("Dealer", Root) };
        row.Face = NewImage("Portrait", row.Rect);
        row.Face.rectTransform.sizeDelta = new(Portrait, Portrait);
        rows.Add(row);
        return row;
    }

    Cell NewCell(Row row)
    {
        var rect = Box("Product", row.Rect);
        var cell = new Cell { Rect = rect, Icon = NewImage("Icon", rect) };
        rect.sizeDelta = new(Icon, Icon);
        var art = cell.Icon.rectTransform;
        art.anchorMin = art.anchorMax = art.pivot = new(.5f, .5f);
        art.anchoredPosition = Vector2.zero;
        art.sizeDelta = new(Icon * 1.25f, Icon * 1.25f);
        cell.Badge = Box("Count background", rect);
        cell.Badge.pivot = Vector2.zero;
        var plate = cell.Badge.gameObject.AddComponent<Image>();
        var tint = hud.blackOverlay.color;
        tint.a = .84f;
        plate.color = tint;
        plate.raycastTarget = false;
        // The source GameObject also carries the original font material and UI effects.
        var label = Object.Instantiate(quantityTemplate, rect, false);
        label.name = "Units";
        label.gameObject.SetActive(true);
        label.enabled = true;
        label.raycastTarget = false;
        label.alignment = TextAlignmentOptions.BottomRight;
        label.enableWordWrapping = false;
        label.enableAutoSizing = true;
        label.fontSizeMax = 14;
        label.fontSizeMin = 5;
        label.margin = Vector4.zero;
        var lr = label.rectTransform;
        lr.anchorMin = Vector2.zero;
        lr.anchorMax = Vector2.one;
        lr.pivot = new(1, 0);
        lr.offsetMin = new(BadgePadX, BadgePadY);
        lr.offsetMax = new(-BadgePadX, 0);
        lr.localScale = Vector3.one;
        cell.Label = label;
        row.Cells.Add(cell);
        return cell;
    }

    float ClearTop(float right, float width)
    {
        float top = 0;
        var area = canvas.rect;
        foreach (var graphic in obstacles)
        {
            if (!graphic || !graphic.isActiveAndEnabled || graphic.color.a <= .01f ||
                graphic.canvasRenderer.GetInheritedAlpha() <= .01f) continue;
            var rect = graphic.rectTransform;
            rect.GetWorldCorners(corners);
            var lo = canvas.InverseTransformPoint(corners[0]);
            var hi = canvas.InverseTransformPoint(corners[2]);
            float bottom = area.yMax - lo.y;
            if (hi.x <= area.xMax - right - width || lo.x >= area.xMax - right ||
                area.yMax - hi.y > area.height * .3f || bottom < 0 || bottom > area.height * .48f) continue;
            top = Math.Max(top, bottom + Gap);
        }
        return top;
    }

    static void SetCount(Cell cell, long units)
    {
        if (cell.Units == units) return;
        cell.Units = units;
        var label = cell.Label;
        label.text = units.ToString(CultureInfo.InvariantCulture) + "x";
        // Measure the actual glyphs after TMP auto-sizing, including the trailing x.
        label.ForceMeshUpdate();
        var ink = label.bounds;
        var origin = label.rectTransform.localPosition;
        cell.Badge.anchoredPosition = new(origin.x + ink.min.x - BadgePadX, origin.y + ink.min.y - BadgePadY);
        cell.Badge.sizeDelta = new(ink.size.x + 2 * BadgePadX, ink.size.y + 2 * BadgePadY);
    }

    internal void Hide()
    {
        if (Root && Root.gameObject.activeSelf) Root.gameObject.SetActive(false);
    }

    internal void Render(List<DealerInventory> dealers, int version)
    {
        if (dealers.Count == 0) { Hide(); return; }
        var area = canvas.rect;
        float scale = Settings.Number(Settings.Scale, 1, .5f, 2.5f);
        float right = Mathf.Clamp(Settings.Number(Settings.OffsetX, 0, -4096, 4096), 0, area.width * .7f);
        float maxWidth = Math.Min(area.width * .36f, area.width - right);
        int columns = Math.Max(1, (int)((maxWidth / scale - Portrait) / (Icon + Gap)));
        int maxProducts = 0, bands = 0;
        foreach (var dealer in dealers)
        {
            int products = dealer.Stock.Products.Count;
            maxProducts = Math.Max(maxProducts, products);
            bands += Math.Max(1, (products + columns - 1) / columns);
        }
        float width = Portrait + Math.Min(columns, maxProducts) * (Icon + Gap);
        float height = bands * (Portrait + Gap) - Gap;
        float clearance = ClearTop(right, width * scale);
        float top = Math.Max(clearance, Mathf.Clamp(Settings.Number(Settings.OffsetY, 0, -4096, 4096), 0, area.height * .7f));
        scale = Math.Min(scale, Math.Min(maxWidth / width, (area.height - top) / height));
        var state = new LayoutState(area.width, area.height, right, top, scale,
            Settings.Number(Settings.Opacity, .38f, 0, 1), columns);
        if (!Root.gameObject.activeSelf) Root.gameObject.SetActive(true);
        if (previous == state && revision == version) return;
        previous = state;
        revision = version;
        Root.anchoredPosition = new(-right, -top);
        Root.localScale = new(scale, scale, 1);
        Root.sizeDelta = new(width, height);
        var color = background.color;
        color.a = state.Alpha;
        background.color = color;
        float y = 0;
        for (int r = 0; r < dealers.Count; r++)
        {
            var data = dealers[r];
            var products = data.Stock.Products;
            int lines = Math.Max(1, (products.Count + columns - 1) / columns);
            var row = r < rows.Count ? rows[r] : NewRow();
            row.Rect.name = data.Id;
            row.Rect.gameObject.SetActive(true);
            row.Rect.anchoredPosition = new(0, -y);
            row.Rect.sizeDelta = new(width, Portrait);
            row.Face.rectTransform.anchoredPosition = new(0, -(lines - 1) * (Portrait + Gap));
            var face = data.Dealer.MugshotSprite;
            if (row.Face.sprite != face) row.Face.sprite = face;
            row.Face.enabled = !!face;
            for (int j = 0; j < products.Count; j++)
            {
                var cell = j < row.Cells.Count ? row.Cells[j] : NewCell(row);
                var product = products[j];
                cell.Rect.name = product.Id;
                int line = j / columns;
                int onLine = Math.Min(columns, products.Count - line * columns);
                int fromRight = onLine - 1 - j % columns;
                cell.Rect.gameObject.SetActive(true);
                cell.Rect.anchoredPosition =
                    new(-(Portrait + Gap + fromRight * (Icon + Gap)), -(line * (Portrait + Gap) + (Portrait - Icon) / 2));
                var sprite = data.Icon(product.Id);
                if (cell.Icon.sprite != sprite) cell.Icon.sprite = sprite;
                cell.Icon.enabled = !!sprite;
                SetCount(cell, product.Units);
            }
            for (int j = products.Count; j < row.Cells.Count; j++) row.Cells[j].Rect.gameObject.SetActive(false);
            y += lines * (Portrait + Gap);
        }
        for (int r = dealers.Count; r < rows.Count; r++) rows[r].Rect.gameObject.SetActive(false);
    }

    internal bool Attached(HUD current) => Root && hud == current && canvas == current.canvasRect;
    internal void Dispose() { if (Root) Object.Destroy(Root.gameObject); }
}
