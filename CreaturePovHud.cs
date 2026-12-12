using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Resources;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace CreatureManager;

// Optional, presentation-only adapter. PoV still owns modifier selection, names,
// assets and ailments; CM owns the shared icon geometry and the level badge.
internal static class CreaturePovHud
{
    private static Harmony? _harmony;
    private static bool _enabled;
    private static Func<Character, long>? _modifiers;
    private static Func<int, Sprite>? _tile;
    private static Func<Character, IEnumerable>? _fusionSlots;
    private static Func<Character, long>? _fusionStamp;
    private static Func<int>? _iconPack;
    private static Func<object, string?>? _slotIcon;
    private static readonly Dictionary<string, string> SlotResources = new(StringComparer.Ordinal);
    private static IDictionary? _foreignRows;
    private static Func<object, RectTransform>? _foreignRoot;
    private static readonly List<(long Mask, int Tile, string? Resource)> Catalog = new();
    private static Assembly? _iconAssembly;
    private static Func<Texture2D, byte[], bool, bool>? _loadImage;
    // Bounded by the installed PoV catalog. Reused across worlds; only CM-created
    // sprites/textures are released when this adapter is removed. Atlas sprites are borrowed.
    private static readonly Dictionary<string, (Texture2D Texture, Sprite Sprite)> OwnedIcons = new(StringComparer.Ordinal);
    private static ConditionalWeakTable<GameObject, Row> Rows = new();

    internal sealed class Row
    {
        internal readonly List<Sprite> Sprites = new();
        internal RectTransform? Content;
        internal CreatureHudIconGrid? Grid;
        internal CreatureHudLayout Layout;
        internal RectTransform? Resistance, Statuses, StatusParent;
        internal readonly List<(RectTransform Slot, Text? Counter)> StatusSlots = new();
        internal readonly List<(RectTransform Slot, Text? Counter)> ActiveStatuses = new();
        internal long Mask, FusionStamp;
        internal int IconPack;
        internal bool HasMask;
        internal float NextRefresh, ResistanceOffset;
        internal bool Ready;
    }

    internal static bool Enabled => _enabled;

