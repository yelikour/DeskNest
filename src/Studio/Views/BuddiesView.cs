using DeskNest.App;
using DeskNest.Core;
using Godot;

namespace DeskNest.Studio;

/// <summary>"Buddies" tab: the cast, how each one is doing, and hands-on care.</summary>
public sealed partial class BuddiesView : TabView
{
    public override string Id => "buddies";

    private PreviewRig? _preview;
    private Label? _focusLabel;

    public override void Build()
    {
        Clear();
        var oc = Oc;
        var root = Row(18);
        AddChild(root);
        root.AddChild(BuildCastList());
        if (oc == null) return;
        root.AddChild(Expand(BuildCenter(oc)));
        root.AddChild(BuildSide(oc));
    }

    private Control BuildCastList()
    {
        var col = Col(10);
        col.CustomMinimumSize = new Vector2(260, 0);
        col.AddChild(Ui.Heading(T("buddies.title")));
        var scroll = new ScrollContainer { CustomMinimumSize = new Vector2(250, 560), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsVertical = SizeFlags.ExpandFill };
        var list = Col(6);
        list.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        string? selected = Oc?.Id;
        foreach (var o in State.Data.Ocs)
        {
            string hidden = o.Active ? "" : "   · " + T("buddies.hidden");
            var b = new Button
            {
                Text = o.Name + "   Lv." + o.Level + hidden,
                Alignment = HorizontalAlignment.Left,
                ToggleMode = true,
                ButtonPressed = o.Id == selected,
                FocusMode = FocusModeEnum.None,
            };
            string id = o.Id;
            b.Pressed += () => State.SelectOc(id);
            list.AddChild(b);
        }
        scroll.AddChild(list);
        col.AddChild(scroll);
        col.AddChild(Btn(T("buddies.new"), () => Try(() => State.CreateOc(""))));
        return Card(col);
    }

    private Control BuildCenter(Oc oc)
    {
        var col = Col(12);
        var stage = new PanelContainer();
        stage.AddThemeStyleboxOverride("panel", Ui.Card());
        _preview = new PreviewRig(App.Art, State.Catalog.Base, new Vector2(380, 400));
        _preview.SetLook(oc.Slots, oc.Colors, State.Catalog);
        stage.AddChild(_preview);
        col.AddChild(stage);

        var nameRow = Row(8);
        var name = new LineEdit { Text = oc.Name, CustomMinimumSize = new Vector2(220, 0), MaxLength = 16 };
        name.TextSubmitted += s => State.RenameOc(oc.Id, s);
        name.FocusExited += () => { if (name.Text != oc.Name) State.RenameOc(oc.Id, name.Text); };
        nameRow.AddChild(name);
        var mood = State.MoodOf(oc);
        nameRow.AddChild(L(T("buddies.level", ("n", oc.Level)), 16, Ui.InkStrong));
        nameRow.AddChild(L(T("mood." + mood.ToString().ToLowerInvariant()), 14, Ui.Primary));
        col.AddChild(nameRow);

        int need = Balance.ExpToNext(oc.Level);
        col.AddChild(Grid(2,
            ("EXP", Bar(oc.Exp, need, Ui.Success)),
            (T("buddies.friendship"), Bar(oc.Friendship, 1000, new Color("#ff8fab")))));
        string progress = oc.Level >= State.LevelCap
            ? (State.Edition == Edition.Demo ? T("demo.levelCap", ("n", State.LevelCap)) : T("buddies.maxLevel"))
            : T("buddies.expToNext", ("n", need - oc.Exp));
        col.AddChild(L(progress, 13, Ui.InkMuted));

        col.AddChild(BuildTraits(oc));

        if (!string.IsNullOrEmpty(oc.Topic.Persona)) col.AddChild(MutedWrap(T("buddies.persona") + ": " + oc.Topic.Persona));
        return col;
    }

    private static Label MutedWrap(string text)
    {
        var l = Ui.Muted(text);
        l.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        l.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        return l;
    }

    private Control BuildTraits(Oc oc)
    {
        var box = Col(6);
        box.AddChild(Ui.Heading(T("buddies.personality"), 16));
        var rows = new List<(string, Control)>();
        foreach (var t in Catalog.AllTraits)
            rows.Add((T(Catalog.TraitKey(t)), Bar(oc.TraitValue(t), 100, Ui.Primary)));
        box.AddChild(Grid(2, rows.ToArray()));
        return Card(box);
    }

