using DeskNest.App;
using DeskNest.Art;
using DeskNest.Core;
using Godot;

namespace DeskNest.Studio;

/// <summary>"Dress up" tab: pick a slot, browse pieces by rarity, recolour, preview.</summary>
public sealed partial class DressUpView : TabView
{
    public override string Id => "dressup";

    private Category _category = Category.Hair;
    private Slot _slot = Slot.HairFront;
    private Rarity? _rarity;
    private bool _ownedOnly;
    private PreviewRig? _preview;

    public DressUpView()
    {
        (_category, _slot) = StartingSlot();
    }

    private (Category, Slot) StartingSlot()
    {
        foreach (var c in Catalog.Categories)
            if (c.Slots.Length > 0 && State.Catalog.BySlot[c.Slots[0]].Count > 0) return (c.Id, c.Slots[0]);
        return (Category.Hair, Slot.HairFront);
    }

    public override void Build()
    {
        Clear();
        var oc = RequireOc();
        var root = Row(18);
        AddChild(root);
        root.AddChild(BuildSidebar());
        root.AddChild(Expand(BuildGrid(oc)));
        root.AddChild(BuildPreview(oc));
    }

    // ---- categories and slots ----------------------------------------------------------------

    private Control BuildSidebar()
    {
        var col = Col(8);
        col.CustomMinimumSize = new Vector2(210, 0);
        col.AddChild(Ui.Heading(T("tab.dressup")));
        foreach (var cat in Catalog.Categories)
        {
            bool hasParts = cat.Slots.Any(s => State.Catalog.BySlot[s].Count > 0);
            if (!hasParts) continue;
            var b = new Button { Text = T(Catalog.CategoryKey(cat.Id)), ToggleMode = true, ButtonPressed = cat.Id == _category, Alignment = HorizontalAlignment.Left, FocusMode = FocusModeEnum.None };
            b.Pressed += () =>
            {
                _category = cat.Id;
                _slot = cat.Slots.FirstOrDefault(s => State.Catalog.BySlot[s].Count > 0, Slot.Custom);
            };
            col.AddChild(b);
            if (cat.Id == _category)
            {
                foreach (var slot in cat.Slots.Where(s => State.Catalog.BySlot[s].Count > 0))
                {
                    var sb = new Button
                    {
                        Text = "      " + T(Catalog.SlotKey(slot)),
                        ToggleMode = true,
                        ButtonPressed = slot == _slot,
                        Flat = true,
                        Alignment = HorizontalAlignment.Left,
                        FocusMode = FocusModeEnum.None,
                    };
                    Slot captured = slot;
                    sb.Pressed += () => _slot = captured;
                    col.AddChild(sb);
                }
            }
        }
        return Card(col);
    }

    // ---- the grid -----------------------------------------------------------------------------