    internal static void Install(Assembly assembly, bool allowed)
    {
        if (!allowed) return; // Another star provider keeps its existing HUD policy.
        Type hud = assembly.GetType("PassiveTree.RarityHud", true)!;
        Type mods = assembly.GetType("PassiveTree.RarityMods", true)!;
        Type bits = CreaturePovCompatibility.ModifierType(mods);
        MethodInfo on = Method(mods, "On", bits, typeof(Character));
        _modifiers = CreaturePovCompatibility.ModifierReader(on);
        MethodInfo icons = Method(hud, "Icons", typeof(void), typeof(EnemyHud.HudData), typeof(Character));
        Type? fusion = assembly.GetType("PassiveTree.RarityFusion");
        if (fusion != null)
            InstallFusionIcons(assembly, hud, fusion, icons, on);
        else
            InstallCatalogIcons(assembly, mods, bits);
        _iconAssembly = assembly;
        _loadImage = (Func<Texture2D, byte[], bool, bool>)Delegate.CreateDelegate(typeof(Func<Texture2D, byte[], bool, bool>),
            Method(typeof(ImageConversion), "LoadImage", typeof(bool), typeof(Texture2D), typeof(byte[]), typeof(bool)));
        FieldInfo rows = AccessTools.DeclaredField(hud, "rows");
        FieldInfo root = AccessTools.DeclaredField(hud.GetNestedType("Row", BindingFlags.NonPublic), "Root");
        if (rows == null || !rows.IsStatic || !typeof(IDictionary).IsAssignableFrom(rows.FieldType) || root?.FieldType != typeof(RectTransform))
            throw new NotSupportedException("PoV modifier row lifecycle changed");
        _foreignRows = (IDictionary)rows.GetValue(null);
        var row = Expression.Parameter(typeof(object));
        _foreignRoot = Expression.Lambda<Func<object, RectTransform>>(Expression.Field(Expression.Convert(row, root.DeclaringType!), root), row).Compile();
        Type ailments = assembly.GetType("PassiveTree.UI.AilmentHudBridge", true)!;
        MethodInfo? shelve = fusion == null ? null : Method(ailments, "Shelve", typeof(void), typeof(GameObject));
        MethodInfo draw = Method(ailments, "Draw", typeof(bool), typeof(EnemyHud.HudData), typeof(Character));
        Type view = assembly.GetType("PathOfValheiman.AilmentHud.AilmentHudView", true)!;
        MethodInfo apply = AccessTools.DeclaredMethod(view, "Apply");
        if (apply == null || apply.IsStatic || apply.ReturnType != typeof(void))
            throw new NotSupportedException("PoV status HUD lifecycle changed");
        RequireCall(draw, apply);
        var layoutNames = new HashSet<string>(view.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .SelectMany(ctor => PatchProcessor.GetOriginalInstructions(ctor))
            .Where(code => code.operand is string).Select(code => (string)code.operand));
        if (!layoutNames.IsSupersetOf(new[] { "PoV_AilmentHud", "Statuses", "Count" }))
            throw new NotSupportedException("PoV status HUD hierarchy changed");
        RequireCall(Method(hud.GetNestedType("EnemyHud_UpdateHuds_Rarity", BindingFlags.NonPublic)!, "Postfix", typeof(void), typeof(EnemyHud)), icons);
        RequireCall(Method(assembly.GetType("PassiveTree.UI.GaugeHud+UpdateHuds", true)!, "Postfix", typeof(void), typeof(EnemyHud)), draw);
        _harmony = new Harmony("sighsorry.CreatureManager.PoV.Hud");
        _harmony.Patch(icons, prefix: new HarmonyMethod(typeof(CreaturePovHud), nameof(IconsPrefix)));
        if (shelve != null) _harmony.Patch(shelve, prefix: new HarmonyMethod(typeof(CreaturePovHud), nameof(BeforeShelve)));
        _harmony.Patch(draw, postfix: new HarmonyMethod(typeof(CreaturePovHud), nameof(StatusPostfix)));
        RebuildCaller();
        _enabled = true;
    }

    private static void InstallFusionIcons(Assembly assembly, Type hud, Type fusion, MethodInfo icons, MethodInfo on)
    {
        Type slot = fusion.GetNestedType("Slot") ?? throw new NotSupportedException("PoV fusion slot type changed");
        FieldInfo? icon = slot.GetField("Icon");
        Type pack = hud.GetNestedType("IconPack") ?? throw new NotSupportedException("PoV icon pack type changed");
        if (!slot.IsValueType || icon?.FieldType != typeof(string) || icon.IsStatic || !pack.IsEnum)
            throw new NotSupportedException("PoV fusion icon representation changed");
        MethodInfo slots = Method(fusion, "Slots", typeof(List<>).MakeGenericType(slot), typeof(Character));
        MethodInfo stamp = Method(fusion, "Stamp", typeof(long), typeof(Character));
        MethodInfo chosen = Method(hud, "get_ChosenPack", pack);
        RequireCall(icons, slots);
        RequireCall(icons, stamp);
        RequireCall(icons, on);
        Type registry = assembly.GetType("PassiveTree.UI.IconRegistry", true)!;
        MethodInfo maybe = Method(registry, "Maybe", typeof(Sprite), typeof(string));
        MethodInfo has = Method(registry, "Has", typeof(bool), typeof(string));
        MethodInfo get = Method(registry, "Get", typeof(Sprite), typeof(string));
        RequireCall(icons, maybe);
        RequireCall(maybe, has);
        RequireCall(maybe, get);
        var literals = new HashSet<string>(PatchProcessor.GetOriginalInstructions(get).Select(code => code.operand).OfType<string>());
        if (!literals.IsSupersetOf(new[] { "enemymod", "enemymod2", "PassiveTree.enemymod.", "PassiveTree.enemymod2.", ".png" }))
            throw new NotSupportedException("PoV embedded modifier art lookup changed");
        if (!PatchProcessor.GetOriginalInstructions(icons).Any(code => code.LoadsField(icon)))
            throw new NotSupportedException("PoV fusion HUD icon source changed");

        var item = Expression.Parameter(typeof(object));
        _slotIcon = Expression.Lambda<Func<object, string?>>(Expression.Field(Expression.Unbox(item, slot), icon), item).Compile();
        _fusionSlots = (Func<Character, IEnumerable>)Delegate.CreateDelegate(typeof(Func<Character, IEnumerable>), slots);
        _fusionStamp = (Func<Character, long>)Delegate.CreateDelegate(typeof(Func<Character, long>), stamp);
        _iconPack = Expression.Lambda<Func<int>>(Expression.Convert(Expression.Call(chosen), typeof(int))).Compile();
        var registered = (Func<string, bool>)Delegate.CreateDelegate(typeof(Func<string, bool>), has);
        string[] resources = assembly.GetManifestResourceNames();
        foreach (string prefix in new[] { "enemymod", "enemymod2" })
        {
            string start = "PassiveTree." + prefix + ".";
            foreach (string resource in resources)
            {
                if (!resource.StartsWith(start, StringComparison.Ordinal) || !resource.EndsWith(".png", StringComparison.Ordinal)) continue;
                string key = prefix + ":" + resource.Substring(start.Length, resource.Length - start.Length - 4);
                if (registered(key)) SlotResources.Add(key, resource);
            }
        }
        if (SlotResources.Count == 0) throw new NotSupportedException("PoV fusion icon resources missing");
    }

