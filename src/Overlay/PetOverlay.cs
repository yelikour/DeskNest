using DeskNest.App;
using DeskNest.Core;
using DeskNest.Pet;
using DeskNest.Platform;
using Godot;

namespace DeskNest.Overlay;

/// <summary>
/// The transparent always-on-top layer the characters live on. One per display.
/// Places characters for their mode, handles pointer input, and keeps the window click-through
/// everywhere except where a character (or a dialog) is drawn.
/// </summary>
public sealed partial class PetOverlay : Node2D
{
    private const float RowPitch = 224f;

    public int ScreenIndex { get; }
    public Window Host { get; }

    private readonly Dictionary<string, PetView> _views = [];
    private readonly Random _rng;
    private readonly CanvasLayer _ui;
    private readonly InspirationDialog _dialog;
    private readonly WelcomeCard _welcome;
    private readonly KeystrokeSign _sign;
    private PopupMenu? _menu;
    private double _time;
    private Vector2 _mouse = new(-9999, -9999);
    private PetView? _press;
    private Vector2 _pressMouse;
    private double _pressAt;
    private bool _pressMoved;
    private double _lastStroke;
    private bool _clickThrough = true;
    private int _winId;
    private nint _hwnd;
    private long _idleCoins;
    private double _idleShownAt;
    private PanelContainer? _toast;
    private double _toastUntil;
    private float _rowLeft, _rowTop;

    public PetOverlay(Window host, int screenIndex, int? seed = null)
    {
        Host = host;
        ScreenIndex = screenIndex;
        _rng = new Random(seed ?? System.Security.Cryptography.RandomNumberGenerator.GetInt32(int.MaxValue));
        _ui = new CanvasLayer { Name = "Ui" };
        AddChild(_ui);
        // Everything drawn in the layer goes under one root so the opacity setting can fade it.
        _uiRoot = new Control { MouseFilter = Control.MouseFilterEnum.Ignore, AnchorRight = 1f, AnchorBottom = 1f };
        _ui.AddChild(_uiRoot);
        _dialog = new InspirationDialog();
        _dialog.Chosen += OnDialogChosen;
        _dialog.Dismissed += CloseDialog;
        _uiRoot.AddChild(_dialog);
        _welcome = new WelcomeCard();
        _welcome.Dismissed += CloseWelcome;
        _welcome.StudioRequested += () => { CloseWelcome(); GameApp.Instance.OpenStudio(); };
        _uiRoot.AddChild(_welcome);
        _sign = new KeystrokeSign();
        _uiRoot.AddChild(_sign);
        GameApp.Instance.State.Emitted += OnGameEvents;
    }

    public override void _Ready()
    {
        _winId = (int)Host.GetWindowId();
        _hwnd = WindowChrome.HandleOf(Host);
        WindowChrome.MakeToolWindow(_hwnd);
    }

    public override void _ExitTree()
    {
        if (GameApp.Instance != null) GameApp.Instance.State.Emitted -= OnGameEvents;
    }

    public Vector2 ViewSize => GetViewportRect().Size;

    public bool ClickThrough => _clickThrough;
    public bool WelcomeOpen => _welcome.IsOpen;

    private void CloseWelcome()
    {
        _welcome.Hide();
        GameApp.Instance.State.MarkTutorialDone();
    }

    /// <summary>Where a test should click to dismiss the welcome card: its button, in device pixels.</summary>
    public bool WelcomeButton(out Vector2I screen)
    {
        screen = Vector2I.Zero;
        if (!_welcome.IsOpen) return false;
        return ToScreen(_welcome.Position + _welcome.Size - new Vector2(60, 28), out screen);
    }

    public string MenuInfo => _menu?.Visible != true ? "-" : $"{_menu.Size} pos={_menu.Position} native={!Host.GuiEmbedSubwindows}";

    /// <summary>Where a test should click to hit the first buddy: its centre in device pixels.</summary>
    public bool PetCentre(out Vector2I screen)
    {
        screen = Vector2I.Zero;
        var v = _views.Values.FirstOrDefault(x => x.Oc != null);
        if (v == null) return false;
        return ToScreen(v.Bounds.GetCenter(), out screen);
    }

    /// <summary>Centre of a context-menu entry (by command name) in device pixels. False when the menu is closed.</summary>
    public bool MenuItemAt(string command, out Vector2I screen)
    {
        screen = Vector2I.Zero;
        if (_menu?.Visible != true || !Enum.TryParse<Cmd>(command, true, out Cmd cmd)) return false;
        int index = _menu.GetItemIndex((int)cmd);
        if (index < 0) return false;
        // Rows stack downwards from the panel's inner edge, mirroring PopupMenu's own layout.
        float text = _menu.GetThemeFont("font").GetHeight(_menu.GetThemeFontSize("font_size"));
        float y = _menu.GetThemeStylebox("panel").GetMargin(Godot.Side.Top);
        for (int i = 0; i < index; i++)
        {
            float row = _menu.IsItemSeparator(i) ? _menu.GetThemeStylebox("separator").GetMinimumSize().Y : text;
            y += row + _menu.GetThemeConstant("v_separation");
        }
        return ToScreen(_menu.Position + new Vector2(_menu.Size.X / 2, y + text / 2), out screen);
    }

