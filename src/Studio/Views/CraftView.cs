using DeskNest.App;
using DeskNest.Core;
using Godot;

namespace DeskNest.Studio;

/// <summary>"Craft" tab: merge triple duplicates into something rarer, or buy pieces with shards.</summary>
public sealed partial class CraftView : TabView
{
    public override string Id => "craft";

    private static readonly Color ShardColor = new("#8fb7d8");

    public override void Build()
    {
        Clear();
        var root = Col(14);
        root.AnchorRight = 1f;
        root.AnchorBottom = 1f;
        AddChild(root);

        var head = Row(10);
        var title = Ui.Heading(T("tab.craft"));
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        head.AddChild(title);
        head.AddChild(ShardChip());
        root.AddChild(head);

        var hint = Ui.Muted(T("craft.shardHint"));
        hint.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        root.AddChild(hint);

        root.AddChild(BuildMergeSection());
        root.AddChild(BuildExchangeSection());
    }

    /// <summary>Run a state change, celebrate with a click sound, surface rule violations as a toast.</summary>
    private void Act(Action action)
    {
        try
        {
            action();
            App.Sfx.Play(Sfx.Kind.Click);
        }
        catch (GameRuleException e)
        {
            App.Toast(T(e.Reason));
        }
    }

    // ---- merge ------------------------------------------------------------------------------

    private Control BuildMergeSection()
    {
        var card = Card();
        var col = Col(10);
        card.AddChild(col);
        col.AddChild(Ui.Heading(T("craft.mergeTitle"), 18));

        var mergeable = State.Catalog.GachaPool
            .Where(p => p.Rarity != Rarity.SS && State.CountOwned(p.Id) - State.WearingCount(p.Id) >= 3)
            .OrderByDescending(p => p.Rarity)
            .ThenBy(p => p.Leaf)
            .ToList();
        if (mergeable.Count == 0)
        {
            var hint = Ui.Muted(T("craft.mergeEmpty"));
            hint.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            col.AddChild(hint);
            return card;
        }

        var flow = new HFlowContainer();
        flow.AddThemeConstantOverride("h_separation", 10);
        flow.AddThemeConstantOverride("v_separation", 10);
        foreach (var part in mergeable) flow.AddChild(MergeCard(part));
        col.AddChild(flow);
        return card;
    }

    private PanelContainer MergeCard(PartDef part)
    {
        int spare = State.CountOwned(part.Id) - State.WearingCount(part.Id);
        var cell = new PanelContainer { CustomMinimumSize = new Vector2(150, 0) };
        var sb = Ui.StyleFlat(Ui.RarityBg(part.Rarity), 12);
        sb.BorderColor = Ui.Rarity(part.Rarity);
        sb.BorderWidthLeft = sb.BorderWidthTop = sb.BorderWidthRight = sb.BorderWidthBottom = 2;
        sb.ContentMarginLeft = 10; sb.ContentMarginRight = 10; sb.ContentMarginTop = 10; sb.ContentMarginBottom = 10;
        cell.AddThemeStyleboxOverride("panel", sb);

        var box = Col(6);
        box.AddChild(PieceIcon(part, 96, 96));
        var name = new Label
        {
            Text = PartName(part),
            HorizontalAlignment = HorizontalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(0, 32),
        };
        name.AddThemeFontSizeOverride("font_size", 12);
        name.AddThemeColorOverride("font_color", Ui.InkStrong);
        box.AddChild(name);
        string spareText = T("craft.mergeSpare", ("n", spare));
        box.AddChild(L(spareText, 13, Ui.InkMuted));
        box.AddChild(Btn(T("craft.mergeBtn"), () => Act(() => State.Synthesize(part.Id))));
        cell.AddChild(box);
        return cell;
    }

    // ---- shard exchange ---------------------------------------------------------------------

