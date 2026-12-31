using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Numerics;
using ExileCore2;
using ExileCore2.PoEMemory.Components;
using ExileCore2.PoEMemory.Elements.InventoryElements;
using ExileCore2.PoEMemory.MemoryObjects;
using ExileCore2.Shared.Enums;
using RectangleF = ExileCore2.Shared.RectangleF;

namespace WaystoneMods;

/// <summary>
/// Shows how many prefixes + suffixes a waystone has: large in the screen centre while one is
/// hovered, and as a small badge on every waystone in inventory, stash and shops.
/// </summary>
public partial class WaystoneMods : BaseSettingsPlugin<WaystoneModsSettings>
{
    // Stat keys of the waystone values, same as the game's item text
    private static readonly (string Label, string Key)[] StatKeys =
    {
        // Matched by prefix: the same value can come from explicit, implicit and corruption mods
        // whose stat names differ only in the ending
        ("PS", "map_pack_size_+%"),
        ("IR", "map_item_drop_rarity_+%"),
        ("MR", "map_number_of_magic_and_rare_packs_+%"),
        ("ME", "map_monster_potency_+%"),
        ("WC", "map_map_item_drop_chance_+%"),
    };

    private record struct Info(bool Identified, int Prefixes, int Suffixes, bool Corrupted, int Tier, int[] Values,
        string PriceText = null, double PriceChaos = -1)
    {
        public int Total => Prefixes + Suffixes;
    }

    // Mods are read once per item and kept for a short time
    private readonly Dictionary<long, Info> _cache = new();
    private DateTime _cacheReset = DateTime.MinValue;
    private readonly HashSet<long> _logged = new();

    public override bool Initialise()
    {
        Name = "WaystoneMods";
        return true;
    }

    public override void Render()
    {
        if (!Settings.Enable) return;
        if (DateTime.UtcNow - _cacheReset > TimeSpan.FromSeconds(2))
        {
            _cache.Clear();
            _cacheReset = DateTime.UtcNow;
        }

        try
        {
            if (Settings.ShowBadges) DrawBadges();
            if (Settings.ShowCenter) DrawHovered();
        }
        catch (Exception e)
        {
            DebugWindow.LogError($"[WaystoneMods] {e.Message}", 5);
        }
    }

    // ---- reading --------------------------------------------------------------------------

    private bool TryRead(Entity item, out Info info)
    {
        info = default;
        if (item == null || item.Address == 0 || !item.HasComponent<Map>()) return false;
        if (_cache.TryGetValue(item.Address, out info)) return true;

        var mods = item.GetComponent<Mods>();
        int prefixes = 0, suffixes = 0;
        var values = new int[StatKeys.Length];
        var identified = mods?.Identified ?? false;
        var log = Settings.DebugLog && _logged.Add(item.Address) ? new System.Text.StringBuilder() : null;
        if (identified)
        {
            // The tooltip totals include implicit, corruption and enchant mods, not only the explicit ones
            var groups = new (string Name, IEnumerable<ItemMod> Mods)[]
            {
                ("explicit", mods.ExplicitMods), ("implicit", mods.ImplicitMods),
                ("corruption", mods.CorruptionImplicitMods), ("enchant", mods.EnchantedMods),
            };
            foreach (var (groupName, list) in groups)
            {
                if (list == null) continue;
                foreach (var mod in list)
                {
                    var record = mod?.ModRecord;
                    if (record == null) continue;
                    if (groupName == "explicit")
                    {
                        if (record.AffixType == ModType.Prefix) prefixes++;
                        else if (record.AffixType == ModType.Suffix) suffixes++;
                    }
                    var keys = StatKeysOf(record, mod.Values.Count);
                    for (var i = 0; i < keys.Length && i < mod.Values.Count; i++)
                    {
                        var key = keys[i] ?? "";
                        log?.Append($"\n  {groupName} {record.Key} ({record.AffixType}): {key} = {mod.Values[i]}");
                        for (var k = 0; k < StatKeys.Length; k++)
                            if (key.StartsWith(StatKeys[k].Key, StringComparison.Ordinal)) values[k] += mod.Values[i];
                    }
                }
            }
        }
        if (log != null)
            LogMessage($"[WaystoneMods] {item.GetComponent<Base>()?.Name}: " +
                       string.Join(" ", System.Linq.Enumerable.Range(0, StatKeys.Length).Select(k => $"{StatKeys[k].Label}={values[k]}")) + log);

        var corrupted = item.GetComponent<Base>()?.isCorrupted ?? false;
        var (priceText, priceChaos) = ParsePrice(item.GetComponent<Base>()?.PublicPrice);
        info = new Info(identified, prefixes, suffixes, corrupted, item.GetComponent<Map>()?.Tier ?? 0, values, priceText, priceChaos);
        _cache[item.Address] = info;
        return true;
    }