    /// <summary>Window-relative design pixels → absolute device pixels, for probes that post Win32 mouse messages.</summary>
    private bool ToScreen(Vector2 local, out Vector2I screen)
    {
        screen = Vector2I.Zero;
        if (!Host.Visible) return false;
        screen = (Vector2I)(local * Ui.Scale(ScreenIndex)) + DisplayServer.WindowGetPosition(_winId);
        return true;
    }

    private float GroundY => ViewSize.Y - 4f - GroundOffset;

    /// <summary>Space kept free under the buddies' feet; recordings reserve it for their painted taskbar.</summary>
    public float GroundOffset { get; set; }

    /// <summary>Recordings drive every move themselves, so idle life stays out of the picture.</summary>
    public bool Scripted { get; set; }

    /// <summary>Recordings blank every card and bubble for their title card; the buddies stay visible.</summary>
    public bool UiHidden
    {
        set
        {
            _uiRoot.Visible = !value;
            if (value) foreach (var v in _views.Values) v.HideBubble();
        }
    }

    /// <summary>Extra room between toasts and the bottom edge; recordings lift them over a buddy at the taskbar.</summary>
    public float ToastLift { get; set; }

    public PetView? PrimaryPet => _views.Values.FirstOrDefault(v => v.Oc != null);

    /// <summary>For recordings: the same pat or poke the pointer would give.</summary>
    public void TrailerTouch(bool head)
    {
        if (PrimaryPet is not { Oc: { } oc } v) return;
        if (head) Pat(v, oc); else Poke(v, oc);
    }

    /// <summary>For recordings: where a pat (head) or poke (body) lands, in window coordinates.</summary>
    public Vector2 TouchPoint(bool head) => PrimaryPet?.TouchPoint(head) ?? ViewSize / 2;

    public override void _Process(double delta)
    {
        _time += delta;
        if (!Host.Visible) return;
        _mouse = MouseViewportPos();
        Sync();
        Layout();
        Behaviors();
        bool reduce = GameApp.Instance.State.Data.Settings.ReduceMotion;
        foreach (var v in _views.Values) v.Advance(delta, reduce, _rng);
        StrokeWhileHeld();
        if (_dialog.IsOpen && _dialog.Target != null) _dialog.Follow(_dialog.Target, ViewSize);
        if (_welcome.IsOpen) _welcome.Place(ViewSize);
        UpdateSign();
        DripIdleCoins();
        UpdateToast();
        UpdatePassthrough();
        QueueRedraw();
    }

    private Control _uiRoot = null!;

    // ---- keeping views in sync with state -------------------------------------------

    private static Dictionary<Slot, string> GuestLook(VisitCard card, Catalog cat)
    {
        var look = cat.StarterLook();
        foreach (var (slot, id) in card.Slots)
            if (cat.Find(id) != null) look[slot] = id;
        return look;
    }

    private void Sync()
    {
        var st = GameApp.Instance.State;
        var cat = st.Catalog;

        var wanted = new List<(string Id, IReadOnlyDictionary<Slot, string> Slots, OcColors Colors, Oc? Oc, VisitCard? Guest)>();
        foreach (var oc in st.Data.Ocs)
        {
            if (!oc.Active) continue;
            if (ScreenOf(oc) != ScreenIndex) continue;
            wanted.Add((oc.Id, oc.Slots, oc.Colors, oc, null));
        }
        for (int i = 0; i < st.Data.Guests.Count; i++)
        {
            var g = st.Data.Guests[i];
            wanted.Add(("guest:" + i, GuestLook(g.Card, cat), g.Card.Colors, null, g.Card));
        }

        foreach (var id in _views.Keys.ToList())
        {
            if (wanted.Any(w => w.Id == id)) continue;
            var old = _views[id];
            if (_press == old) _press = null;
            if (_dialog.Target == old) _dialog.Close();
            old.QueueFree();
            _views.Remove(id);
        }

        foreach (var w in wanted)
        {
            if (!_views.TryGetValue(w.Id, out var v))
            {
                v = new PetView(GameApp.Instance.Art, cat.Base, Ui.Font, 15) { Id = w.Id, Oc = w.Oc, Guest = w.Guest };
                AddChild(v);
                _views[w.Id] = v;
                v.SetLook(w.Slots, w.Colors, cat);
                v.NextIdleAt = _time + 4 + _rng.NextDouble() * 8;
                v.NextWanderAt = _time + 12 + _rng.NextDouble() * 20;
                if (w.Guest != null) v.GuestX = 0.3f + 0.4f * (float)_rng.NextDouble();
            }
            else if (v.Rig.LookKey != CharacterRig.KeyOf(w.Slots, w.Colors))
            {
                v.SetLook(w.Slots, w.Colors, cat);
            }
        }
    }

