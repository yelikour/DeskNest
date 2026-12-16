using DeskNest.App;
using DeskNest.Core;
using Godot;

namespace DeskNest.Studio;

/// <summary>"Collection" tab: the discovery book — progress by category, sets and milestones.</summary>
public sealed partial class CollectionView : TabView
{
    public override string Id => "collection";

    /// <summary>The exact tint used to turn undiscovered pieces into a dark silhouette.</summary>
    private static readonly Color Silhouette = new(0.12f, 0.10f, 0.22f, 0.9f);

    public override void Build()
    {
        Clear();
        var root = Col(14);
        root.AnchorRight = 1f;
        root.AnchorBottom = 1f;
        AddChild(root);

        root.AddChild(BuildProgress());
        foreach (var cat in Catalog.Categories) root.AddChild(BuildCategory(cat.Id));
        root.AddChild(BuildSets());
        root.AddChild(BuildMilestones());
    }

    private bool Found(PartDef part) => State.Data.Discovered.Contains(part.Id);

    // ---- overall progress -------------------------------------------------------------------

    private Control BuildProgress()
    {
        int total = State.DiscoverableParts.Count;
        int found = State.DiscoverableParts.Count(Found);
        var card = Card();
        var col = Col(8);
        col.AddChild(L(T("collection.progress", ("x", found), ("n", total)), 16, Ui.InkStrong));
        col.AddChild(Bar(found, total, Ui.Primary));
        card.AddChild(col);
        return card;
    }

    // ---- categories -------------------------------------------------------------------------

    private Control BuildCategory(Category category)
    {
        var parts = State.DiscoverableParts.Where(p => p.Category == category).ToList();
        if (parts.Count == 0) return new Control();

        int found = parts.Count(Found);
        var card = Card();
        var col = Col(8);
        card.AddChild(col);

        var head = Row(10);
        var title = L(T(Catalog.CategoryKey(category)), 17, Ui.InkStrong);
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        head.AddChild(title);
        head.AddChild(L(found + " / " + parts.Count, 14, found >= parts.Count ? Ui.Success : Ui.InkMuted));
        col.AddChild(head);

        var flow = new HFlowContainer();
        flow.AddThemeConstantOverride("h_separation", 8);
        flow.AddThemeConstantOverride("v_separation", 8);
        foreach (var part in parts) flow.AddChild(PieceTile(part));
        col.AddChild(flow);
        return card;
    }

    private PanelContainer PieceTile(PartDef part)
    {
        bool found = Found(part);
        var cell = new PanelContainer { CustomMinimumSize = new Vector2(130, 148) };
        var sb = Ui.StyleFlat(found ? Ui.Panel : Ui.PanelAlt, 12);
        sb.BorderColor = found ? Ui.Rarity(part.Rarity) : Ui.Line;
        sb.BorderWidthLeft = sb.BorderWidthTop = sb.BorderWidthRight = sb.BorderWidthBottom = 1;
        sb.ContentMarginLeft = 10; sb.ContentMarginRight = 10; sb.ContentMarginTop = 10; sb.ContentMarginBottom = 10;
        cell.AddThemeStyleboxOverride("panel", sb);

        var box = Col(2);
        var icon = new TextureRect
        {
            Texture = App.Art.Thumbnail(part, State.Catalog.Base, State.Catalog),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            CustomMinimumSize = new Vector2(96, 100),
            MouseFilter = MouseFilterEnum.Ignore,
            Modulate = found ? Colors.White : Silhouette,
        };
        var name = new Label
        {
            Text = found ? PartName(part) : T("dressup.unknown"),
            HorizontalAlignment = HorizontalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            MouseFilter = MouseFilterEnum.Ignore,
            CustomMinimumSize = new Vector2(0, 32),
        };
        name.AddThemeFontSizeOverride("font_size", 12);
        name.AddThemeColorOverride("font_color", found ? Ui.InkStrong : Ui.InkMuted);
        box.AddChild(icon);
        box.AddChild(name);
        cell.AddChild(box);

        string tip = found
            ? PartName(part) + "  ·  " + T(Catalog.RarityKey(part.Rarity))
            : T("dressup.unknownHint");
        cell.TooltipText = tip;
        return cell;
    }

    // ---- sets -------------------------------------------------------------------------------

    private Control BuildSets()
    {
        var sets = State.Catalog.GachaPool
            .Where(p => !string.IsNullOrEmpty(p.Set))
            .GroupBy(p => p.Set!)
            .Where(g => g.Count() >= 3)
            .OrderBy(g => g.Key, StringComparer.Ordinal)
            .ToList();
        if (sets.Count == 0) return new Control();

        var card = Card();
        var col = Col(8);
        card.AddChild(col);
        col.AddChild(Ui.Heading(T("collection.setsTitle"), 18));

        foreach (var group in sets)
        {
            int total = group.Count();
            int found = group.Count(Found);
            var row = Row(10);
            var name = L(SetDisplayName(group.Key), 14);
            name.CustomMinimumSize = new Vector2(120, 0);
            name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            row.AddChild(name);
            var bar = Bar(found, total, found >= total ? Ui.Success : Ui.Primary);
            bar.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            bar.SizeFlagsVertical = SizeFlags.ShrinkCenter;
            row.AddChild(bar);
            row.AddChild(L(found + " / " + total, 13, Ui.InkMuted));
            var tick = L(found >= total ? "✓" : " ", 17, Ui.Success);
            tick.CustomMinimumSize = new Vector2(22, 0);
            row.AddChild(tick);
            col.AddChild(row);
        }
        return card;
    }

    /// <summary>Set names come from pack data; translations live in the page i18n when available.</summary>
    private string SetDisplayName(string set)
    {
        string key = "collection.set." + set;
        if (Txt.Has(key)) return T(key);
        return set.Length == 0 ? set : char.ToUpperInvariant(set[0]) + set[1..];
    }

    // ---- milestones -------------------------------------------------------------------------

    private Control BuildMilestones()
    {
        int total = State.DiscoverableParts.Count;
        var card = Card();
        var col = Col(6);
        card.AddChild(col);
        col.AddChild(Ui.Heading(T("collection.milestonesTitle"), 18));

        for (int n = Balance.MilestoneStep; n <= total; n += Balance.MilestoneStep)
        {
            bool claimed = State.Data.ClaimedMilestones.Contains("disc" + n);
            var row = Row(10);
            string text = T("collection.milestone", ("n", n), ("gems", Balance.MilestoneGems));
            var label = L(text, 14, claimed ? Ui.InkMuted : Ui.InkStrong);
            label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            row.AddChild(label);
            var tick = L(claimed ? "✓" : " ", 17, Ui.Success);
            tick.CustomMinimumSize = new Vector2(22, 0);
            row.AddChild(tick);
            col.AddChild(row);
        }
        return card;
    }
}