    private static void InstallCatalogIcons(Assembly assembly, Type mods, Type bits)
    {
        _tile = (Func<int, Sprite>)Delegate.CreateDelegate(typeof(Func<int, Sprite>),
            Method(assembly.GetType("PassiveTree.UI.UiKit", true)!, "Tile", typeof(Sprite), typeof(int)));
        var map = (Dictionary<string, int>)AccessTools.DeclaredField(assembly.GetType("PassiveTree.IconMap", true), "ByGroup").GetValue(null);
        MethodInfo icon = Method(mods, "Icon", typeof(string), bits);
        MethodInfo each = Method(mods, "Each", typeof(IEnumerable<>).MakeGenericType(bits), bits);
        var resources = new HashSet<string>(assembly.GetManifestResourceNames(), StringComparer.Ordinal);
        Catalog.Clear();
        foreach (object bit in (IEnumerable)each.Invoke(null, new[] { Enum.ToObject(bits, -1L) })!)
        {
            string key = (string)icon.Invoke(null, new[] { bit })!;
            long mask = CreaturePovCompatibility.ModifierValue(bits, bit);
            if (key != null && map.TryGetValue(key, out int index)) Catalog.Add((mask, index, null));
            else if (key != null && key.StartsWith("enemymod:", StringComparison.Ordinal) &&
                     resources.Contains("PassiveTree." + key.Replace(':', '.') + ".png"))
                Catalog.Add((mask, -1, "PassiveTree." + key.Replace(':', '.') + ".png"));
            else throw new NotSupportedException("PoV modifier icon source changed: " + key);
        }
        if (Catalog.Count == 0) throw new NotSupportedException("PoV modifier icon catalog is empty");
    }

    private static MethodInfo Method(Type type, string name, Type returns, params Type[] parameters)
    {
        MethodInfo method = AccessTools.DeclaredMethod(type, name, parameters);
        if (method == null || !method.IsStatic || method.ReturnType != returns)
            throw new NotSupportedException($"PoV HUD contract changed: {type?.Name}.{name}");
        return method;
    }

    private static void RequireCall(MethodInfo caller, MethodInfo callee)
    {
        if (!PatchProcessor.GetOriginalInstructions(caller).Any(code => code.Calls(callee)))
            throw new NotSupportedException("PoV HUD caller changed: " + caller.DeclaringType?.FullName);
    }