    // ---- placement ----------------------------------------------------------------------

    private void Layout()
    {
        var size = ViewSize;
        float ground = GroundY;
        var mine = _views.Values.Where(v => v.Oc != null).ToList();
        foreach (var v in mine) v.ViewWidth = size.X;

        var row = mine.Where(v => v.Oc!.Mode == Mode.Row).ToList();
        if (row.Count > 0)
        {
            float fit = MathF.Min(1.1f, (size.X - 60) / (row.Count * RowPitch));
            float pitch = MathF.Min(RowPitch, (size.X - 60) / row.Count);
            float start = size.X / 2 - (row.Count - 1) * pitch / 2;
            for (int i = 0; i < row.Count; i++)
            {
                var v = row[i];
                v.Target = new Vector2(start + i * pitch, ground);
                v.Size = fit * MathF.Min(v.Oc!.Size, 1.25f);
                v.Facing = 1;
                v.SetRowProps(true);
            }
            _rowLeft = start - pitch / 2;
            _rowTop = ground - 236f * row[0].Size;
        }

        foreach (var v in mine)
        {
            var oc = v.Oc!;
            switch (oc.Mode)
            {
                case Mode.Stand:
                {
                    v.SetRowProps(false);
                    v.Size = oc.Size;
                    v.PeekTarget = 1;
                    float margin = 60f * v.Size;
                    float home = Math.Clamp(oc.X * size.X, margin, size.X - margin);
                    float x = Math.Clamp(home + v.WanderTarget, margin, size.X - margin);
                    v.Target = new Vector2(x, ground);
                    break;
                }
                case Mode.Corner:
                {
                    v.SetRowProps(false);
                    v.Size = oc.Size;
                    float side = oc.X < 0.5f ? -1 : 1;
                    v.Facing = (int)-side;
                    float shown = side < 0 ? 24f * v.Size : size.X - 24f * v.Size;
                    float hidden = side < 0 ? -100f * v.Size : size.X + 100f * v.Size;
                    float peek = (float)v.Peek;
                    v.Target = new Vector2(Mathf.Lerp(hidden, shown, peek), ground + 26f * v.Size * (1 - peek));
                    break;
                }
            }
        }

        foreach (var v in _views.Values.Where(v => v.IsGuest))
        {
            v.SetRowProps(false);
            v.Size = 0.9f;
            float margin = 60f * v.Size;
            v.Target = new Vector2(Math.Clamp(v.GuestX * size.X + v.WanderTarget, margin, size.X - margin), ground);
        }
    }

    // ---- idle life ----------------------------------------------------------------------

    private double IdleInterval(Oc oc, Mode mode)
    {
        double energy = oc.TraitValue(Trait.Energy) / 100.0;
        double baseSeconds = mode switch { Mode.Row => 30, Mode.Corner => 55, _ => 20 };
        return (baseSeconds - 12 * energy) * (0.6 + 0.8 * _rng.NextDouble());
    }

    private Emotion? PickEmotion(Oc oc, Mood mood)
    {
        var pool = oc.UnlockedExpressions;
        if (pool.Count == 0) return null;
        Emotion[] preferred = mood switch
        {
            Mood.Happy or Mood.Excited => [Emotion.Happy, Emotion.Starstruck, Emotion.Smile],
            Mood.Shy => [Emotion.Shy, Emotion.Smile],
            Mood.Lonely => [Emotion.Sad, Emotion.Confused],
            Mood.Grumpy => [Emotion.Angry, Emotion.Confused],
            Mood.Focus => [Emotion.Proud, Emotion.Smile],
            _ => [Emotion.Smile, Emotion.Wink, Emotion.Happy, Emotion.Surprise],
        };
        var usable = preferred.Where(pool.Contains).ToList();
        if (usable.Count == 0) usable.AddRange(pool);
        return usable[_rng.Next(usable.Count)];
    }

    private static readonly string[] IdleEmotes = ["sparkle", "music", "star", "sweat", "question", "drop"];

    private bool _hintShown;