    // ExileCore2 only reads the first 4 stats of a mod, but waystone mods can have 6 (e.g. "of Flames"
    // carries Monster Effectiveness as its 5th stat). Stats 5 and 6 are read straight from the
    // mods.dat row: each is a row pointer into stats.dat whose first field is the stat id string.
    // Offsets measured on PoE2 1.0.1 (2026-12-28); a wrong offset only yields no key, never a crash.
    private static readonly int[] ExtraStatOffsets = { 0x12E, 0x196 };
    private readonly Dictionary<long, string[]> _keysByRecord = new();

    private string[] StatKeysOf(ExileCore2.PoEMemory.FilesInMemory.ModsDat.ModRecord record, int valueCount)
    {
        if (_keysByRecord.TryGetValue(record.Address, out var cached) && cached.Length >= Math.Min(valueCount, 6))
            return cached;
        var keys = new List<string>(record.StatNames.Select(n => n?.Key));
        var mem = GameController.Memory;
        for (var extra = 0; keys.Count < valueCount && extra < ExtraStatOffsets.Length; extra++)
        {
            if (keys.Count < 4 + extra) keys.Add(null);   // keep positions aligned with the values
            string key = null;
            try
            {
                var row = mem.Read<long>(record.Address + ExtraStatOffsets[extra]);
                if (row > 0x10000) key = mem.ReadStringU(mem.Read<long>(row), 256);
            }
            catch { /* unreadable: leave empty */ }
            keys.Add(string.IsNullOrEmpty(key) ? null : key);
        }
        var result = keys.ToArray();
        _keysByRecord[record.Address] = result;
        return result;
    }

    private bool ModsOk(Info i) => i.Identified && i.Total >= Settings.TargetMods.Value;

    private bool StatsOk(Info i)
    {
        if (!Settings.RequireGreenStats) return true;
        for (var k = 0; k < StatKeys.Length; k++)
        {
            var s = StatSetting(k);
            if (s.Show && i.Values[k] < s.GreenFrom.Value) return false;
        }
        return true;
    }

    /// <summary>A shown value (Show on) is below its cross-out threshold (green, or red if chosen)</summary>
    private bool StatsTooLow(Info i)
    {
        if (!i.Identified) return false;
        for (var k = 0; k < StatKeys.Length; k++)
        {
            var s = StatSetting(k);
            var min = Settings.CrossOutLowStatsRed ? s.RedBelow.Value : s.GreenFrom.Value;
            if (s.Show && i.Values[k] < min) return true;
        }
        return false;
    }

    /// <summary>Target modifier count reached and (if required) every shown value green</summary>
    private bool IsHit(Info i) => ModsOk(i) && StatsOk(i);

    private StatSettings StatSetting(int k) => k switch
    {
        0 => Settings.PackSize,
        1 => Settings.ItemRarity,
        2 => Settings.MonsterRarity,
        3 => Settings.MonsterEffectiveness,
        _ => Settings.WaystoneChance,
    };

    private Color StatColor(int k, int value)
    {
        var s = StatSetting(k);
        if (value >= s.GreenFrom.Value) return Settings.HitColor.Value;
        if (value < s.RedBelow.Value) return Settings.MissColor.Value;
        return Settings.MidColor.Value;
    }

    // ---- centre text for the hovered waystone ----------------------------------------------