    internal static Row? Read(Character character, EnemyHud.HudData hud)
    {
        if (!_enabled || hud.m_isMount || character.IsPlayer() || hud.m_gui == null) return null;
        Row row = Rows.GetValue(hud.m_gui, _ => new Row());
        row.Ready = false;
        if (Time.unscaledTime < row.NextRefresh) return row;
        row.NextRefresh = Time.unscaledTime + .25f;
        try
        {
            long mask = _modifiers!(character);
            long stamp = mask == 0 ? 0 : _fusionStamp?.Invoke(character) ?? 0;
            int pack = _iconPack?.Invoke() ?? 0;
            if (row.HasMask && mask == row.Mask && stamp == row.FusionStamp && pack == row.IconPack &&
                !row.Sprites.Any(sprite => sprite == null)) return row;
            row.Sprites.Clear();
            bool complete = true;
            if (_fusionSlots != null)
            {
                if (mask != 0)
                    foreach (object slot in _fusionSlots(character))
                    {
                        string? key = _slotIcon!(slot);
                        if (key == null) continue;
                        if (!SlotResources.TryGetValue(key, out string resource))
                            throw new NotSupportedException("PoV fusion icon source changed: " + key);
                        row.Sprites.Add(EmbeddedIcon(resource));
                    }
            }
            else
            {
                foreach (var entry in Catalog)
                {
                    if ((mask & entry.Mask) == 0) continue;
                    Sprite sprite = entry.Resource == null ? _tile!(entry.Tile) : EmbeddedIcon(entry.Resource);
                    if (sprite != null) row.Sprites.Add(sprite);
                    else complete = false; // Atlas may not be ready yet.
                }
            }
            row.FusionStamp = stamp;
            row.IconPack = pack;
            row.Mask = mask;
            row.HasMask = complete;
            return row;
        }
        catch (Exception ex)
        {
            _enabled = false;
            ClearRows();
            CreatureManagerPlugin.Log.LogWarning($"PoV combined HUD disabled until restart; original display retained: {ex.Message}");
            return null;
        }
    }