    private void Behaviors()
    {
        var st = GameApp.Instance.State;
        if (!_hintShown && GameApp.Instance.FirstRunHintOcId is { } hintId && _views.TryGetValue(hintId, out var hintView) && hintView.Oc != null)
        {
            // First run: the buddy says hello and a card explains the basics until it is dismissed.
            _hintShown = true;
            hintView.Say(st.I18n.Fill("line.welcome", hintView.Oc, Mood.Happy), 14);
            hintView.NextIdleAt = _time + 16;
            if (!GameApp.Instance.InTrailer) _welcome.ShowCard(st.I18n);
            else st.MarkTutorialDone();
        }
        if (_welcome.IsOpen && GameApp.Instance.FirstRunHintOcId is { } welcomeId && !_views.ContainsKey(welcomeId))
            _welcome.Hide(); // the buddy it belongs to is gone; the card returns on the next launch
        foreach (var v in _views.Values)
        {
            bool held = _press == v;
            v.Paused = held || _dialog.Target == v;
            if (Scripted) continue;

            if (v.Oc is not { } oc)
            {
                // Guests just hang out and wave now and then.
                if (!held && _time >= v.NextIdleAt)
                {
                    if (_rng.NextDouble() < 0.5) v.PlayAct(Act.Wave);
                    v.NextIdleAt = _time + 25 + 40 * _rng.NextDouble();
                }
                if (_time >= v.NextWanderAt)
                {
                    v.WanderTarget = (float)((_rng.NextDouble() - 0.5) * 220);
                    v.NextWanderAt = _time + 30 + 60 * _rng.NextDouble();
                }
                continue;
            }

            var mood = st.MoodOf(oc);
            v.Sleeping = mood == Mood.Sleepy && oc.Mode != Mode.Row && !held && !v.Paused;
            if (v.Sleeping)
            {
                if (_time >= v.NextIdleAt)
                {
                    v.ShowEmote("zzz", 2.2);
                    v.NextIdleAt = _time + 3.4;
                }
                continue;
            }

            if (st.HasPendingInspiration(oc.Id) && _time >= v.NextExclaimAt)
            {
                v.ShowEmote("idea", 1.4);
                v.NextExclaimAt = _time + 2.6;
            }

            if (oc.Mode == Mode.Stand && !held && _time >= v.NextWanderAt)
            {
                bool roam = _rng.NextDouble() < 0.35 + 0.4 * oc.TraitValue(Trait.Energy) / 100.0;
                v.WanderTarget = roam ? (float)((_rng.NextDouble() - 0.5) * Math.Min(420, ViewSize.X * 0.3)) : 0;
                v.NextWanderAt = _time + (roam ? 25 : 15) + 40 * _rng.NextDouble();
            }
            if (oc.Mode == Mode.Corner && _time >= v.NextPeekAt)
            {
                v.PeekTarget = v.PeekTarget > 0.5 ? 0 : 1;
                v.NextPeekAt = _time + (v.PeekTarget > 0.5 ? 18 : 25) + 50 * _rng.NextDouble();
            }

            if (!v.Paused && !held && _time >= v.NextIdleAt)
            {
                Idle(v, oc, mood);
                v.NextIdleAt = _time + IdleInterval(oc, oc.Mode);
            }
        }
    }

    private void Idle(PetView v, Oc oc, Mood mood)
    {
        if (v.Act != null) return;
        double r = _rng.NextDouble();
        if (oc.Mode == Mode.Corner) r *= 0.6; // corner sitters are quiet
        if (r < 0.30)
        {
            GameApp.Instance.State.Line(oc, "idle");
        }
        else if (r < 0.56)
        {
            if (PickEmotion(oc, mood) is { } e) v.Express(e, 1.6 + 1.2 * _rng.NextDouble());
        }
        else if (r < 0.72)
        {
            if (oc.UnlockedActs.Count > 0)
            {
                v.PlayAct(oc.UnlockedActs[_rng.Next(oc.UnlockedActs.Count)]);
                if (PickEmotion(oc, Mood.Happy) is { } e) v.Express(e, PetAnimator.Duration(v.Act!.Value));
            }
        }
        else if (r < 0.84)
        {
            v.ShowEmote(IdleEmotes[_rng.Next(IdleEmotes.Length)], 1.6);
        }
    }

    // ---- input -----------------------------------------------------------------------------

    private Vector2 MouseViewportPos()
    {
        var g = DisplayServer.MouseGetPosition();
        var p = DisplayServer.WindowGetPosition(_winId);
        var ws = DisplayServer.WindowGetSize(_winId);
        var vp = ViewSize;
        return new Vector2((g.X - p.X) * vp.X / Math.Max(1, ws.X), (g.Y - p.Y) * vp.Y / Math.Max(1, ws.Y));
    }

    private PetView? PetAt(Vector2 p) =>
        _views.Values.Where(v => v.Peek > 0.2 && v.HitTest(p)).OrderByDescending(v => v.Size).FirstOrDefault();

    public override void _UnhandledInput(InputEvent e)
    {
        switch (e)
        {
            case InputEventMouseMotion m:
                _mouse = m.Position;
                if (_press != null)
                {
                    if (!_pressMoved && (_mouse - _pressMouse).Length() > 8f) _pressMoved = true;
                    if (_pressMoved && _press.Oc?.Mode == Mode.Stand)
                    {
                        float margin = 60f * _press.Size;
                        _press.WanderTarget = 0;
                        _press.Target = new Vector2(Math.Clamp(_mouse.X, margin, ViewSize.X - margin), GroundY);
                        _press.Pos = _press.Pos with { Y = GroundY };
                    }
                }
                break;
            case InputEventMouseButton b when b.ButtonIndex == MouseButton.Left:
                if (b.Pressed) OnPress(b.Position);
                else OnRelease(b.Position);
                break;
            case InputEventMouseButton b when b.ButtonIndex == MouseButton.Right && b.Pressed:
                ShowMenu(b.Position);
                break;
        }
    }