    private Control BuildExchangeSection()
    {
        var card = Card();
        var col = Col(8);
        card.AddChild(col);
        col.AddChild(Ui.Heading(T("craft.exchangeTitle"), 18));

        var scroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(0, 430),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        var list = Col(12);
        list.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        foreach (var cat in Catalog.Categories)
        {
            var parts = State.DiscoverableParts
                .Where(p => p.Source == ItemSource.Gacha && p.Category == cat.Id)
                .OrderBy(p => p.Rarity)
                .ThenBy(p => p.Leaf)
                .ToList();
            if (parts.Count == 0) continue;
            list.AddChild(L(T(Catalog.CategoryKey(cat.Id)), 15, Ui.InkStrong));
            var flow = new HFlowContainer();
            flow.AddThemeConstantOverride("h_separation", 8);
            flow.AddThemeConstantOverride("v_separation", 8);
            foreach (var part in parts) flow.AddChild(CraftTile(part));
            list.AddChild(flow);
        }
        scroll.AddChild(list);
        col.AddChild(scroll);
        return card;
    }

    private PanelContainer CraftTile(PartDef part)
    {
        bool known = State.Data.Discovered.Contains(part.Id);
        int cost = Balance.CraftCost(part.Rarity);
        bool affordable = State.Data.Currencies.Shards >= cost;

        var cell = new PanelContainer { CustomMinimumSize = new Vector2(132, 0) };
        var sb = Ui.StyleFlat(Ui.Panel, 12);
        sb.BorderColor = Ui.Rarity(part.Rarity);
        sb.BorderWidthLeft = sb.BorderWidthTop = sb.BorderWidthRight = sb.BorderWidthBottom = 1;
        sb.ContentMarginLeft = 10; sb.ContentMarginRight = 10; sb.ContentMarginTop = 10; sb.ContentMarginBottom = 10;
        cell.AddThemeStyleboxOverride("panel", sb);

        var box = Col(4);
        box.AddChild(PieceIcon(part, 84, 84, known ? Colors.White : new Color(0.7f, 0.7f, 0.75f)));
        var name = new Label
        {
            Text = known ? PartName(part) : T("dressup.unknown"),
            HorizontalAlignment = HorizontalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(0, 30),
        };
        name.AddThemeFontSizeOverride("font_size", 12);
        name.AddThemeColorOverride("font_color", known ? Ui.InkStrong : Ui.InkMuted);
        box.AddChild(name);
        string costText = T("craft.cost", ("n", cost));
        box.AddChild(L(costText, 12, affordable ? Ui.Gold.Darkened(0.35f) : Ui.InkMuted));
        var craft = Btn(T("craft.craftBtn"), () => Act(() => State.Craft(part.Id)));
        craft.Disabled = !affordable;
        box.AddChild(craft);
        cell.AddChild(box);
        return cell;
    }

    private TextureRect PieceIcon(PartDef part, float w, float h, Color? modulate = null)
    {
        var icon = new TextureRect
        {
            Texture = App.Art.Thumbnail(part, State.Catalog.Base, State.Catalog),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            CustomMinimumSize = new Vector2(w, h),
            MouseFilter = MouseFilterEnum.Ignore,
            SizeFlagsHorizontal = SizeFlags.ShrinkCenter,
        };
        if (modulate != null) icon.Modulate = modulate.Value;
        return icon;
    }

    private Control ShardChip()
    {
        var box = new PanelContainer();
        box.AddThemeStyleboxOverride("panel", Ui.Chip(Ui.PanelAlt));
        var row = Row(6);
        var swatch = new Panel { CustomMinimumSize = new Vector2(12, 12), SizeFlagsVertical = SizeFlags.ShrinkCenter };
        swatch.AddThemeStyleboxOverride("panel", Ui.StyleFlat(ShardColor, 6));
        string text = T("currency.shards") + ": " + State.Data.Currencies.Shards;
        var label = new Label { Text = text };
        label.AddThemeFontSizeOverride("font_size", 14);
        label.AddThemeColorOverride("font_color", Ui.InkStrong);
        row.AddChild(swatch);
        row.AddChild(label);
        box.AddChild(row);
        return box;
    }
}