    private static Sprite EmbeddedIcon(string resource)
    {
        if (OwnedIcons.TryGetValue(resource, out var cached))
        {
            if (cached.Sprite != null && cached.Texture != null) return cached.Sprite;
            UnityEngine.Object.Destroy(cached.Sprite);
            UnityEngine.Object.Destroy(cached.Texture);
            OwnedIcons.Remove(resource);
        }
        using Stream stream = _iconAssembly!.GetManifestResourceStream(resource) ?? throw new MissingManifestResourceException(resource);
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        Texture2D? texture = null;
        Sprite? sprite = null;
        try
        {
            texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!_loadImage!(texture, bytes.ToArray(), true)) throw new InvalidDataException("Invalid PoV icon: " + resource);
            texture.name = resource;
            texture.filterMode = FilterMode.Bilinear;
            texture.wrapMode = TextureWrapMode.Clamp;
            sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(.5f, .5f), 100f, 0, SpriteMeshType.FullRect);
            if (sprite == null) throw new InvalidDataException("Could not create PoV icon: " + resource);
            sprite.name = resource;
            OwnedIcons.Add(resource, (texture, sprite));
            return sprite;
        }
        catch
        {
            if (sprite != null) UnityEngine.Object.Destroy(sprite);
            if (texture != null) UnityEngine.Object.Destroy(texture);
            throw;
        }
    }

    private static void ReleaseOwnedIcons()
    {
        // Clear references in surviving CM rows before releasing our native objects.
        if (EnemyHud.instance is EnemyHud enemyHud)
            foreach (EnemyHud.HudData hud in enemyHud.m_huds.Values)
                if (hud.m_gui != null && Rows.TryGetValue(hud.m_gui, out Row row))
                    row.Grid?.ClearSprites();
        foreach (var icon in OwnedIcons.Values)
        {
            UnityEngine.Object.Destroy(icon.Sprite);
            UnityEngine.Object.Destroy(icon.Texture);
        }
        OwnedIcons.Clear();
        _iconAssembly = null;
        _loadImage = null;
    }

    internal static void Hide(EnemyHud.HudData hud)
    {
        if (hud.m_gui != null && Rows.TryGetValue(hud.m_gui, out Row row))
        {
            row.Ready = false;
            row.Grid?.Hide();
            row.Grid = null;
            ResetStatusSlots(row);
        }
    }

    private static void BeforeShelve(GameObject __0)
    {
        if (__0 != null && Rows.TryGetValue(__0, out Row row)) ResetStatusSlots(row);
    }

    private static void ResetStatusSlots(Row row)
    {
        if (OwnsStatusSlots(row, row.StatusParent))
            foreach (var status in row.StatusSlots) if (status.Slot != null) status.Slot.localScale = Vector3.one;
        row.StatusSlots.Clear();
        row.ActiveStatuses.Clear();
        row.Statuses = row.StatusParent = null;
    }

    private static bool OwnsStatusSlots(Row row, RectTransform? parent) =>
        parent != null && row.Statuses != null && row.Statuses.parent != null && row.Statuses.parent.parent == parent;

    private static void StatusPostfix(EnemyHud.HudData hud, bool __result)
    {
        if (!_enabled || hud == null || hud.m_isMount || hud.m_gui == null || !Rows.TryGetValue(hud.m_gui, out Row row) || !row.Ready ||
            row.Content is not RectTransform content || content == null) return;
        if (!__result) { MoveResistance(row, float.PositiveInfinity); return; }
        GuiBar bar = hud.m_healthFast != null ? hud.m_healthFast : hud.m_healthFastFriendly;
        RectTransform? parent = bar != null ? bar.transform.parent as RectTransform : null;
        if (parent == null) return;
        if (row.StatusParent != parent || !OwnsStatusSlots(row, parent))
        {
            row.StatusParent = parent;
            row.Statuses = parent.Find("PoV_AilmentHud/Statuses") as RectTransform;
            row.StatusSlots.Clear();
            if (row.Statuses != null)
                for (int i = 0; i < row.Statuses.childCount; i++)
                    if (row.Statuses.GetChild(i) is RectTransform slot)
                        row.StatusSlots.Add((slot, slot.Find("Count")?.GetComponent<Text>()));
        }
        if (row.Statuses == null || !row.Statuses.gameObject.activeInHierarchy) { MoveResistance(row, float.PositiveInfinity); return; }
        row.ActiveStatuses.Clear();
        foreach (var status in row.StatusSlots)
        {
            if (status.Slot == null || !status.Slot.gameObject.activeSelf) continue;
            // PoV has just placed visible statuses in its own order. Preserve it
            // without allocating a List.Sort comparison wrapper each frame.
            int index = 0;
            while (index < row.ActiveStatuses.Count && row.ActiveStatuses[index].Slot.anchoredPosition.x < status.Slot.anchoredPosition.x) index++;
            row.ActiveStatuses.Insert(index, status);
        }
        int size = row.Layout.EffectSize;
        int step = row.Layout.EffectPitch;
        int columns = row.Layout.ModifierColumns;
        float bottom = float.PositiveInfinity, rowY = row.Layout.StatusStart + 2f, rowHeight = step;
        Vector3 contentScale = content.lossyScale;
        Vector3 parentScale = row.Statuses.lossyScale;
        if (!UsableScale(contentScale) || !UsableScale(parentScale))
        {
            MoveResistance(row, float.PositiveInfinity);
            return;
        }
        for (int i = 0; i < row.ActiveStatuses.Count; i++)
        {
            var status = row.ActiveStatuses[i];
            RectTransform slot = status.Slot;
            Vector3 scale = new(size / Math.Max(1f, slot.rect.width) * contentScale.x / parentScale.x,
                size / Math.Max(1f, slot.rect.height) * contentScale.y / parentScale.y, 1f);
            if (slot.localScale != scale) slot.localScale = scale;
            float offsetX = CreatureHudLayout.RightColumn(i, row.ActiveStatuses.Count, columns) * step;
            Vector3 position = content.TransformPoint(new Vector3(content.rect.xMax - size * .5f + offsetX,
                content.rect.yMax - rowY - size * .5f));
            if (slot.position != position) slot.position = position;
            float extent = size;
            Text? text = status.Counter;
            if (text != null && text.gameObject.activeSelf && !string.IsNullOrEmpty(text.text))
            {
                Vector3 counterBottom = text.rectTransform.TransformPoint(new Vector3(0f, text.rectTransform.rect.yMin));
                extent = Math.Max(extent, content.rect.yMax - rowY - content.InverseTransformPoint(counterBottom).y);
            }
            rowHeight = Math.Max(rowHeight, extent + 2f);
            if (row.Resistance != null)
            {
                Vector3 localBottom = new(0f, content.rect.yMax - rowY - extent);
                bottom = Math.Min(bottom, row.Resistance.parent.InverseTransformPoint(content.TransformPoint(localBottom)).y);
            }
            if ((i + 1) % columns == 0) { rowY += rowHeight; rowHeight = step; }
        }
        MoveResistance(row, bottom);
    }

    private static bool UsableScale(Vector3 scale) =>
        Math.Abs(scale.x) > .0001f && Math.Abs(scale.x) < float.PositiveInfinity &&
        Math.Abs(scale.y) > .0001f && Math.Abs(scale.y) < float.PositiveInfinity;

    internal static float ResistanceOffset(EnemyHud.HudData hud) => _enabled && hud.m_gui != null &&
        Rows.TryGetValue(hud.m_gui, out Row row) && row.Ready ? row.ResistanceOffset : 0f;

    internal static float? ContentHeight(EnemyHud.HudData hud) => _enabled && hud.m_gui != null &&
        Rows.TryGetValue(hud.m_gui, out Row row) && row.Ready && row.Content != null
            ? row.Content.sizeDelta.y : null;

    private static void MoveResistance(Row row, float statusBottom)
    {
        if (row.Resistance == null || !row.Resistance.gameObject.activeSelf) return;
        RectTransform resistance = row.Resistance;
        float baseTop = resistance.localPosition.y + resistance.rect.yMax + row.ResistanceOffset;
        float offset = float.IsPositiveInfinity(statusBottom) ? 0f : Math.Max(0f, baseTop - statusBottom + 2f);
        if (!Mathf.Approximately(offset, row.ResistanceOffset))
        {
            Vector3 position = resistance.localPosition;
            position.y += row.ResistanceOffset - offset;
            resistance.localPosition = position;
            row.ResistanceOffset = offset;
        }
    }

    private static bool IconsPrefix(EnemyHud.HudData hud)
    {
        if (!_enabled || hud == null || hud.m_isMount || hud.m_gui == null || !Rows.TryGetValue(hud.m_gui, out Row row) || !row.Ready) return true;
        object? foreign = _foreignRows![hud.m_gui];
        if (foreign != null)
        {
            RectTransform root = _foreignRoot!(foreign);
            if (root != null && root.gameObject.activeSelf) root.gameObject.SetActive(false);
        }
        return false;
    }

    internal static void ClearRows()
    {
        // PoV repositions its slots each draw, but does not restore their scale.
        // Reset surviving views before dropping the weak references.
        if (EnemyHud.instance is EnemyHud enemyHud)
            foreach (EnemyHud.HudData hud in enemyHud.m_huds.Values)
            {
                if (hud.m_gui != null && Rows.TryGetValue(hud.m_gui, out Row row) && row.Ready)
                    MoveResistance(row, float.PositiveInfinity);
                Hide(hud);
            }
        Rows = new ConditionalWeakTable<GameObject, Row>();
    }

    private static void RebuildCaller() => _harmony!.CreateProcessor(AccessTools.DeclaredMethod(typeof(EnemyHud), "UpdateHuds")).Patch();

    internal static void Remove()
    {
        _enabled = false;
        if (_harmony != null) { _harmony.UnpatchSelf(); RebuildCaller(); _harmony = null; }
        ReleaseOwnedIcons();
        ClearRows();
        Catalog.Clear();
        SlotResources.Clear();
        _fusionSlots = null; _slotIcon = null; _fusionStamp = null; _iconPack = null;
        _modifiers = null; _tile = null; _foreignRows = null; _foreignRoot = null;
    }
}