    private void OnPress(Vector2 pos)
    {
        var v = PetAt(pos);
        if (v == null) return;
        if (v.Oc != null && GameApp.Instance.State.HasPendingInspiration(v.Oc.Id))
        {
            OpenDialog(v);
            GetViewport().SetInputAsHandled();
            return;
        }
        _press = v;
        _pressMouse = pos;
        _pressAt = _time;
        _pressMoved = false;
        _lastStroke = _time;
        v.Paused = true;
        GetViewport().SetInputAsHandled();
    }

    private void OnRelease(Vector2 pos)
    {
        var v = _press;
        _press = null;
        if (v == null) return;
        v.Paused = false;
        if (v.Oc is not { } oc) { v.PlayAct(Act.Wave); return; }

        if (_pressMoved && oc.Mode == Mode.Stand)
        {
            GameApp.Instance.State.SetX(oc.Id, v.Pos.X / Math.Max(1, ViewSize.X));
            v.NextWanderAt = _time + 30;
            return;
        }
        if (!_pressMoved)
        {
            if (v.IsHead(pos)) Pat(v, oc);
            else Poke(v, oc);
        }
    }

    /// <summary>Holding a finger on the head keeps stroking: a slow, steady stream of affection.</summary>
    private void StrokeWhileHeld()
    {
        if (_press == null || _pressMoved || _press.Oc == null) return;
        if (_time - _pressAt < 0.45 || _time - _lastStroke < 0.24) return;
        if (!_press.IsHead(_mouse)) return;
        _lastStroke = _time;
        bool rewarded = GameApp.Instance.State.Stroke(_press.Oc.Id);
        if (rewarded && _rng.NextDouble() < 0.5) _press.ShowEmote("heart", 1.2);
    }

    private void Pat(PetView v, Oc oc)
    {
        GameApp.Instance.State.Pat(oc.Id);
        v.Bounce();
        bool shy = oc.TraitValue(Trait.Shyness) > 65;
        v.Express(shy ? Emotion.Shy : Emotion.Happy, 1.8);
        v.ShowEmote("heart", 1.4);
        if (_rng.NextDouble() < 0.45) GameApp.Instance.State.Line(oc, "pet");
        GameApp.Instance.Sfx.Play(Sfx.Kind.Pat);
    }

    private void Poke(PetView v, Oc oc)
    {
        GameApp.Instance.State.Poke(oc.Id);
        v.Bounce();
        v.Express(oc.TraitValue(Trait.Mischief) > 60 ? Emotion.Angry : Emotion.Surprise, 1.4);
        if (_rng.NextDouble() < 0.3) GameApp.Instance.State.Line(oc, "poke");
        GameApp.Instance.Sfx.Play(Sfx.Kind.Click);
    }

    // ---- context menu ----------------------------------------------------------------------

    private enum Cmd { OpenStudio = 1, Pet, Feed, ModeStand, ModeRow, ModeCorner, DressUp, Bigger, Smaller, Hide, Settings, Quit, MoveScreen = 100 }

    private void ShowMenu(Vector2 pos)
    {
        var tr = GameApp.Instance.State.I18n;
        var v = PetAt(pos);
        _menu ??= CreateMenu();

        _menu.Clear();
        _menu.AddItem(tr.T("studio.open"), (int)Cmd.OpenStudio);
        if (v?.Oc is { } oc)
        {
            _menu.AddSeparator();
            int feed = Add(_menu, tr.T("menu.feed", ("n", GameApp.Instance.State.Data.Currencies.Treats)), (int)Cmd.Feed);
            _menu.SetItemDisabled(feed, GameApp.Instance.State.Data.Currencies.Treats <= 0);
            Add(_menu, tr.T("menu.pet"), (int)Cmd.Pet);
            _menu.AddSeparator();
            int stand = Add(_menu, tr.T("mode.stand"), (int)Cmd.ModeStand);
            int row = Add(_menu, tr.T("mode.row"), (int)Cmd.ModeRow);
            int corner = Add(_menu, tr.T("mode.corner"), (int)Cmd.ModeCorner);
            _menu.SetItemAsRadioCheckable(stand, true);
            _menu.SetItemAsRadioCheckable(row, true);
            _menu.SetItemAsRadioCheckable(corner, true);
            _menu.SetItemChecked(stand, oc.Mode == Mode.Stand);
            _menu.SetItemChecked(row, oc.Mode == Mode.Row);
            _menu.SetItemChecked(corner, oc.Mode == Mode.Corner);
            _menu.AddSeparator();
            Add(_menu, tr.T("menu.dressUp"), (int)Cmd.DressUp);
            Add(_menu, tr.T("menu.bigger"), (int)Cmd.Bigger);
            Add(_menu, tr.T("menu.smaller"), (int)Cmd.Smaller);
            int screens = DisplayServer.GetScreenCount();
            if (screens > 1)
            {
                for (int i = 0; i < screens; i++)
                {
                    int idx = Add(_menu, tr.T("menu.moveToScreen", ("n", i + 1)), (int)Cmd.MoveScreen + i);
                    _menu.SetItemChecked(idx, ScreenOf(oc) == i);
                }
            }
            _menu.AddSeparator();
            Add(_menu, tr.T("menu.hide"), (int)Cmd.Hide);
        }
        _menu.AddSeparator();
        Add(_menu, tr.T("menu.settings"), (int)Cmd.Settings);
        Add(_menu, tr.T("menu.quit"), (int)Cmd.Quit);

        // Native popups are placed in screen coordinates (device pixels); embedded ones relative to the window.
        Vector2I at = (Vector2I)pos;
        if (!Host.GuiEmbedSubwindows) at = (Vector2I)(pos * Ui.Scale(ScreenIndex)) + DisplayServer.WindowGetPosition(_winId);
        _menu.Position = at;
        _menu.Popup();
        GetViewport().SetInputAsHandled();
    }

