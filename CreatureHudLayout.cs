using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace CreatureManager;

internal readonly struct CreatureHudLayout
{
    internal const int RegularStarSize = 16;
    internal const int RegularEffectSize = 17;
    internal const float RegularEdgeOutset = 2.5f;
    private const int CompactStarSize = 11;
    private const int BossIconSize = 28;
    private const int BossColumns = 10;
    internal readonly bool Boss, NumberBadge;
    internal readonly int StarColumns, ModifierColumns, Stars, Modifiers;
    internal int EffectSize => Boss ? BossIconSize : RegularEffectSize;
    internal int StarSize => Boss ? BossIconSize : Stars >= 3 ? CompactStarSize : RegularStarSize;
    internal float EdgeOutset => Boss ? 0f : RegularEdgeOutset;
    internal int EffectPitch => Boss ? BossIconSize + 1 : RegularEffectSize;
    internal int StarPitch => StarSize + (Boss || Stars >= 3 ? 1 : 0);
    internal int StarHeight => Height(Stars, StarColumns, StarPitch, StarSize);
    internal int ModifierHeight => Height(Modifiers, ModifierColumns, EffectPitch, EffectSize);
    internal int ContentHeight => Math.Max(StarHeight, ModifierHeight);
    internal int StatusStart => Boss ? ModifierHeight : ContentHeight;

    internal CreatureHudLayout(bool boss, float width, int stars, int modifiers)
    {
        Boss = boss;
        // A custom boss bar may be narrower than the stock 600-unit bar.
        float halfWidth = (width - 4f) * .5f;
        StarColumns = boss ? Math.Max(1, Math.Min(BossColumns, (int)((halfWidth + 1f) / (BossIconSize + 1)))) : 3;
        ModifierColumns = boss ? StarColumns : 4;
        // Bound native UI allocations even when another mod supplies an arbitrary level.
        NumberBadge = stars > (boss ? 100 : 9);
        Stars = NumberBadge ? 1 : stars;
        Modifiers = modifiers;
    }

    private static int Height(int count, int columns, int pitch, int size) =>
        count == 0 ? 0 : (count - 1) / columns * pitch + size;

    internal static int RightColumn(int index, int count, int columns) =>
        index % columns + 1 - Math.Min(columns, count - index / columns * columns);

    internal Vector2 ModifierPosition(int index) =>
        new(RightColumn(index, Modifiers, ModifierColumns) * EffectPitch, -(index / ModifierColumns) * EffectPitch);

    internal Vector2 StarPosition(int index) =>
        new((index % StarColumns) * StarPitch + StarSize * .5f, -(index / StarColumns) * StarPitch - StarSize * .5f);
}

// One view per content transform. Both standalone and PoV use the same slots.
internal sealed class CreatureHudIconGrid
{
    private RectTransform? root;
    private readonly List<Image> icons = new();
    private int visible;
    private int previousColumns;
    private int previousSize;
    internal void ClearSprites()
    {
        foreach (Image image in icons)
            if (image != null) image.sprite = null;
    }

    internal void Hide()
    {
        if (root != null && root.gameObject.activeSelf) root.gameObject.SetActive(false);
    }

    internal void Draw(RectTransform content, CreatureHudLayout layout, List<Sprite>? pov, Image?[] cm)
    {
        if (layout.Modifiers == 0) { Hide(); return; }
        if (root == null)
        {
            const string name = "CreatureManager_ModifierGrid";
            root = content.Find(name) as RectTransform;
            if (root == null)
            {
                root = (RectTransform)new GameObject(name, typeof(RectTransform), typeof(LayoutElement)).transform;
                root.SetParent(content, false);
                root.GetComponent<LayoutElement>().ignoreLayout = true;
            }
            icons.Clear();
            for (int i = 0; i < root.childCount; ++i) icons.Add(root.GetChild(i).GetComponent<Image>());
            visible = icons.Count;
            previousColumns = 0;
            root.anchorMin = root.anchorMax = root.pivot = Vector2.one;
            root.anchoredPosition = Vector2.zero;
        }
        if (!root.gameObject.activeSelf) root.gameObject.SetActive(true);
        Vector2 size = new((layout.ModifierColumns - 1) * layout.EffectPitch + layout.EffectSize, layout.ModifierHeight);
        if (root.sizeDelta != size) root.sizeDelta = size;
        bool place = previousColumns != layout.ModifierColumns || previousSize != layout.EffectSize || visible != layout.Modifiers;
        int index = 0;
        if (pov != null) foreach (Sprite sprite in pov) SetIcon(index++, sprite, Color.white, layout, place);
        foreach (Image? icon in cm)
            if (icon != null && icon.enabled && icon.sprite != null) SetIcon(index++, icon.sprite, icon.color, layout, place);
        for (int i = index; i < visible; i++) if (icons[i] != null) icons[i].gameObject.SetActive(false);
        visible = index;
        previousColumns = layout.ModifierColumns;
        previousSize = layout.EffectSize;
    }

    private void SetIcon(int index, Sprite sprite, Color color, CreatureHudLayout layout, bool place)
    {
        if (index == icons.Count || icons[index] == null)
        {
            Image added = new GameObject("Modifier", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            added.rectTransform.SetParent(root, false);
            added.raycastTarget = false;
            added.preserveAspect = true;
            if (index == icons.Count) icons.Add(added);
            else { icons[index] = added; added.rectTransform.SetSiblingIndex(index); }
            place = true;
        }
        Image image = icons[index];
        if (!image.gameObject.activeSelf) image.gameObject.SetActive(true);
        if (image.sprite != sprite) image.sprite = sprite;
        if (image.color != color) image.color = color;
        if (!place) return;
        RectTransform rect = image.rectTransform;
        Vector2 size = new(layout.EffectSize, layout.EffectSize);
        if (rect.sizeDelta != size) rect.sizeDelta = size;
        if (rect.anchorMin != Vector2.one) rect.anchorMin = Vector2.one;
        if (rect.anchorMax != Vector2.one) rect.anchorMax = Vector2.one;
        if (rect.pivot != Vector2.one) rect.pivot = Vector2.one;
        Vector2 position = layout.ModifierPosition(index);
        if (rect.anchoredPosition != position) rect.anchoredPosition = position;
    }
}
