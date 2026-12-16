using DeskNest.App;
using DeskNest.Core;
using Godot;

namespace DeskNest.Studio;

/// <summary>
/// "Personality" tab: trait bars, the setting-card words woven into a buddy's speech,
/// unlockable expressions and acts, and the journal of past inspirations.
/// </summary>
public sealed partial class PersonalityView : TabView
{
    public override string Id => "personality";

    private PreviewRig? _preview;
    private Label? _sample;

    public override void Build()
    {
        Clear();
        _preview = null;
        _sample = null;
        var oc = Oc;
        if (oc == null)
        {
            var note = Col(10);
            note.AddChild(Ui.Heading(T("personality.title"), 20));
            note.AddChild(VSpace(6));
            note.AddChild(L(T("personality.selectFirst"), 15, Ui.InkMuted));
            AddChild(Expand(Card(note)));
            return;
        }

        var root = Row(18);
        AddChild(root);
        var left = Col(12);
        left.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        root.AddChild(left);
        left.AddChild(BuildTopicCard(oc));
        left.AddChild(BuildUnlockables(oc));
        left.AddChild(BuildJournal(oc));
        root.AddChild(BuildRightColumn(oc));
    }

    // ---- left column -------------------------------------------------------------------

    /// <summary>Setting cards: editable words that are substituted into the buddy's lines.</summary>
    private Control BuildTopicCard(Oc oc)
    {
        var col = Col(8);
        col.AddChild(Ui.Heading(T("personality.settingCards"), 16));
        col.AddChild(Hint(T("personality.settingHint"), 13));

        var claim = new LineEdit { Text = oc.Topic.Claim, MaxLength = 12 };
        var prefix = new LineEdit { Text = oc.Topic.Prefix, MaxLength = 24 };
        var suffix = new LineEdit { Text = oc.Topic.Suffix, MaxLength = 24 };
        var userCall = new LineEdit { Text = oc.Topic.UserCall, MaxLength = 16 };
        var persona = new LineEdit { Text = oc.Topic.Persona, MaxLength = 200 };

        TopicFields Fields() => new()
        {
            Claim = claim.Text.Trim(),
            Prefix = prefix.Text.Trim(),
            Suffix = suffix.Text.Trim(),
            UserCall = userCall.Text.Trim(),
            Persona = persona.Text.Trim(),
        };
        void RefreshSample() => ShowSample(oc, Fields());
        void Save()
        {
            var fields = Fields();
            var t = oc.Topic;
            bool unchanged = fields.Claim == t.Claim && fields.Prefix == t.Prefix && fields.Suffix == t.Suffix
                && fields.UserCall == t.UserCall && fields.Persona == t.Persona;
            if (unchanged) return;
            Try(() => State.SetTopic(oc.Id, fields));
            RefreshSample();
        }
        void Wire(LineEdit e)
        {
            e.TextSubmitted += _ => Save();
            e.FocusExited += Save;
            e.TextChanged += _ => RefreshSample();
        }
        Wire(claim); Wire(prefix); Wire(suffix); Wire(userCall); Wire(persona);

        Control Presets(LineEdit target, string keyPrefix)
        {
            var row = Row(6);
            var pad = new Control { CustomMinimumSize = new Vector2(106, 0) };
            row.AddChild(pad);
            var flow = new HFlowContainer();
            flow.AddThemeConstantOverride("h_separation", 6);
            flow.AddThemeConstantOverride("v_separation", 4);
            for (int i = 0; i < 4; i++)
            {
                string key = keyPrefix + i;
                if (!Txt.Has(key)) continue;
                string text = T(key);
                var chip = new Button { Text = text, FocusMode = FocusModeEnum.None };
                chip.AddThemeFontSizeOverride("font_size", 13);
                chip.AddThemeStyleboxOverride("normal", Ui.Chip(Ui.PanelAlt));
                chip.AddThemeStyleboxOverride("hover", Ui.Chip(new Color("#e6ddff")));
                chip.AddThemeStyleboxOverride("pressed", Ui.Chip(new Color("#d7cbff")));
                chip.Pressed += () =>
                {
                    target.Text = text;
                    Save();
                };
                flow.AddChild(chip);
            }
            row.AddChild(Expand(flow));
            return row;
        }

        col.AddChild(FieldRow(T("personality.claim"), claim));
        col.AddChild(Presets(claim, "topic.claim.opt"));
        col.AddChild(FieldRow(T("personality.userCall"), userCall));
        col.AddChild(Presets(userCall, "topic.userCall.opt"));
        col.AddChild(FieldRow(T("personality.prefix"), prefix));
        col.AddChild(FieldRow(T("personality.suffix"), suffix));
        col.AddChild(FieldRow(T("personality.persona"), persona));
        return Card(col);
    }