    private static int Add(PopupMenu menu, string label, int id)
    {
        menu.AddItem(label, id);
        return menu.ItemCount - 1;
    }

    /// <summary>Screen 0 means "the primary display", whatever its real index is.</summary>
    public static int ScreenOf(Oc oc) =>
        oc.Screen <= 0 ? DisplayServer.GetPrimaryScreen() : Math.Clamp(oc.Screen, 0, Math.Max(0, DisplayServer.GetScreenCount() - 1));

    private PopupMenu CreateMenu()
    {
        var menu = new PopupMenu { Theme = Ui.Theme };
        Ui.ScaleContent(menu, ScreenIndex);
        menu.IdPressed += OnMenuCommand;
        AddChild(menu);
        return menu;
    }

    private void OnMenuCommand(long id)
    {
        var app = GameApp.Instance;
        var state = app.State;
        var v = _views.Values.FirstOrDefault(x => x.Oc != null && x.Bounds.HasPoint(_mouse)) ?? _views.Values.FirstOrDefault(x => x.Oc != null);
        if (id >= (long)Cmd.MoveScreen)
        {
            if (v?.Oc == null) return;
            int screen = (int)id - (int)Cmd.MoveScreen;
            state.SetScreen(v.Oc.Id, screen == DisplayServer.GetPrimaryScreen() ? 0 : screen);
            return;
        }
        switch ((Cmd)id)
        {
            case Cmd.OpenStudio: app.OpenStudio(); break;
            case Cmd.Settings: app.OpenStudio("settings"); break;
            case Cmd.Quit: app.RequestQuit(); break;
            default:
                if (v?.Oc is not { } oc) return;
                switch ((Cmd)id)
                {
                    case Cmd.Pet: Pat(v, oc); break;
                    case Cmd.Feed: Feed(v, oc); break;
                    case Cmd.ModeStand: state.SetMode(oc.Id, Mode.Stand); break;
                    case Cmd.ModeRow: state.SetMode(oc.Id, Mode.Row); break;
                    case Cmd.ModeCorner: state.SetMode(oc.Id, Mode.Corner); v.PeekTarget = 1; v.NextPeekAt = _time + 20; break;
                    case Cmd.DressUp: app.OpenStudio("dressup", oc.Id); break;
                    case Cmd.Bigger: state.SetSize(oc.Id, oc.Size + 0.1f); break;
                    case Cmd.Smaller: state.SetSize(oc.Id, oc.Size - 0.1f); break;
                    case Cmd.Hide: state.SetActive(oc.Id, false); break;
                }
                break;
        }
    }

    private void Feed(PetView v, Oc oc)
    {
        try
        {
            GameApp.Instance.State.Feed(oc.Id);
            v.PlayAct(Act.Jump);
            v.Express(Emotion.Happy, 2.0);
            v.ShowEmote("heart", 1.6);
            GameApp.Instance.State.Line(oc, "feed");
            GameApp.Instance.Sfx.Play(Sfx.Kind.Treat);
        }
        catch (GameRuleException) { /* out of treats: the menu item is disabled anyway */ }
    }

    // ---- inspiration dialog ------------------------------------------------------------------

    private void OpenDialog(PetView v)
    {
        var st = GameApp.Instance.State;
        if (v.Oc == null || st.PendingDef(v.Oc.Id) is not { } def) return;
        var tr = st.I18n;
        var options = Enumerable.Range(0, def.Options.Count).Select(i => tr.T($"insp.{def.Id}.o{i}")).ToList();
        _dialog.Open(v, v.Oc.Name, tr.Fill(def.TextKey, v.Oc, st.MoodOf(v.Oc)), options);
        v.Paused = true;
        v.HideBubble();
    }

