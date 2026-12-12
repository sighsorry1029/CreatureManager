using System;
using System.Collections.Generic;
using System.Reflection;
using System.Linq;
using UnityEngine;

internal static class HudLayoutContracts
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    internal static void Run(Assembly plugin)
    {
        Type layout = plugin.GetType("CreatureManager.CreatureHudLayout", true)!;
        object Make(bool boss, float width, int stars, int modifiers) =>
            Activator.CreateInstance(layout, Members, null, new object[] { boss, width, stars, modifiers }, null)!;
        Vector2 Point(object view, string method, int i) =>
            (Vector2)layout.GetMethod(method, Members)!.Invoke(view, new object[] { i })!;
        int Depth(object view, string property) => (int)layout.GetProperty(property, Members)!.GetValue(view)!;
        void Check(bool result, string reason)
        {
            if (!result) throw new InvalidOperationException("HUD layout: " + reason);
        }
        Type manager = plugin.GetType("CreatureManager.CreatureModifierManager", true)!;
        var mode = plugin.GetType("CreatureManager.CreatureManagerPlugin+ModifierIconLayout", true)!;
        var mask = Enum.Parse(manager.GetNestedType("ModifierMask", BindingFlags.NonPublic)!, "Reflection");
        Array Slots(string name) => (Array)manager.GetMethod("BuildHudModifierSlots", BindingFlags.Static | BindingFlags.NonPublic)!
            .Invoke(null, new object[] { mask, 0f, 0f, Enum.Parse(mode, name) })!;
        Check(Convert.ToInt32(Enum.Parse(mode, "FixedCategorySlots")) == 0 &&
              Convert.ToInt32(Enum.Parse(mode, "RightPacked")) == 1, "saved layout values");
        Check(Slots("FixedCategorySlots").GetValue(1) != null && Slots("RightPacked").GetValue(0) != null,
            "standalone defense icon stays in its category or packs to the first slot");
        mask = Enum.Parse(mask.GetType(), "Fire,AttackSpeed,Deathward,Reflection,Exposed,Weakened,Swift,Homing");
        foreach (string name in new[] { "FixedCategorySlots", "RightPacked" })
        {
            object[] slots = Slots(name).Cast<object>().ToArray();
            Check(slots.Length == 8 && slots.All(slot => slot != null) && slots.Distinct().Count() == 8, "all eight CM icons in " + name);
            if (name == "FixedCategorySlots")
            {
                string[] keys = slots.Select(slot => (string)slot.GetType().GetProperty("Key", Members)!.GetValue(slot)!).ToArray();
                Check(keys.SequenceEqual(new[] { "fire", "deathward", "exposed", "swift", "attackSpeed", "reflection", "weakened", "homing" }),
                    "first row anchors the four categories and second row holds the extras");
            }
        }
        var icon = manager.GetMethod("ModifierIconPixels", BindingFlags.Static | BindingFlags.NonPublic)!;
        foreach (string key in new[] { "exposed", "weakened", "withered", "crippling", "disruptive", "adrenalineDrain",
                     "corrosive", "disorienting", "blinding", "blink", "voidcaller", "deathward" })
        {
            var pixels = (Color32[])icon.Invoke(null, new object[] { key })!;
            Check(pixels.Length == 64 * 64 && pixels.Any(p => p.a != 0 && (p.r != p.g || p.g != p.b)),
                key + " has a visible full-color icon");
        }
        var two = Make(false, 100, 2, 4);
        var three = Make(false, 100, 3, 4);
        var nine = Make(false, 100, 9, 4);
        var ten = Make(false, 100, 10, 4);
        Check(Depth(Make(false, 100, 0, 4), "StarHeight") == 0 && Point(two, "StarPosition", 1) == new Vector2(24, -8),
            "ordinary zero and two stars");
        Check(Point(three, "StarPosition", 2) == new Vector2(29.5f, -5.5f) &&
              Point(nine, "StarPosition", 8) == new Vector2(29.5f, -29.5f), "three columns of small stars");
        Check(Depth(nine, "StarHeight") == 35 && Depth(nine, "ModifierHeight") == 17 &&
              Depth(nine, "EffectSize") == 17 && Depth(nine, "EffectPitch") == 17 && Depth(nine, "StatusStart") == 35,
            "compact stars reserve height independently from ordinary modifiers and statuses");
        Check(Depth(ten, "StarHeight") == 16 && Depth(ten, "StarSize") == 16, "full-size ten-star badge");
        var boss = Make(true, 600, 12, 13);
        Check(Point(boss, "StarPosition", 10) == new Vector2(14, -43), "boss stars wrap down");
        Check(Point(boss, "ModifierPosition", 10) == new Vector2(-58, -29) &&
              Point(boss, "ModifierPosition", 12) == new Vector2(0, -29), "short last boss row aligns right");
        Check(Depth(boss, "EffectSize") == 28 && Depth(boss, "EffectPitch") == 29 &&
              Depth(boss, "StatusStart") == 57, "28-unit boss icons keep a one-unit gap");
        Check(Point(Make(true, 581, 10, 0), "StarPosition", 9) == new Vector2(14, -43) &&
              Point(Make(true, 582, 10, 0), "StarPosition", 9) == new Vector2(275, -14),
            "boss columns account for 28-unit icons, gaps and central clearance");
        var uneven = Make(true, 600, 23, 4);
        Check(Depth(uneven, "StatusStart") == 28 && Depth(uneven, "ContentHeight") == 86, "independent boss columns");
        foreach ((bool bossBar, int limit) in new[] { (false, 9), (true, 100) })
        {
            object At(int n) => Make(bossBar, bossBar ? 600 : 100, n, 0);
            Check(!(bool)layout.GetField("NumberBadge", Members)!.GetValue(At(limit))! &&
                  (bool)layout.GetField("NumberBadge", Members)!.GetValue(At(limit + 1))!, "star badge threshold " + limit);
        }
        foreach (var count in new[] { 0, 1, 4, 5, 8, 12, 46, 50 })
        {
            var classic = Make(false, 100, 0, count);
            var occupied = new HashSet<Vector2>();
            for (int i = 0; i < count; i++)
            {
                Vector2 xy = Point(classic, "ModifierPosition", i);
                Check(occupied.Add(xy) && xy.x >= -51 && xy.x <= 0 && xy.y <= 0 &&
                      -xy.y + 17 <= Depth(classic, "ContentHeight"), "compact slot bounds");
                if (i == count - 1 || i % 4 == 3) Check(xy.x == 0, "compact row right edge");
            }
        }
        System.Console.WriteLine("HUD layout passed: ordinary star tiers, fixed and packed modifiers, narrow boss bars, status sizes and row depths.");
    }
}