    private static Control FieldRow(string label, LineEdit edit)
    {
        var row = Row(10);
        var l = L(label, 14, Ui.InkMuted);
        l.CustomMinimumSize = new Vector2(96, 0);
        l.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        row.AddChild(l);
        row.AddChild(Expand(edit));
        return row;
    }

    /// <summary>Expressions cost gems, acts cost skill points; both preview on the rig once owned.</summary>
    private Control BuildUnlockables(Oc oc)
    {
        var col = Col(8);
        col.SizeFlagsHorizontal = SizeFlags.ExpandFill;

        var expr = Col(6);
        expr.AddChild(Ui.Heading(T("personality.expressions"), 16));
        expr.AddChild(L(T("currency.gems") + ": " + State.Data.Currencies.Gems, 13, Ui.InkMuted));
        var exprGrid = new GridContainer { Columns = 4 };
        exprGrid.AddThemeConstantOverride("h_separation", 8);
        exprGrid.AddThemeConstantOverride("v_separation", 8);
        exprGrid.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        foreach (var def in Catalog.Expressions)
        {
            bool unlocked = oc.UnlockedExpressions.Contains(def.Id);
            Emotion id = def.Id;
            exprGrid.AddChild(Tile(
                T(Catalog.ExpressionKey(id)),
                unlocked ? T("personality.unlocked") : T("personality.costGems", ("n", def.Cost)),
                unlocked,
                () => PressExpression(oc, id, unlocked)));
        }
        expr.AddChild(exprGrid);
        col.AddChild(Card(expr));

        var acts = Col(6);
        acts.AddChild(Ui.Heading(T("personality.acts"), 16));
        acts.AddChild(L(T("currency.skillPoints") + ": " + State.Data.Currencies.SkillPoints, 13, Ui.InkMuted));
        var actGrid = new GridContainer { Columns = 4 };
        actGrid.AddThemeConstantOverride("h_separation", 8);
        actGrid.AddThemeConstantOverride("v_separation", 8);
        actGrid.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        foreach (var def in Catalog.Acts)
        {
            bool unlocked = oc.UnlockedActs.Contains(def.Id);
            Act id = def.Id;
            actGrid.AddChild(Tile(
                T(Catalog.ActKey(id)),
                unlocked ? T("personality.unlocked") : T("personality.costSkill", ("n", def.Cost)),
                unlocked,
                () => PressAct(oc, id, unlocked)));
        }
        acts.AddChild(actGrid);
        col.AddChild(Card(acts));
        return col;
    }

    private void PressExpression(Oc oc, Emotion id, bool unlocked)
    {
        if (unlocked)
        {
            _preview?.Express(id, 2.2);
            return;
        }
        bool ok = false;
        Try(() => ok = State.UnlockExpression(oc.Id, id));
        if (!ok) return;
        App.Sfx.Play(Sfx.Kind.Gem);
        _preview?.Express(id, 2.2);
    }

    private void PressAct(Oc oc, Act id, bool unlocked)
    {
        if (unlocked)
        {
            _preview?.PlayAct(id);
            return;
        }
        bool ok = false;
        Try(() => ok = State.UnlockAct(oc.Id, id));
        if (!ok) return;
        App.Sfx.Play(Sfx.Kind.LevelUp);
        _preview?.PlayAct(id);
    }