    private void DrawHovered()
    {
        var hover = GameController.IngameState.UIHoverElement?.AsObject<NormalInventoryItem>();
        if (hover == null || hover.Address == 0) return;
        var item = hover.Item;
        if (item == null || !item.IsValid || !TryRead(item, out var info)) return;

        var win = GameController.Window.GetWindowRectangle();
        var center = new Vector2(win.Width / 2f, win.Height / 2f + Settings.CenterOffsetY.Value);

        string big;
        Color color;
        if (!info.Identified) { big = "UNIDENTIFIED"; color = Color.Orange; }
        else
        {
            // green = full match, gold = modifier count fine but a value too low, red = too few modifiers
            big = IsHit(info) ? $"{info.Total} MODS - MATCH" : ModsOk(info) ? $"{info.Total} MODS - values too low" : $"{info.Total} MODS";
            color = IsHit(info) ? Settings.HitColor.Value : ModsOk(info) ? Settings.MidColor.Value : Settings.MissColor.Value;
        }

        var back = Color.FromArgb(200, 0, 0, 0);
        float bigHeight;
        using (Graphics.SetTextScale(Settings.CenterScale.Value))
        {
            bigHeight = Graphics.MeasureText(big).Y;
            Graphics.DrawTextWithBackground(big, center, color, FontAlign.Center, back);
        }

        if (!info.Identified) return;
        var detail = $"{info.Prefixes} prefix + {info.Suffixes} suffix  |  T{info.Tier}" + (info.Corrupted ? "  |  corrupted" : "");
        var smallScale = Math.Max(1f, Settings.CenterScale.Value * 0.4f);
        float detailHeight;
        using (Graphics.SetTextScale(smallScale))
        {
            detailHeight = Graphics.MeasureText(detail).Y;
            Graphics.DrawTextWithBackground(detail, center + new Vector2(0, bigHeight + 4), Color.White, FontAlign.Center, back);
        }

        // Selected values in one row, each in its own colour
        var parts = new List<(string Text, Color Color)>();
        for (var k = 0; k < StatKeys.Length; k++)
            if (StatSetting(k).Show)
                parts.Add(($"{StatKeys[k].Label} {info.Values[k]}", StatColor(k, info.Values[k])));
        if (parts.Count == 0) return;
        using (Graphics.SetTextScale(smallScale))
        {
            const float gap = 18f;
            var widths = parts.ConvertAll(p => Graphics.MeasureText(p.Text).X);
            var total = gap * (parts.Count - 1);
            foreach (var w in widths) total += w;
            var x = center.X - total / 2f;
            var y = center.Y + bigHeight + detailHeight + 10;
            for (var i = 0; i < parts.Count; i++)
            {
                Graphics.DrawTextWithBackground(parts[i].Text, new Vector2(x, y), parts[i].Color, back);
                x += widths[i] + gap;
            }
        }
    }

    // ---- badges on visible waystones -------------------------------------------------------

    // Item description panel of the hovered item: nothing is drawn over it
    private RectangleF _tooltip;

    private bool UnderTooltip(RectangleF r) => _tooltip.Width > 0 && _tooltip.Intersects(r);

    private void DrawBadges()
    {
        var ui = GameController.IngameState.IngameUi;
        _tooltip = default;
        try
        {
            var tip = GameController.IngameState.UIHover?.Tooltip;
            if (tip != null && tip.Address != 0 && tip.IsVisible) _tooltip = tip.GetClientRectCache;
        }
        catch { /* no tooltip */ }
        if (ui.InventoryPanel?.IsVisible == true)
        {
            var inv = GameController.IngameState.Data?.ServerData?.PlayerInventories?[0]?.Inventory;
            if (inv?.InventorySlotItems != null)
                foreach (var slot in inv.InventorySlotItems)
                    if (slot?.Item != null && slot.Address != 0)
                        DrawBadge(slot.Item, slot.GetClientRect());
        }

        if (ui.StashElement?.IsVisible == true) DrawItems(ui.StashElement.VisibleStash?.VisibleInventoryItems);
        else if (ui.GuildStashElement?.IsVisible == true) DrawItems(ui.GuildStashElement.VisibleStash?.VisibleInventoryItems);
        _rank.Clear();
        if (ui.PurchaseWindowHideout?.IsVisible == true)
        {
            var shopItems = ui.PurchaseWindowHideout.TabContainer?.VisibleStash?.VisibleInventoryItems;
            if (Settings.ShowMatchList) DrawMatchList(shopItems, ui.PurchaseWindowHideout.GetClientRect());
            DrawItems(shopItems);
        }
        if (ui.OfflineMerchantPanel?.IsVisible == true) DrawItems(ui.OfflineMerchantPanel.VisibleStash?.VisibleInventoryItems);
    }

