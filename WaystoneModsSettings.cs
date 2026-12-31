using System.Drawing;
using ExileCore2.Shared.Attributes;
using ExileCore2.Shared.Interfaces;
using ExileCore2.Shared.Nodes;

namespace WaystoneMods;

public class WaystoneModsSettings : ISettings
{
    public ToggleNode Enable { get; set; } = new(true);

    [Menu("Target modifier count", "A waystone with at least this many prefixes + suffixes counts as a hit (green)")]
    public RangeNode<int> TargetMods { get; set; } = new(8, 1, 10);

    [Menu("Big text on hover", "Shows the modifier count large in the screen centre while a waystone is hovered")]
    public ToggleNode ShowCenter { get; set; } = new(true);

    [Menu("Big text size")]
    public RangeNode<float> CenterScale { get; set; } = new(3.5f, 1f, 8f);

    [Menu("Big text vertical offset", "Pixels from the screen centre (negative = up)")]
    public RangeNode<int> CenterOffsetY { get; set; } = new(-200, -600, 600);

    [Menu("Count badge on every waystone", "Number in the corner of each waystone in inventory, stash and shops")]
    public ToggleNode ShowBadges { get; set; } = new(true);

    [Menu("Badge text size")]
    public RangeNode<float> BadgeScale { get; set; } = new(1.4f, 0.8f, 3f);

    [Menu("Stats must be green too", "A waystone only counts as a match if it has the target modifier count AND every shown value reaches its green threshold")]
    public ToggleNode RequireGreenStats { get; set; } = new(true);

    [Menu("Match marker", "Green square in the bottom-right corner of matching waystones (keeps the game's own item frame visible)")]
    public ToggleNode MarkMatches { get; set; } = new(true);

    [Menu("Match marker size")]
    public RangeNode<int> MarkerSize { get; set; } = new(14, 6, 40);

    [Menu("Stat lines on waystones", "Show the selected values (PS, IR, MR, ME, WC) on each waystone")]
    public ToggleNode ShowStats { get; set; } = new(true);

    [Menu("Stat text size")]
    public RangeNode<float> StatScale { get; set; } = new(1.0f, 0.6f, 2f);

    [Submenu(CollapsedByDefault = false)]
    public StatSettings PackSize { get; set; } = new(true, 5, 15);

    [Submenu(CollapsedByDefault = false)]
    public StatSettings ItemRarity { get; set; } = new(true, 20, 40);

    [Submenu(CollapsedByDefault = false)]
    public StatSettings MonsterRarity { get; set; } = new(true, 20, 40);

    [Submenu(CollapsedByDefault = false)]
    public StatSettings MonsterEffectiveness { get; set; } = new(true, 20, 40);

    [Submenu(CollapsedByDefault = false)]
    public StatSettings WaystoneChance { get; set; } = new(true, 80, 150);

    [Menu("Value colour between red and green")]
    public ColorNode MidColor { get; set; } = new(Color.Gold);

    [Menu("Show price on waystones", "Price from the listing (\"~b/o 8 chaos\"), bottom-left of each priced waystone")]
    public ToggleNode ShowPrice { get; set; } = new(true);

    [Menu("Max price (chaos)", "Priced above this = red and never marked as a match (catches \"8 divine\" instead of \"8 chaos\")")]
    public RangeNode<int> MaxPriceChaos { get; set; } = new(15, 1, 2000);

    [Menu("Cross out over-max prices", "Darkens waystones priced above the max and draws a red X over them")]
    public ToggleNode CrossOutTraps { get; set; } = new(true);

    [Menu("Cross out waystones below the target mod count", "Same red X for e.g. 6-mod waystones when the target is 8")]
    public ToggleNode CrossOutLowMods { get; set; } = new(true);

    [Menu("Cross out waystones with too low values", "Same red X when a shown value (PS, IR, MR, ME, WC with 'Show' on) is below its green threshold - even if the price fits. Values with 'Show' off are ignored")]
    public ToggleNode CrossOutLowStats { get; set; } = new(false);

    [Menu("  ... use the red threshold instead", "Cross out only below 'Red below' instead of below 'Green from'")]
    public ToggleNode CrossOutLowStatsRed { get; set; } = new(false);

    [Menu("Match list next to other shops", "All matching waystones of a player's shop, cheapest first; #1 is marked in the shop")]
    public ToggleNode ShowMatchList { get; set; } = new(true);

    [Menu("Divine in chaos (0 = auto)", "0 = take the rate from the NinjaPricer price data")]
    public RangeNode<int> DivineInChaos { get; set; } = new(0, 0, 1000);

    [Menu("Debug: log mods", "Writes every mod and stat of each waystone once to the log (for checking wrong values)")]
    public ToggleNode DebugLog { get; set; } = new(false);

    [Menu("Hit colour")]
    public ColorNode HitColor { get; set; } = new(Color.LimeGreen);

    [Menu("Miss colour")]
    public ColorNode MissColor { get; set; } = new(Color.OrangeRed);
}

public class StatSettings
{
    public StatSettings() : this(true, 20, 40) { }

    public StatSettings(bool show, int redBelow, int greenFrom)
    {
        Show = new ToggleNode(show);
        RedBelow = new RangeNode<int>(redBelow, 0, 500);
        GreenFrom = new RangeNode<int>(greenFrom, 0, 500);
    }

    [Menu("Show")]
    public ToggleNode Show { get; set; }

    [Menu("Red below (%)")]
    public RangeNode<int> RedBelow { get; set; }

    [Menu("Green from (%)")]
    public RangeNode<int> GreenFrom { get; set; }
}
