using DeskNest.App;
using DeskNest.Core;
using Godot;

namespace DeskNest.Studio;

/// <summary>"Wardrobe" tab: everything the player owns, with wear / dismantle / merge actions.</summary>
public sealed partial class InventoryView : TabView
{
    public override string Id => "inventory";

    private static readonly Color ShardColor = new("#8fb7d8");

    private Category? _category;
    private Rarity? _rarity;
    private int _sort; // 0 rarity, 1 name, 2 slot
    private string? _selectedId;

    public override void Build()
    {
        Clear();
        // The selection may point at a piece that was dismantled or removed with its pack.
        if (_selectedId != null && (State.Catalog.Find(_selectedId) is not { } kept || !State.Owns(kept)))
            _selectedId = null;

        var root = Row(18);
        root.AnchorRight = 1f;
        root.AnchorBottom = 1f;
        AddChild(root);
        root.AddChild(Expand(BuildWardrobe()));
        root.AddChild(BuildDetail());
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

    // ---- the grid ---------------------------------------------------------------------------

    private Control BuildWardrobe()
    {
        var col = Col(10);

        var head = Row(10);
        var title = Ui.Heading(T("inventory.title"));
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        head.AddChild(title);
        head.AddChild(ShardChip());
        col.AddChild(head);

        col.AddChild(BuildFilters());

        var scroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(0, 560),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        var flow = new HFlowContainer();
        flow.AddThemeConstantOverride("h_separation", 8);
        flow.AddThemeConstantOverride("v_separation", 8);
        flow.SizeFlagsHorizontal = SizeFlags.ExpandFill;

        IEnumerable<PartDef> owned = State.Catalog.Parts.Values.Where(State.Owns);
        if (_category != null) owned = owned.Where(p => p.Category == _category);
        if (_rarity != null) owned = owned.Where(p => p.Rarity == _rarity);
        owned = _sort switch
        {
            1 => owned.OrderBy(PartName).ThenBy(p => p.Leaf),
            2 => owned.OrderBy(p => Array.IndexOf(Catalog.AllSlots, p.Slot)).ThenByDescending(p => p.Rarity).ThenBy(p => p.Leaf),
            _ => owned.OrderByDescending(p => p.Rarity).ThenBy(p => p.Slot).ThenBy(p => p.Leaf),
        };
        int shown = 0;
        foreach (var part in owned)
        {
            flow.AddChild(PartTile(part));
            shown++;
        }
        if (shown == 0) flow.AddChild(L(T("dressup.nothingHere"), 14, Ui.InkMuted));
        scroll.AddChild(flow);
        col.AddChild(scroll);
        return col;
    }

    private Control BuildFilters()
    {
        var card = Card();
        var col = Col(8);

        var cats = Row(6);
        cats.AddChild(FilterChip(T("dressup.all"), _category == null, () => { _category = null; Build(); }));
        foreach (var cat in Catalog.Categories)
        {
            if (!cat.Slots.Any(s => State.Catalog.BySlot[s].Count > 0)) continue;
            Category captured = cat.Id;
            cats.AddChild(FilterChip(T(Catalog.CategoryKey(captured)), _category == captured, () => { _category = captured; Build(); }));
        }
        col.AddChild(cats);

        var rarities = Row(6);
        rarities.AddChild(FilterChip(T("dressup.all"), _rarity == null, () => { _rarity = null; Build(); }));
        foreach (var r in Catalog.Rarities)
            rarities.AddChild(FilterChip(r.ToString(), _rarity == r, () => { _rarity = r; Build(); }, r));

        var sort = new OptionButton { FocusMode = FocusModeEnum.None };
        sort.AddItem(T("inventory.sortRarity"));
        sort.AddItem(T("inventory.sortName"));
        sort.AddItem(T("inventory.sortSlot"));
        sort.Select(Math.Clamp(_sort, 0, 2));
        sort.ItemSelected += idx =>
        {
            _sort = (int)idx;
            Build();
        };
        var spacer = new Control();
        spacer.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        rarities.AddChild(spacer);
        rarities.AddChild(L(T("inventory.sort"), 14, Ui.InkMuted));
        rarities.AddChild(sort);
        col.AddChild(rarities);

        card.AddChild(col);
        return card;
    }

    private Button FilterChip(string text, bool on, Action toggle, Rarity? rarity = null)
    {
        var b = new Button { Text = text, ToggleMode = true, ButtonPressed = on, FocusMode = FocusModeEnum.None };
        b.Pressed += toggle;
        if (rarity != null)
        {
            Color color = Ui.Rarity(rarity.Value);
            var bg = Ui.RarityBg(rarity.Value);
            bg.A = 1f;
            b.AddThemeStyleboxOverride("normal", Ui.Chip(bg));
            b.AddThemeStyleboxOverride("hover", Ui.Chip(bg.Lightened(0.1f)));
            b.AddThemeStyleboxOverride("pressed", Ui.Chip(color));
            b.AddThemeStyleboxOverride("hover_pressed", Ui.Chip(color));
            b.AddThemeColorOverride("font_pressed_color", Ui.InkStrong);
        }
        return b;
    }

    /// <summary>A square tile for one owned piece: thumbnail, name, rarity edge, count badge, worn dot.</summary>
    private Button PartTile(PartDef part)
    {
        bool unlimited = part.Source is ItemSource.Starter or ItemSource.Custom;
        bool worn = State.IsEquippedSomewhere(part.Id);
        bool selected = part.Id == _selectedId;

        var b = new Button
        {
            CustomMinimumSize = new Vector2(150, 168),
            FocusMode = FocusModeEnum.None,
            TooltipText = PartName(part) + "  ·  " + T(Catalog.RarityKey(part.Rarity)),
        };
        var color = Ui.Rarity(part.Rarity);
        b.AddThemeStyleboxOverride("normal", CellStyle(Ui.Panel, selected ? Ui.Primary : color, selected ? 3 : 1));
        b.AddThemeStyleboxOverride("hover", CellStyle(Ui.PanelAlt, selected ? Ui.Primary : color, 2));
        b.AddThemeStyleboxOverride("pressed", CellStyle(Ui.PanelAlt, Ui.Primary, 3));

        var box = Col(2);
        box.MouseFilter = MouseFilterEnum.Ignore;
        box.AnchorRight = 1f;
        box.AnchorBottom = 1f;
        box.OffsetLeft = 6;
        box.OffsetTop = 6;
        box.OffsetRight = -6;
        box.OffsetBottom = -6;
        var icon = new TextureRect
        {
            Texture = App.Art.Thumbnail(part, State.Catalog.Base, State.Catalog),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            CustomMinimumSize = new Vector2(110, 112),
            MouseFilter = MouseFilterEnum.Ignore,
        };
        var name = new Label
        {
            Text = PartName(part),
            HorizontalAlignment = HorizontalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            MouseFilter = MouseFilterEnum.Ignore,
            CustomMinimumSize = new Vector2(0, 34),
        };
        name.AddThemeFontSizeOverride("font_size", 12);
        name.AddThemeColorOverride("font_color", Ui.InkStrong);
        box.AddChild(icon);
        box.AddChild(name);
        b.AddChild(box);

        if (worn)
        {
            var dot = new Panel { MouseFilter = MouseFilterEnum.Ignore };
            dot.AddThemeStyleboxOverride("panel", Ui.StyleFlat(Ui.Success, 7));
            dot.AnchorRight = 0f;
            dot.AnchorBottom = 0f;
            dot.OffsetLeft = 9;
            dot.OffsetTop = 9;
            dot.OffsetRight = 23;
            dot.OffsetBottom = 23;
            b.AddChild(dot);
        }

        var badge = new PanelContainer { MouseFilter = MouseFilterEnum.Ignore };
        badge.AddThemeStyleboxOverride("panel", Ui.Chip(unlimited ? Ui.PanelAlt : Ui.RarityBg(part.Rarity)));
        var badgeText = unlimited ? "∞" : "x" + State.CountOwned(part.Id);
        var badgeLabel = new Label { Text = badgeText };
        badgeLabel.AddThemeFontSizeOverride("font_size", 12);
        badgeLabel.AddThemeColorOverride("font_color", Ui.InkStrong);
        badge.AddChild(badgeLabel);
        badge.AnchorLeft = 1f;
        badge.AnchorRight = 1f;
        badge.GrowHorizontal = GrowDirection.Begin;
        badge.OffsetLeft = -40;
        badge.OffsetTop = 9;
        badge.OffsetRight = -9;
        badge.OffsetBottom = 31;
        b.AddChild(badge);

        b.Pressed += () =>
        {
            _selectedId = part.Id;
            App.Sfx.Play(Sfx.Kind.Click);
            Build();
        };
        return b;
    }

    private static StyleBoxFlat CellStyle(Color bg, Color border, int width)
    {
        var sb = Ui.StyleFlat(bg, 12);
        sb.BorderColor = border;
        sb.BorderWidthLeft = width; sb.BorderWidthTop = width; sb.BorderWidthRight = width; sb.BorderWidthBottom = width;
        return sb;
    }

    // ---- detail panel -----------------------------------------------------------------------

    private Control BuildDetail()
    {
        var col = Col(10);
        col.CustomMinimumSize = new Vector2(340, 0);
        col.SizeFlagsVertical = SizeFlags.ExpandFill;

        var part = _selectedId == null ? null : State.Catalog.Find(_selectedId);
        if (part == null || !State.Owns(part))
        {
            var hint = Col(8);
            hint.SizeFlagsVertical = SizeFlags.ExpandFill;
            hint.Alignment = BoxContainer.AlignmentMode.Center;
            hint.AddChild(L(T("inventory.select"), 14, Ui.InkMuted));
            var emptyCard = Card(hint);
            emptyCard.SizeFlagsVertical = SizeFlags.ExpandFill;
            col.AddChild(emptyCard);
            return col;
        }

        var card = Card();
        var box = Col(10);
        card.AddChild(box);

        var stage = new PanelContainer();
        var sb = Ui.StyleFlat(Ui.RarityBg(part.Rarity), 12);
        sb.BorderColor = Ui.Rarity(part.Rarity);
        sb.BorderWidthLeft = sb.BorderWidthTop = sb.BorderWidthRight = sb.BorderWidthBottom = 2;
        stage.AddThemeStyleboxOverride("panel", sb);
        stage.CustomMinimumSize = new Vector2(0, 230);
        var icon = new TextureRect
        {
            Texture = App.Art.Thumbnail(part, State.Catalog.Base, State.Catalog),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        stage.AddChild(icon);
        box.AddChild(stage);

        var name = Ui.Heading(PartName(part), 19);
        name.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        box.AddChild(name);
        box.AddChild(L(T(Catalog.RarityKey(part.Rarity)), 14, Ui.Rarity(part.Rarity)));
        box.AddChild(L(T(Catalog.CategoryKey(part.Category)) + " · " + T(Catalog.SlotKey(part.Slot)), 14, Ui.InkMuted));

        if (!string.IsNullOrEmpty(part.Set)) box.AddChild(SetChip(part.Set!));

        bool unlimited = part.Source is ItemSource.Starter or ItemSource.Custom;
        int count = State.CountOwned(part.Id);
        int spare = count - State.WearingCount(part.Id);
        string ownedText = unlimited
            ? T("inventory.ownedUnlimited")
            : "x" + count + (spare > 0 ? "   (" + T("inventory.spare") + ": " + spare + ")" : "");
        box.AddChild(L(T("inventory.owned") + ": " + ownedText, 14, Ui.InkStrong));

        var wearers = State.Data.Ocs.Where(o => o.Slots.ContainsValue(part.Id)).Select(o => o.Name).ToList();
        string wornBy = wearers.Count > 0 ? string.Join(T("inventory.nameJoin"), wearers) : T("inventory.wornNobody");
        var worn = Ui.Muted(T("inventory.wornBy") + ": " + wornBy);
        worn.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        box.AddChild(worn);

        box.AddChild(VSpace(2));

        var oc = Oc;
        if (oc != null)
        {
            if (oc.Slots.GetValueOrDefault(part.Slot) == part.Id)
                box.AddChild(Btn(T("inventory.takeOff"), () => Act(() => State.Unequip(oc.Id, part.Slot))));
            else
                box.AddChild(Btn(T("inventory.wearOn", ("name", oc.Name)), () => Act(() => State.Equip(oc.Id, part.Id))));
        }

        if (!unlimited)
        {
            var one = Btn(T("inventory.dismantleOne", ("n", Balance.DismantleShards(part.Rarity))),
                () => Act(() => State.Dismantle(part.Id, 1)));
            one.Disabled = spare <= 0;
            box.AddChild(one);
            var all = Btn(T("inventory.dismantleAll", ("n", Balance.DismantleShards(part.Rarity))),
                () => Act(() => State.Dismantle(part.Id, spare)));
            all.Disabled = spare <= 0;
            box.AddChild(all);
        }

        if (part.Source == ItemSource.Gacha && part.Rarity != Rarity.SS)
        {
            var next = part.Rarity switch { Rarity.N => Rarity.R, Rarity.R => Rarity.S, _ => Rarity.SS };
            var merge = Btn(T("inventory.mergeBtn",
                    ("rarity", T(Catalog.RarityKey(next))),
                    ("slot", T(Catalog.SlotKey(part.Slot)))),
                () => Act(() => State.Synthesize(part.Id)));
            merge.Disabled = spare < 3;
            box.AddChild(merge);
        }

        col.AddChild(card);
        return col;
    }

    private PanelContainer SetChip(string set)
    {
        var chip = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ShrinkBegin };
        chip.AddThemeStyleboxOverride("panel", Ui.Chip(Ui.PanelAlt));
        var l = new Label { Text = SetDisplayName(set) };
        l.AddThemeFontSizeOverride("font_size", 13);
        l.AddThemeColorOverride("font_color", Ui.InkMuted);
        chip.AddChild(l);
        return chip;
    }

    /// <summary>Set names come from pack data; translations live in the page i18n when available.</summary>
    private string SetDisplayName(string set)
    {
        string key = "collection.set." + set;
        if (Txt.Has(key)) return T(key);
        return set.Length == 0 ? set : char.ToUpperInvariant(set[0]) + set[1..];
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