    private void DrawItems(IList<NormalInventoryItem> items)
    {
        if (items == null) return;
        foreach (var it in items)
            if (it != null && it.Address != 0 && it.Item != null)
                DrawBadge(it.Item, it.GetClientRect());
    }

    private void DrawBadge(Entity item, RectangleF rect)
    {
        if (rect.Width <= 0 || UnderTooltip(rect) || !TryRead(item, out var info) || !info.Identified) return;
        var hit = IsHit(info);
        var color = ModsOk(info) ? Settings.HitColor.Value : Settings.MissColor.Value;

        using (Graphics.SetTextScale(Settings.BadgeScale.Value))
        {
            var text = info.Total.ToString();
            var size = Graphics.MeasureText(text);
            var pos = new Vector2(rect.Right - size.X - 3, rect.Top + 1);
            Graphics.DrawTextWithBackground(text, pos, color, Color.FromArgb(190, 0, 0, 0));
        }
        if (Settings.ShowStats)
            using (Graphics.SetTextScale(Settings.StatScale.Value))
            {
                var y = rect.Top + 1;
                for (var k = 0; k < StatKeys.Length; k++)
                {
                    if (!StatSetting(k).Show) continue;
                    var label = StatKeys[k].Label;
                    var lw = Graphics.MeasureText(label).X;
                    var value = info.Values[k].ToString();
                    var size = Graphics.MeasureText(label + value);
                    var pos = new Vector2(rect.Left + 2, y);
                    Graphics.DrawBox(new RectangleF(pos.X, pos.Y, size.X + 2, size.Y), Color.FromArgb(170, 0, 0, 0));
                    Graphics.DrawText(label, pos, Color.White);
                    Graphics.DrawText(value, pos + new Vector2(lw, 0), StatColor(k, info.Values[k]));
                    y += size.Y;
                }
            }
        if (Settings.ShowPrice && info.PriceText != null) DrawPrice(info, rect);

        // Trap price (e.g. 8 divine instead of 8 chaos), too few modifiers or too low values: darken and cross out
        if ((Settings.CrossOutTraps && TooExpensive(info)) || (Settings.CrossOutLowMods && !ModsOk(info)) ||
            (Settings.CrossOutLowStats && StatsTooLow(info)))
        {
            Graphics.DrawBox(rect, Color.FromArgb(140, 0, 0, 0));
            var a = new Vector2(rect.Left + 3, rect.Top + 3);
            var b = new Vector2(rect.Right - 3, rect.Bottom - 3);
            var c = new Vector2(rect.Right - 3, rect.Top + 3);
            var d = new Vector2(rect.Left + 3, rect.Bottom - 3);
            Graphics.DrawLine(a, b, 7, Color.Black);
            Graphics.DrawLine(c, d, 7, Color.Black);
            Graphics.DrawLine(a, b, 4, Color.Red);
            Graphics.DrawLine(c, d, 4, Color.Red);
            if (Settings.ShowPrice && info.PriceText != null) DrawPrice(info, rect);   // price stays readable on top
        }

        // Corner square instead of a frame, so the game's own frame (e.g. affordable in a shop) stays visible.
        // A match priced above the maximum is a trap ("8 divine" instead of "8 chaos"): no green square.
        if (hit && Settings.MarkMatches && !TooExpensive(info))
        {
            float m = Settings.MarkerSize.Value;
            var box = new RectangleF(rect.Right - m - 4, rect.Bottom - m - 4, m, m);
            Graphics.DrawBox(new RectangleF(box.X - 2, box.Y - 2, m + 4, m + 4), Color.Black);
            Graphics.DrawBox(box, Settings.HitColor.Value);
            if (_rank.TryGetValue(item.Address, out var rank))
                using (Graphics.SetTextScale(Settings.BadgeScale.Value))
                {
                    var t = $"#{rank}";
                    var sz = Graphics.MeasureText(t);
                    Graphics.DrawTextWithBackground(t, new Vector2(box.X - sz.X - 4, rect.Bottom - sz.Y - 3),
                        rank == 1 ? Color.Yellow : Color.White, Color.FromArgb(200, 0, 0, 0));
                }
        }
    }
}