    private void OnDialogChosen(int index)
    {
        if (_dialog.Target?.Oc is not { } oc) { _dialog.Close(); return; }
        var v = _dialog.Target;
        GameApp.Instance.State.ResolveInspiration(oc.Id, index);
        v.Bounce();
        _dialog.Close();
        GameApp.Instance.Sfx.Play(Sfx.Kind.Idea);
    }

    private void CloseDialog()
    {
        if (_dialog.Target?.Oc is { } oc) GameApp.Instance.State.DismissInspiration(oc.Id);
        _dialog.Close();
    }

    // ---- game events → effects ----------------------------------------------------------------

    /// <summary>Rewards rise beside the buddy at chest height, so they never run into the speech bubble above its head.</summary>
    private void Float(PetView v, string text, Color color, int size = 16)
    {
        float x = Math.Clamp(v.Pos.X + v.Facing * 46f * v.Size + (float)((_rng.NextDouble() - 0.5) * 16), 30, Math.Max(30, v.ViewWidth - 30));
        FloatingText.Spawn(_uiRoot, text, new Vector2(x, v.Pos.Y + (v.Rig.HeadTop + 44) * v.Size), color, Ui.Font, size);
    }

    private PetView? AnyHome(params Mode[] modes)
    {
        var v = _views.Values.FirstOrDefault(x => x.Oc != null && (modes.Length == 0 || modes.Contains(x.Oc.Mode)));
        return v;
    }

    private void OnGameEvents(IReadOnlyList<GameEvent> events)
    {
        var st = GameApp.Instance.State;
        foreach (var e in events)
        {
            PetView? v = e.OcId != null && _views.TryGetValue(e.OcId, out var pv) ? pv : null;
            switch (e.Kind)
            {
                case EventKind.Line when e.Text != null:
                    if (e.Text == "insp.pending") break;
                    if (v?.Oc != null) v.Say(st.TextFor(v.Oc, e.Text), e.Text.StartsWith("insp.") ? 7 : 4.5);
                    break;
                case EventKind.Coins:
                    if (e.Text == "typing" && v != null) Float(v, "+" + e.Amount, Ui.Gold);
                    else if (e.Text == "focus") { _idleCoins += e.Amount; }
                    else if (e.Text == "offline")
                    {
                        if (AnyHome(Mode.Stand, Mode.Row, Mode.Corner) is { } home)
                            home.Say(st.I18n.T("line.offline", ("n", e.Amount)), 7);
                    }
                    else _idleCoins += e.Amount;
                    GameApp.Instance.Sfx.Play(Sfx.Kind.Coin);
                    break;
                case EventKind.Exp when v != null && e.Amount >= 3:
                    Float(v, "+" + e.Amount + " exp", Ui.Success, 13);
                    break;
                case EventKind.LevelUp when v != null:
                    Float(v, st.I18n.T("toast.levelUp", ("n", e.Amount)), Ui.Primary, 20);
                    v.PlayAct(Act.Jump);
                    v.Express(Emotion.Starstruck, 2.4);
                    v.ShowEmote("star", 2);
                    GameApp.Instance.Sfx.Play(Sfx.Kind.LevelUp);
                    break;
                case EventKind.Gems:
                    GameApp.Instance.Sfx.Play(Sfx.Kind.Gem);
                    break;
                case EventKind.Treats when v != null:
                    Float(v, (e.Amount >= 0 ? "+" : "") + e.Amount + " " + st.I18n.T("currency.treats"), Ui.Accent);
                    break;
                case EventKind.FocusDone:
                    foreach (var row in _views.Values.Where(x => x.Oc?.Mode == Mode.Row))
                    {
                        row.PlayAct(Act.Jump);
                        row.Express(Emotion.Happy, 2.5);
                    }
                    GameApp.Instance.Sfx.Play(Sfx.Kind.LevelUp);
                    break;
            }
        }
    }

    private void DripIdleCoins()
    {
        if (_idleCoins > 0 && _time - _idleShownAt > 12)
        {
            if (AnyHome() is { } v) Float(v, "+" + _idleCoins, Ui.Gold, 14);
            _idleCoins = 0;
            _idleShownAt = _time;
        }
        else if (_idleCoins == 0) _idleShownAt = _time;
    }

    private void UpdateSign()
    {
        var row = _views.Values.Where(x => x.Oc?.Mode == Mode.Row).ToList();
        var settings = GameApp.Instance.State.Data.Settings;
        if (row.Count == 0 || !settings.ShowKeystrokeCounter)
        {
            _sign.Visible = false;
            return;
        }
        var stats = GameApp.Instance.State.Data.Stats;
        _sign.Visible = true;
        _sign.SetValues(stats.KeystrokesToday, 1f - GameApp.Instance.State.KeystrokeProgressToNextExp / (float)Balance.KeystrokesPerExpTick,
            GameApp.Instance.State.I18n.T("sign.today"));
        _sign.Place(_rowLeft, _rowTop, ViewSize);
    }