    private Control BuildSide(Oc oc)
    {
        var col = Col(12);
        col.CustomMinimumSize = new Vector2(330, 0);

        // Desktop placement
        var desk = Col(8);
        desk.AddChild(Ui.Heading(T("buddies.desktop"), 16));
        var modes = Row(6);
        foreach (var (mode, key) in new[] { (Mode.Stand, "mode.stand"), (Mode.Row, "mode.row"), (Mode.Corner, "mode.corner") })
        {
            var b = new Button { Text = T(key), ToggleMode = true, ButtonPressed = oc.Mode == mode, FocusMode = FocusModeEnum.None };
            b.Pressed += () => State.SetMode(oc.Id, mode);
            modes.AddChild(b);
        }
        desk.AddChild(modes);
        var shown = new CheckBox { Text = T("buddies.onDesktop"), ButtonPressed = oc.Active };
        shown.Toggled += on => Try(() => State.SetActive(oc.Id, on));
        desk.AddChild(shown);
        desk.AddChild(L(T("buddies.size") + ": " + oc.Size.ToString("0.0") + "x", 14, Ui.InkMuted));
        var slider = new HSlider { MinValue = 0.5, MaxValue = 2.0, Step = 0.1, Value = oc.Size, CustomMinimumSize = new Vector2(260, 20) };
        slider.ValueChanged += v => State.SetSize(oc.Id, (float)v);
        desk.AddChild(slider);
        var look = Row(8);
        look.AddChild(Btn(T("buddies.randomLook"), () => State.RandomizeLook(oc.Id)));
        look.AddChild(Btn(T("tab.dressup"), () => App.OpenStudio("dressup", oc.Id)));
        desk.AddChild(look);
        col.AddChild(Card(desk));

        // Care
        var care = Col(8);
        care.AddChild(Ui.Heading(T("buddies.care"), 16));
        var actions = Row(8);
        actions.AddChild(Btn(T("menu.pet"), () =>
        {
            State.Pat(oc.Id);
            _preview?.Express(Emotion.Happy, 1.5);
            _preview?.PlayAct(Act.Jump);
            App.Sfx.Play(Sfx.Kind.Pat);
        }));
        actions.AddChild(Btn(T("menu.feed", ("n", State.Data.Currencies.Treats)), () => Try(() =>
        {
            State.Feed(oc.Id);
            _preview?.Express(Emotion.Happy, 2);
            _preview?.PlayAct(Act.Jump);
            App.Sfx.Play(Sfx.Kind.Treat);
        })));
        care.AddChild(actions);

        care.AddChild(VSpace(6));
        care.AddChild(L(T("buddies.focus"), 15, Ui.InkStrong));
        _focusLabel = L(State.FocusRemainingSeconds > 0 ? FormatClock(State.FocusRemainingSeconds) : T("buddies.focusIdle"), 15, Ui.Primary);
        _focusLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _focusLabel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        care.AddChild(_focusLabel);
        var focus = Row(6);
        focus.AddChild(Btn(T("tray.focus25"), () => StartFocus(25)));
        focus.AddChild(Btn(T("tray.focus50"), () => StartFocus(50)));
        focus.AddChild(Btn(T("tray.focusStop"), () => State.StopFocus()));
        care.AddChild(focus);
        col.AddChild(Card(care));

        // Numbers
        var s = State.Data.Stats;
        var stats = Col(6);
        stats.AddChild(Ui.Heading(T("buddies.stats"), 16));
        stats.AddChild(L(T("sign.today") + ": " + s.KeystrokesToday.ToString("N0"), 14));
        stats.AddChild(L(T("buddies.bestDay") + ": " + s.BestKeystrokeDay.ToString("N0"), 14));
        stats.AddChild(L(T("buddies.totalKeystrokes") + ": " + s.TotalKeystrokes.ToString("N0"), 14));
        stats.AddChild(L(T("buddies.pets") + ": " + State.Data.Ocs.Sum(o => o.Pets).ToString("N0") + "   " + T("buddies.draws") + ": " + s.TotalDraws, 14));
        var played = TimeSpan.FromSeconds(s.PlaySeconds);
        stats.AddChild(L(T("buddies.playtime") + $": {(int)played.TotalHours}h {played.Minutes}m", 14));
        col.AddChild(Card(stats));

        // Danger zone
        var delete = new Button { FocusMode = FocusModeEnum.None };
        WireDelete(delete, oc.Id);
        col.AddChild(delete);
        return col;
    }

    /// <summary>Two-step confirmation so a stray click cannot erase a buddy.</summary>
    private void WireDelete(Button button, string ocId)
    {
        bool armed = false;
        double armedAt = 0;
        void Reset()
        {
            armed = false;
            button.Text = T("buddies.delete");
            button.Modulate = Colors.White;
        }
        Reset();
        button.Pressed += () =>
        {
            double now = Time.GetTicksMsec() / 1000.0;
            if (armed && now - armedAt < 4)
            {
                State.DeleteOc(ocId);
                return;
            }
            armed = true;
            armedAt = now;
            button.Text = T("buddies.deleteConfirm");
            button.Modulate = new Color(1.6f, 0.7f, 0.7f);
        };
        button.MouseExited += Reset;
    }

    private void StartFocus(int minutes)
    {
        try
        {
            State.StartFocus(minutes);
            if (State.Data.Ocs.All(o => o.Mode != Mode.Row)) State.SetModeAll(Mode.Row);
            App.Toast(T("toast.focusStart", ("n", minutes)));
        }
        catch (GameRuleException e) { App.Toast(T(e.Reason)); }
    }

    private static string FormatClock(int seconds) => $"{seconds / 60:D2}:{seconds % 60:D2}";

    public override void RefreshLight()
    {
        if (_focusLabel == null) return;
        int left = State.FocusRemainingSeconds;
        _focusLabel.Text = left > 0 ? FormatClock(left) : T("buddies.focusIdle");
    }
}