    /// <summary>Journal: the thirty most recent choices made in inspirations with this buddy.</summary>
    private Control BuildJournal(Oc oc)
    {
        var col = Col(6);
        col.AddChild(Ui.Heading(T("personality.journal"), 16));
        var records = State.Data.Inspirations
            .Where(r => r.OcId == oc.Id)
            .OrderByDescending(r => r.At)
            .Take(30)
            .ToList();
        if (records.Count == 0)
        {
            col.AddChild(Hint(T("personality.journalEmpty"), 13));
            return Card(col);
        }
        var scroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(0, 230),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
            SizeFlagsVertical = SizeFlags.ExpandFill,
        };
        var list = Col(6);
        list.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        long now = State.Clock.NowMs;
        foreach (var r in records)
        {
            string key = "insp." + r.Id + ".o" + r.Option;
            var row = Row(10);
            var option = L(T(key), 13);
            option.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            option.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            row.AddChild(option);
            row.AddChild(L(RelativeTime(r.At, now), 12, Ui.InkMuted));
            list.AddChild(row);
        }
        scroll.AddChild(list);
        col.AddChild(scroll);
        return Card(col);
    }

    private string RelativeTime(long atMs, long nowMs)
    {
        var at = DateTimeOffset.FromUnixTimeMilliseconds(atMs).LocalDateTime;
        var now = DateTimeOffset.FromUnixTimeMilliseconds(nowMs).LocalDateTime;
        double minutes = Math.Max(0, (now - at).TotalMinutes);
        if (minutes < 1) return T("personality.justNow");
        if (minutes < 60) return T("personality.minutesAgo", ("n", (int)minutes));
        if (minutes < 1440) return T("personality.hoursAgo", ("n", (int)(minutes / 60)));
        return T("personality.daysAgo", ("n", (int)(minutes / 1440)));
    }

    // ---- right column ------------------------------------------------------------------

    private Control BuildRightColumn(Oc oc)
    {
        var col = Col(10);
        col.CustomMinimumSize = new Vector2(330, 0);

        var stage = new PanelContainer();
        stage.AddThemeStyleboxOverride("panel", Ui.Card());
        _preview = new PreviewRig(App.Art, State.Catalog.Base, new Vector2(300, 330));
        _preview.SetLook(oc.Slots, oc.Colors, State.Catalog);
        stage.AddChild(_preview);
        col.AddChild(stage);

        col.AddChild(L(T("personality.sampleTitle"), 12, Ui.InkMuted));
        var bubble = new PanelContainer();
        bubble.AddThemeStyleboxOverride("panel", Ui.Card(dark: true, radius: 14));
        _sample = new Label { Text = SampleLine(oc, oc.Topic), AutowrapMode = TextServer.AutowrapMode.WordSmart };
        _sample.AddThemeFontSizeOverride("font_size", 14);
        _sample.AddThemeColorOverride("font_color", Colors.White);
        bubble.AddChild(_sample);
        col.AddChild(bubble);

        var traits = Col(6);
        traits.AddChild(Ui.Heading(T("buddies.personality"), 16));
        var rows = new List<(string, Control)>();
        foreach (var t in Catalog.AllTraits)
            rows.Add((T(Catalog.TraitKey(t)), Bar(oc.TraitValue(t), 100, Ui.Primary)));
        traits.AddChild(Grid(2, rows.ToArray()));
        traits.AddChild(Hint(T("personality.traitsHint")));
        col.AddChild(Expand(Card(traits)));
        return col;
    }

    private void ShowSample(Oc oc, TopicFields fields)
    {
        if (_sample == null) return;
        _sample.Text = SampleLine(oc, fields);
    }

    /// <summary>Render the sample line with candidate text, without touching the real state.</summary>
    private string SampleLine(Oc oc, TopicFields fields) =>
        State.I18n.Fill("line.sample", new Oc { Id = oc.Id, Name = oc.Name, Level = oc.Level, Topic = fields }, State.MoodOf(oc));

    // ---- small builders ----------------------------------------------------------------

    private static Button Tile(string name, string sub, bool unlocked, Action press)
    {
        var b = new Button { CustomMinimumSize = new Vector2(120, 58), FocusMode = FocusModeEnum.None, TooltipText = name };
        Color border = unlocked ? Ui.Primary : Ui.Line;
        b.AddThemeStyleboxOverride("normal", TileStyle(Ui.Panel, border, 1));
        b.AddThemeStyleboxOverride("hover", TileStyle(Ui.PanelAlt, border, 2));
        b.AddThemeStyleboxOverride("pressed", TileStyle(Ui.PanelAlt, Ui.Primary, 2));

        var box = Col(1);
        box.MouseFilter = MouseFilterEnum.Ignore;
        box.AnchorRight = 1f;
        box.AnchorBottom = 1f;
        box.OffsetLeft = 8;
        box.OffsetTop = 6;
        box.OffsetRight = -8;
        box.OffsetBottom = -6;
        box.Alignment = BoxContainer.AlignmentMode.Center;
        var nameL = new Label { Text = name, HorizontalAlignment = HorizontalAlignment.Center };
        nameL.AddThemeFontSizeOverride("font_size", 13);
        nameL.AddThemeColorOverride("font_color", unlocked ? Ui.InkStrong : Ui.InkMuted);
        var subL = new Label { Text = sub, HorizontalAlignment = HorizontalAlignment.Center };
        subL.AddThemeFontSizeOverride("font_size", 11);
        subL.AddThemeColorOverride("font_color", unlocked ? Ui.Success : Ui.Accent);
        box.AddChild(nameL);
        box.AddChild(subL);
        b.AddChild(box);

        b.Pressed += press;
        return b;
    }

    private static StyleBoxFlat TileStyle(Color bg, Color border, int width)
    {
        var sb = Ui.StyleFlat(bg, 12);
        sb.BorderColor = border;
        sb.BorderWidthLeft = width; sb.BorderWidthTop = width;
        sb.BorderWidthRight = width; sb.BorderWidthBottom = width;
        return sb;
    }
}