    /// <summary>Scripted moment used by automated screenshots: a pat, a line, a dance and a reward.</summary>
    public void RunDemo()
    {
        var st = GameApp.Instance.State;
        var v = _views.Values.FirstOrDefault(x => x.Oc != null);
        if (v?.Oc is not { } oc) return;
        Pat(v, oc);
        v.Say(st.I18n.Pick(new Rng(7), oc, "line.idle", st.MoodOf(oc), false) ?? "", 8);
        v.PlayAct(Act.Dance);
        v.ShowEmote("heart", 3);
        Float(v, "+3", Ui.Gold);
        Float(v, st.I18n.T("toast.levelUp", ("n", oc.Level + 1)), Ui.Primary, 20);
    }

    // ---- toast ---------------------------------------------------------------------------------

    /// <summary>Short message pinned above the taskbar: focus timer started, milestone reached...</summary>
    public void ShowToast(string text)
    {
        if (_toast == null)
        {
            _toast = new PanelContainer { TopLevel = true, ZIndex = 100, MouseFilter = Control.MouseFilterEnum.Ignore, Theme = Ui.Theme };
            _toast.AddThemeStyleboxOverride("panel", Ui.Card(dark: true, radius: 12));
            var label = new Label { MouseFilter = Control.MouseFilterEnum.Ignore };
            label.AddThemeFontSizeOverride("font_size", 15);
            label.AddThemeColorOverride("font_color", Colors.White);
            _toast.AddChild(label);
            _uiRoot.AddChild(_toast);
        }
        ((Label)_toast.GetChild(0)).Text = text;
        _toast.ResetSize();
        _toast.Visible = true;
        _toast.Modulate = Colors.White;
        _toastUntil = _time + 4.5;
    }

    private void UpdateToast()
    {
        if (_toast == null || !_toast.Visible) return;
        if (_time >= _toastUntil)
        {
            _toast.Visible = false;
            return;
        }
        float left = (float)(_toastUntil - _time);
        _toast.Modulate = new Color(1, 1, 1, left < 0.6f ? left / 0.6f : 1);
        _toast.Position = new Vector2((ViewSize.X - _toast.Size.X) / 2, ViewSize.Y - _toast.Size.Y - 84 - ToastLift);
    }

    // ---- keystrokes --------------------------------------------------------------------------

    /// <summary>A key was pressed somewhere on the system; characters in row mode drum along.</summary>
    public void OnKeystroke(bool left)
    {
        foreach (var v in _views.Values.Where(x => x.Oc?.Mode == Mode.Row && x.Oc.Active))
        {
            v.Strike(left);
            v.KeyCount++;
            if (v.KeyCount >= 150)
            {
                v.KeyCount = 0;
                if (PickEmotion(v.Oc!, Mood.Focus) is { } e) v.Express(e, 1.4);
            }
        }
    }

    // ---- window plumbing ---------------------------------------------------------------------

    private bool InteractiveAt(Vector2 p)
    {
        // An open context menu reaches well beyond the buddy it belongs to, so the whole layer takes
        // clicks until the menu closes; otherwise entries past the buddy's outline would fall through.
        if (_press != null || _dialog.IsOpen || _menu?.Visible == true) return true;
        if (_welcome.IsOpen && _welcome.GetGlobalRect().HasPoint(p)) return true;
        return _views.Values.Any(v => v.Peek > 0.2 && v.HitTest(p));
    }

    private void UpdatePassthrough()
    {
        bool interactive = _dialog.IsOpen ? true : InteractiveAt(_mouse);
        if (interactive == !_clickThrough) return;
        _clickThrough = !interactive;
        WindowChrome.SetClickThrough(_hwnd, _clickThrough);
    }

    private bool _taskbarShown;

    public void ApplySettings()
    {
        var settings = GameApp.Instance.State.Data.Settings;
        WindowChrome.SetTopmost(_hwnd, settings.AlwaysOnTop);
        if (_taskbarShown != settings.ShowInTaskbar)
        {
            _taskbarShown = settings.ShowInTaskbar;
            WindowChrome.SetTaskbarButton(_hwnd, _taskbarShown);
        }
        var fade = new Color(1, 1, 1, GameApp.Instance.State.Data.Settings.Opacity);
        Modulate = fade;
        _uiRoot.Modulate = fade;
    }

    public override void _Draw()
    {
        // Soft contact shadows keep the characters grounded on any wallpaper.
        foreach (var v in _views.Values)
        {
            if (v.Peek < 0.2) continue;
            float w = v.Oc?.Mode == Mode.Row ? 92f : 58f;
            DrawSetTransform(v.Pos + new Vector2(0, -1), 0, new Vector2(1, 0.26f));
            DrawCircle(Vector2.Zero, w * v.Size, new Color(0.2f, 0.1f, 0.4f, 0.16f));
        }
        DrawSetTransform(Vector2.Zero, 0, Vector2.One);
    }
}
