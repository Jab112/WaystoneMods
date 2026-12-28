using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;
using ExileCore2.PoEMemory.Elements.InventoryElements;
using Newtonsoft.Json.Linq;
using RectangleF = ExileCore2.Shared.RectangleF;

namespace WaystoneMods;

/// <summary>Listing prices ("~b/o 8 chaos") of waystones in shops: shown on the items, checked
/// against a maximum, and listed cheapest-first next to another player's shop.</summary>
public partial class WaystoneMods
{
    private static readonly Regex PriceRx = new(@"~(?:b/o|price)\s+([0-9.,/]+)\s+(\S+)", RegexOptions.IgnoreCase);

    // item address -> place in the cheapest-first list of matches in the open shop
    private readonly Dictionary<long, int> _rank = new();

    // currency id -> value in chaos, from the NinjaPricer (poe2scout) price data
    private Dictionary<string, double> _chaosValue = new(StringComparer.OrdinalIgnoreCase) { ["chaos"] = 1 };
    private DateTime _ratesLoaded = DateTime.MinValue;

    private (string Text, double Chaos) ParsePrice(string note)
    {
        if (string.IsNullOrEmpty(note)) return (null, -1);
        var m = PriceRx.Match(note);
        if (!m.Success) return (null, -1);

        var amountText = m.Groups[1].Value.Replace(',', '.');
        double amount;
        var slash = amountText.IndexOf('/');
        if (slash > 0)
        {
            double.TryParse(amountText[..slash], NumberStyles.Float, CultureInfo.InvariantCulture, out var a);
            double.TryParse(amountText[(slash + 1)..], NumberStyles.Float, CultureInfo.InvariantCulture, out var b);
            amount = b > 0 ? a / b : 0;
        }
        else double.TryParse(amountText, NumberStyles.Float, CultureInfo.InvariantCulture, out amount);

        var currency = m.Groups[2].Value.ToLowerInvariant();
        var shortName = currency switch
        {
            "chaos" => "c", "divine" => "div", "exalted" or "exalt" => "ex", _ => currency
        };
        var text = $"{amount.ToString("0.##", CultureInfo.InvariantCulture)}{shortName}";

        var chaos = ChaosValueOf(currency);
        return (text, chaos > 0 ? amount * chaos : -1);
    }

    private double ChaosValueOf(string currency)
    {
        LoadRates();
        if (currency == "divine" && Settings.DivineInChaos.Value > 0) return Settings.DivineInChaos.Value;
        if (currency == "exalt") currency = "exalted";
        return _chaosValue.TryGetValue(currency, out var v) ? v : -1;
    }

    // Newest Currency.json of the NinjaPricer cache: "core.rates.chaos" = chaos per divine,
    // each line's primaryValue = value in divine
    private void LoadRates()
    {
        if (DateTime.UtcNow - _ratesLoaded < TimeSpan.FromMinutes(10)) return;
        _ratesLoaded = DateTime.UtcNow;
        try
        {
            // Plugin folder is Plugins\Source\X or Plugins\Temp\X; the HUD folder holds Plugins as well
            var root = new[]
                {
                    Path.Combine(Path.GetFullPath(Path.Combine(DirectoryFullName, "..", "..")), "Temp", "NinjaPricer", "poescoutdata"),
                    Path.Combine(AppContext.BaseDirectory, "Plugins", "Temp", "NinjaPricer", "poescoutdata"),
                }
                .FirstOrDefault(Directory.Exists);
            var file = root != null
                ? Directory.GetFiles(root, "Currency.json", SearchOption.AllDirectories)
                    .OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault()
                : null;
            if (file == null) return;

            var json = JObject.Parse(File.ReadAllText(file));
            var chaosPerDivine = json["core"]?["rates"]?["chaos"]?.Value<double>() ?? 0;
            if (chaosPerDivine <= 0) return;

            var map = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase) { ["chaos"] = 1, ["divine"] = chaosPerDivine };
            foreach (var line in json["lines"] ?? new JArray())
            {
                var id = line["id"]?.Value<string>();
                var inDivine = line["primaryValue"]?.Value<double>() ?? 0;
                if (!string.IsNullOrEmpty(id) && inDivine > 0 && !map.ContainsKey(id)) map[id] = inDivine * chaosPerDivine;
            }
            _chaosValue = map;
        }
        catch (Exception e)
        {
            LogError($"[WaystoneMods] price data: {e.Message}");
        }
    }

    private bool TooExpensive(Info info) => info.PriceText != null && (info.PriceChaos < 0 || info.PriceChaos > Settings.MaxPriceChaos.Value);

    private void DrawPrice(Info info, RectangleF rect)
    {
        using (Graphics.SetTextScale(Settings.StatScale.Value))
        {
            var size = Graphics.MeasureText(info.PriceText);
            var color = TooExpensive(info) ? Settings.MissColor.Value : Color.White;
            Graphics.DrawTextWithBackground(info.PriceText, new Vector2(rect.Left + 2, rect.Bottom - size.Y - 2), color, Color.FromArgb(200, 0, 0, 0));
        }
    }

    /// <summary>Every matching, priced waystone of the open shop tab, cheapest first, beside the shop window.</summary>
    private void DrawMatchList(IList<NormalInventoryItem> items, RectangleF window)
    {
        if (items == null) return;
        var matches = new List<(long Address, Info Info)>();
        foreach (var it in items)
            if (it?.Item != null && it.Address != 0 && TryRead(it.Item, out var info) && IsHit(info) && info.PriceText != null)
                matches.Add((it.Item.Address, info));
        if (matches.Count == 0) return;

        var ok = matches.Where(m => !TooExpensive(m.Info)).OrderBy(m => m.Info.PriceChaos).ToList();
        var traps = matches.Where(m => TooExpensive(m.Info)).ToList();
        for (var i = 0; i < ok.Count; i++) _rank[ok[i].Address] = i + 1;

        var lines = new List<(string Text, Color Color)> { ($"Matches: {ok.Count}" + (traps.Count > 0 ? $"  (+{traps.Count} over max price)" : ""), Color.White) };
        for (var i = 0; i < ok.Count; i++)
        {
            var inf = ok[i].Info;
            var stats = string.Join(" ", Enumerable.Range(0, StatKeys.Length).Where(k => StatSetting(k).Show).Select(k => $"{StatKeys[k].Label}{inf.Values[k]}"));
            lines.Add(($"#{i + 1}  {inf.PriceText,-6} {stats}", i == 0 ? Color.Yellow : Settings.HitColor.Value));
        }
        foreach (var t in traps)
            lines.Add(($"  {t.Info.PriceText}  over max price", Settings.MissColor.Value));

        using (Graphics.SetTextScale(Settings.StatScale.Value * 1.2f))
        {
            var pos = new Vector2(window.Right + 10, window.Top + 40);
            var width = lines.Max(l => Graphics.MeasureText(l.Text).X) + 12;
            var lineHeight = Graphics.MeasureText("X").Y + 2;
            if (UnderTooltip(new RectangleF(pos.X - 6, pos.Y - 4, width, lines.Count * lineHeight + 8))) return;
            Graphics.DrawBox(new RectangleF(pos.X - 6, pos.Y - 4, width, lines.Count * lineHeight + 8), Color.FromArgb(210, 0, 0, 0));
            foreach (var (text, color) in lines)
            {
                Graphics.DrawText(text, pos, color);
                pos.Y += lineHeight;
            }
        }
    }
}