    private Control BuildGrid(Oc oc)
    {
        var col = Col(10);

        var filters = Row(6);
        filters.AddChild(FilterChip(T("dressup.all"), _rarity == null, () => _rarity = null));
        foreach (var r in Catalog.Rarities) filters.AddChild(FilterChip(r.ToString(), _rarity == r, () => _rarity = r, r));
        var owned = new Button { Text = T("dressup.ownedOnly"), ToggleMode = true, ButtonPressed = _ownedOnly, FocusMode = FocusModeEnum.None };
        owned.Toggled += on => _ownedOnly = on;
        filters.AddChild(owned);
        col.AddChild(filters);
        col.AddChild(Hint(T(Catalog.SlotKey(_slot)) + "  ·  " + T("dressup.hint"), 13));

        var scroll = new ScrollContainer { CustomMinimumSize = new Vector2(0, 520), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsVertical = SizeFlags.ExpandFill };
        // A flow rather than a grid: tiles wrap to however many columns the window allows.
        var grid = new HFlowContainer();
        grid.AddThemeConstantOverride("h_separation", 8);
        grid.AddThemeConstantOverride("v_separation", 8);
        grid.SizeFlagsHorizontal = SizeFlags.ExpandFill;

        string? equipped = oc.Slots.GetValueOrDefault(_slot);
        var parts = State.Catalog.BySlot[_slot]
            .Where(p => (_rarity == null || p.Rarity == _rarity) && (!_ownedOnly || State.Owns(p)) && State.Catalog.Find(p.Id) != null)
            .OrderByDescending(p => State.Owns(p))
            .ThenBy(p => p.Rarity)
            .ThenBy(p => p.Name);
        int shown = 0;
        foreach (var part in parts)
        {
            grid.AddChild(PartCell(part, part.Id == equipped, oc));
            shown++;
        }
        if (shown == 0) grid.AddChild(L(T("dressup.nothingHere"), 14, Ui.InkMuted));
        scroll.AddChild(grid);
        col.AddChild(scroll);

        // Optional slots can be emptied; required ones always fall back to the starter piece.
        var footer = Row(8);
        if (!Balance.RequiredSlots.Contains(_slot) && oc.Slots.ContainsKey(_slot))
        {
            footer.AddChild(Btn(T("dressup.takeOff", ("slot", T(Catalog.SlotKey(_slot)))), () => State.Unequip(oc.Id, _slot)));
        }
        footer.AddChild(Btn(T("buddies.randomLook"), () => State.RandomizeLook(oc.Id)));
        footer.AddChild(Btn(T("dressup.reset"), () => State.ResetLook(oc.Id)));
        col.AddChild(footer);
        return col;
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

    /// <summary>A square tile: the piece worn by the starter character, its name, and a count.</summary>
    private Button PartCell(PartDef part, bool equipped, Oc oc)
    {
        bool owned = State.Owns(part);
        bool known = owned || State.Data.Discovered.Contains(part.Id);
        int count = State.CountOwned(part.Id);
        string label = known ? PartName(part) : T("dressup.unknown");
        if (owned && count > 1) label += "  x" + count;
        if (equipped) label = T("dressup.worn") + "  " + label;

        string tip = known ? label + "  ·  " + T(Catalog.RarityKey(part.Rarity)) : T("dressup.unknownHint");
        var b = new Button
        {
            CustomMinimumSize = new Vector2(150, 168),
            FocusMode = FocusModeEnum.None,
            TooltipText = tip,
        };
        var color = Ui.Rarity(part.Rarity);
        b.AddThemeStyleboxOverride("normal", CellStyle(Ui.Panel, equipped ? Ui.Primary : (known ? color : Ui.Line), equipped ? 3 : 1));
        b.AddThemeStyleboxOverride("hover", CellStyle(Ui.PanelAlt, equipped ? Ui.Primary : color, 2));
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
            Modulate = known ? Colors.White : new Color(0.1f, 0.08f, 0.2f, 0.85f),
        };
        if (known && !owned) icon.Modulate = new Color(0.7f, 0.7f, 0.75f);
        var name = new Label
        {
            Text = label,
            HorizontalAlignment = HorizontalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            MouseFilter = MouseFilterEnum.Ignore,
            CustomMinimumSize = new Vector2(0, 34),
        };
        name.AddThemeFontSizeOverride("font_size", 12);
        name.AddThemeColorOverride("font_color", owned ? Ui.InkStrong : Ui.InkMuted);
        box.AddChild(icon);
        box.AddChild(name);
        b.AddChild(box);

        b.Pressed += () =>
        {
            if (!State.Owns(part))
            {
                App.Toast(known ? T("dressup.notOwned") : T("dressup.unknownHint"));
                return;
            }
            if (part.Id == oc.Slots.GetValueOrDefault(part.Slot))
            {
                State.Unequip(oc.Id, part.Slot);
                return;
            }
            Try(() => State.Equip(oc.Id, part.Id));
            App.Sfx.Play(Sfx.Kind.Click);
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

    // ---- preview and colours ----------------------------------------------------------------------

    private Control BuildPreview(Oc oc)
    {
        var col = Col(10);
        col.CustomMinimumSize = new Vector2(340, 0);
        var stage = new PanelContainer();
        stage.AddThemeStyleboxOverride("panel", Ui.Card());
        _preview = new PreviewRig(App.Art, State.Catalog.Base, new Vector2(320, 350));
        _preview.SetLook(oc.Slots, oc.Colors, State.Catalog);
        stage.AddChild(_preview);
        col.AddChild(stage);

        var save = Row(8);
        save.AddChild(Btn(T("buddies.randomLook"), () => State.RandomizeLook(oc.Id)));
        save.AddChild(Btn(T("dressup.reset"), () => State.ResetLook(oc.Id)));
        col.AddChild(save);

        var pal = State.Catalog.Palettes;
        col.AddChild(SwatchRow("skin", pal.Skin, oc, TintChannel.Skin));
        col.AddChild(SwatchRow("hair", pal.Hair, oc, TintChannel.Hair));
        col.AddChild(SwatchRow("eye", pal.Eye, oc, TintChannel.Eye));
        col.AddChild(SwatchRow("accent", pal.Accent, oc, TintChannel.Accent));
        col.AddChild(Hint(T("dressup.colourHint")));
        col.AddChild(BuildCustomCard());
        return col;
    }

    private Control SwatchRow(string key, IReadOnlyList<string> colors, Oc oc, TintChannel channel)
    {
        var row = Row(8);
        var name = L(T("palette." + key), 13, Ui.InkMuted);
        name.CustomMinimumSize = new Vector2(52, 0);
        name.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(name);
        var wrap = new HFlowContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        wrap.AddThemeConstantOverride("h_separation", 6);
        wrap.AddThemeConstantOverride("v_separation", 6);
        for (int i = 0; i < colors.Count; i++)
        {
            int index = i;
            bool on = channel switch
            {
                TintChannel.Skin => oc.Colors.Skin == i,
                TintChannel.Hair => oc.Colors.Hair == i,
                TintChannel.Eye => oc.Colors.Eye == i,
                _ => oc.Colors.Accent == i,
            };
            var b = new Button { ToggleMode = true, ButtonPressed = on, FocusMode = FocusModeEnum.None, CustomMinimumSize = new Vector2(34, 28), TooltipText = T("palette." + key) };
            var c = Color.FromHtml(colors[i]);
            var normal = Ui.StyleFlat(c, 8); normal.BorderColor = on ? Ui.InkStrong : c.Darkened(0.2f); normal.BorderWidthLeft = normal.BorderWidthTop = normal.BorderWidthRight = normal.BorderWidthBottom = on ? 3 : 1;
            b.AddThemeStyleboxOverride("normal", normal);
            b.AddThemeStyleboxOverride("hover", Ui.StyleFlat(c.Lightened(0.12f), 8));
            b.AddThemeStyleboxOverride("pressed", normal);
            b.AddThemeStyleboxOverride("hover_pressed", normal);
            b.Pressed += () =>
            {
                var colorsNow = oc.Colors;
                State.SetColors(oc.Id, channel switch
                {
                    TintChannel.Skin => New(index, colorsNow.Hair, colorsNow.Eye, colorsNow.Accent),
                    TintChannel.Hair => New(colorsNow.Skin, index, colorsNow.Eye, colorsNow.Accent),
                    TintChannel.Eye => New(colorsNow.Skin, colorsNow.Hair, index, colorsNow.Accent),
                    _ => New(colorsNow.Skin, colorsNow.Hair, colorsNow.Eye, index),
                });
            };
            wrap.AddChild(b);
        }
        row.AddChild(wrap);
        return row;

        static OcColors New(int skin, int hair, int eye, int accent) => new() { Skin = skin, Hair = hair, Eye = eye, Accent = accent };
    }

    // ---- custom pieces ----------------------------------------------------------------------

    /// <summary>Slots a player-uploaded PNG may go in; required slots stay with the pack so a look is always complete.</summary>
    private static readonly Slot[] CustomSlots = [Slot.Custom, Slot.Hat, Slot.HairAccessory, Slot.Glasses, Slot.Ears, Slot.Ahoge, Slot.Tail, Slot.Wings, Slot.Halo];
    private Slot _customSlot = Slot.Custom;

    private Control BuildCustomCard()
    {
        var col = Col(8);
        col.AddChild(Ui.Heading(T("dressup.custom.title"), 16));
        col.AddChild(Hint(T("dressup.custom.hint")));

        var pick = Row(8);
        var slotOption = new OptionButton { FocusMode = FocusModeEnum.None, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        foreach (var slot in CustomSlots) slotOption.AddItem(T(Catalog.SlotKey(slot)), (int)slot);
        slotOption.Selected = (int)_customSlot;
        slotOption.ItemSelected += index => _customSlot = (Slot)index;
        pick.AddChild(slotOption);
        pick.AddChild(Btn(T("dressup.custom.upload"), UploadCustom));
        col.AddChild(pick);

        var mine = State.Catalog.BySlot[_customSlot].Where(p => p.Source == ItemSource.Custom).ToList();
        if (mine.Count == 0) col.AddChild(L(T("dressup.custom.none"), 13, Ui.InkMuted));
        foreach (var part in mine)
        {
            var line = Row(8);
            var name = L(PartName(part), 14);
            name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            line.AddChild(name);
            line.AddChild(Btn(T("dressup.custom.remove"), () => Try(() =>
            {
                State.RemoveCustomPart(part);
                State.RefreshCatalog();
            })));
            col.AddChild(line);
        }
        return Card(col);
    }

    /// <summary>The dialog belongs to the studio window, so a page rebuild underneath it cannot close it.</summary>
    private void UploadCustom()
    {
        var dlg = new FileDialog
        {
            FileMode = FileDialog.FileModeEnum.OpenFile,
            Access = FileDialog.AccessEnum.Filesystem,
            Filters = ["*.png ; PNG image"],
            UseNativeDialog = true,
            Title = T("dressup.custom.upload"),
        };
        App.Studio.AddChild(dlg);
        dlg.FileSelected += path =>
        {
            dlg.QueueFree();
            ImportCustom(path);
        };
        dlg.Canceled += dlg.QueueFree;
        dlg.PopupCentered(new Vector2I(760, 520));
    }

    /// <summary>Copy a player's PNG into the user folder as a custom piece, then index it and put it on.</summary>
    private void ImportCustom(string path)
    {
        var result = CustomPieces.Import(path, _customSlot, State.Catalog, State.Data.CustomParts);
        if (result.Part is not { } part)
        {
            App.Toast(T(result.Error ?? "dressup.custom.badFile"));
            return;
        }
        State.AddCustomPart(part);
        State.RefreshCatalog();
        _category = Catalog.CategoryOf(_customSlot);
        _slot = _customSlot;
        if (Oc is { } oc) Try(() => State.Equip(oc.Id, part.Id));
        App.Toast(T("dressup.custom.added"));
        App.Sfx.Play(Sfx.Kind.Idea);
    }
}
