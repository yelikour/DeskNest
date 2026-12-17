using DeskNest.App;
using DeskNest.Core;
using DeskNest.Platform;
using Godot;

namespace DeskNest.Studio;

/// <summary>"Settings" tab: desktop behaviour, sound, appearance, save data, language and the about card.</summary>
public sealed partial class SettingsView : TabView
{
    public override string Id => "settings";

    private Button? _reset;
    private bool _resetArmed;
    private double _resetArmUntil;

    public override void Build()
    {
        Clear();
        _reset = null;
        var s = State.Data.Settings;

        var root = Row(18);
        AddChild(root);

        var left = Col(14);
        left.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        root.AddChild(left);
        left.AddChild(BuildDesktopCard(s));
        left.AddChild(BuildSoundCard(s));
        left.AddChild(BuildProgressCard());

        var right = Col(14);
        right.CustomMinimumSize = new Vector2(380, 0);
        root.AddChild(right);
        right.AddChild(BuildAppearanceCard(s));
        right.AddChild(BuildLanguageCard(s));
        right.AddChild(BuildAboutCard());
    }

    // ---- desktop ------------------------------------------------------------------------

    private Control BuildDesktopCard(Settings s)
    {
        var col = Col(10);
        col.AddChild(Ui.Heading(T("setting.desktop"), 16));

        col.AddChild(Toggle(T("setting.alwaysOnTop"), s.AlwaysOnTop, App.SetAlwaysOnTop));

        col.AddChild(L(T("setting.displays"), 13, Ui.InkMuted));
        col.AddChild(Choice([
            (T("setting.displayPrimary"), "primary"),
            (T("setting.displayAll"), "all"),
        ], s.Displays, v => State.UpdateSettings(x => x.Displays = v)));

        col.AddChild(Toggle(T("setting.keystrokeSync"), s.KeystrokeSync, App.SetKeystrokeSync));
        col.AddChild(Hint(T("setting.privacyNote")));
        col.AddChild(Toggle(T("setting.keystrokeCounter"), s.ShowKeystrokeCounter, v => State.UpdateSettings(x => x.ShowKeystrokeCounter = v)));
        col.AddChild(Toggle(T("setting.confirmQuit"), s.ConfirmQuit, v => State.UpdateSettings(x => x.ConfirmQuit = v)));
        col.AddChild(Toggle(T("setting.showInTaskbar"), s.ShowInTaskbar, App.SetShowInTaskbar));

        var auto = Toggle(T("setting.launchAtLogin"), AutoStart.IsEnabled, App.SetLaunchAtLogin);
        if (!AutoStart.IsSupported)
        {
            auto.Disabled = true;
            col.AddChild(Hint(T("setting.autostartUnsupported")));
        }
        col.AddChild(auto);
        return Card(col);
    }

    private Control BuildSoundCard(Settings s)
    {
        var col = Col(10);
        col.AddChild(Ui.Heading(T("setting.sound"), 16));
        col.AddChild(Toggle(T("setting.mute"), s.Mute, App.SetMute));
        col.AddChild(Toggle(T("setting.music"), s.Music, App.SetMusic));
        return Card(col);
    }

    private Control BuildProgressCard()
    {
        var s = State.Data.Settings;
        var col = Col(10);
        col.AddChild(Ui.Heading(T("setting.progress"), 16));

        col.AddChild(L(T("setting.offlineCap"), 13, Ui.InkMuted));
        var hours = new[] { 2, 4, 8, 12, 24 }.Select(h => (T("setting.hours", ("n", h)), h)).ToList();
        col.AddChild(Choice(hours, s.OfflineCapHours, v => State.UpdateSettings(x => x.OfflineCapHours = v)));

        var files = Row(8);
        files.AddChild(Btn(T("setting.openSaveFolder"), App.OpenSaveFolder));
        files.AddChild(Btn(T("setting.exportSave"), ExportSave));
        col.AddChild(files);

        // The page can be rebuilt while the button is armed, so the warning is drawn from state, not from memory of a click.
        bool armed = _resetArmed && State.Clock.NowMs <= _resetArmUntil;
        _reset = Btn(T(armed ? "setting.resetConfirm" : "setting.reset"), PressReset);
        _reset.AddThemeColorOverride("font_color", Ui.Danger);
        col.AddChild(_reset);
        return Card(col);
    }

    /// <summary>Destructive, so it takes a second click within four seconds.</summary>
    private void PressReset()
    {
        if (!_resetArmed || State.Clock.NowMs > _resetArmUntil)
        {
            _resetArmed = true;
            _resetArmUntil = State.Clock.NowMs + 4000;
            if (_reset != null) _reset.Text = T("setting.resetConfirm");
            return;
        }
        App.ResetProgress();
    }

    private void ExportSave()
    {
        var dlg = new FileDialog
        {
            FileMode = FileDialog.FileModeEnum.SaveFile,
            Access = FileDialog.AccessEnum.Filesystem,
            Filters = ["*.json ; DeskNest save"],
            UseNativeDialog = true,
            Title = T("setting.exportSave"),
            CurrentFile = "desknest-save.json",
        };
        App.Studio.AddChild(dlg);
        dlg.FileSelected += path =>
        {
            try
            {
                App.ExportSave(path);
                App.Toast(T("setting.exportDone"));
            }
            catch (Exception)
            {
                App.Toast(T("setting.exportFailed"));
            }
            dlg.QueueFree();
        };
        dlg.Canceled += dlg.QueueFree;
        dlg.PopupCentered(new Vector2I(700, 450));
    }

    // ---- appearance ---------------------------------------------------------------------

    private Control BuildAppearanceCard(Settings s)
    {
        var col = Col(10);
        col.AddChild(Ui.Heading(T("setting.appearance"), 16));

        col.AddChild(L(T("setting.fontSize"), 13, Ui.InkMuted));
        col.AddChild(Choice([
            (T("setting.fontSmall"), 0),
            (T("setting.fontMedium"), 1),
            (T("setting.fontLarge"), 2),
        ], s.FontSize, v => SetAndApply(x => x.FontSize = v)));

        col.AddChild(L(T("setting.maxFps"), 13, Ui.InkMuted));
        col.AddChild(Choice([
            ("30", 30), ("60", 60), ("120", 120), (T("setting.unlimited"), 0),
        ], s.MaxFps, v => SetAndApply(x => x.MaxFps = v)));

        col.AddChild(Toggle(T("setting.reduceMotion"), s.ReduceMotion, v => SetAndApply(x => x.ReduceMotion = v)));

        var opacityRow = Row(10);
        var caption = L($"{T("setting.opacity")}  {MathF.Round(s.Opacity * 100)}%", 13, Ui.InkMuted);
        caption.CustomMinimumSize = new Vector2(190, 0);
        caption.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        var slider = new HSlider { MinValue = 0.3, MaxValue = 1, Step = 0.05, Value = s.Opacity, CustomMinimumSize = new Vector2(0, 22), FocusMode = FocusModeEnum.None };
        slider.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        slider.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        slider.ValueChanged += v =>
        {
            caption.Text = $"{T("setting.opacity")}  {MathF.Round((float)v * 100)}%";
            State.UpdateSettings(x => x.Opacity = (float)v);
            App.ApplyOverlaySettings();
        };
        opacityRow.AddChild(caption);
        opacityRow.AddChild(slider);
        col.AddChild(opacityRow);
        return Card(col);
    }

    /// <summary>Write a setting and push it to whatever renders it right away.</summary>
    private void SetAndApply(Action<Settings> change)
    {
        State.UpdateSettings(change);
        App.ApplyDisplaySettings();
    }

    private Control BuildLanguageCard(Settings s)
    {
        var col = Col(10);
        col.AddChild(Ui.Heading(T("setting.language"), 16));
        Locale[] locales = [Locale.ZhCN, Locale.ZhTW, Locale.En, Locale.Ja, Locale.Ko];
        var options = new List<(string, Locale)>();
        foreach (var locale in locales) options.Add((NativeName(locale), locale));
        col.AddChild(Choice(options, s.Locale, App.SetLocale));
        return Card(col);
    }

    /// <summary>Each language is named in itself, so it is findable whatever the current UI language.</summary>
    private static string NativeName(Locale locale) => locale switch
    {
        Locale.ZhCN => "简体中文",
        Locale.ZhTW => "繁體中文",
        Locale.En => "English",
        Locale.Ja => "日本語",
        Locale.Ko => "한국어",
        _ => locale.ToString(),
    };

    // ---- about --------------------------------------------------------------------------

    private Control BuildAboutCard()
    {
        var col = Col(6);
        col.AddChild(Ui.Heading(T("setting.aboutVersion", ("v", App.Version)), 16));
        if (GameApp.IsDemo)
            col.AddChild(Hint(T("demo.about", ("ocs", Balance.DemoMaxOcs), ("level", Balance.DemoMaxLevel)), 13));
        col.AddChild(Hint(T("setting.aboutNotAffiliated"), 13));
        col.AddChild(L(T("setting.aboutCode"), 13, Ui.InkMuted));
        col.AddChild(L(T("setting.aboutArt"), 13, Ui.InkMuted));

        var packs = State.Catalog.Packs;
        if (packs.Count > 0)
        {
            col.AddChild(VSpace(6));
            col.AddChild(L(T("setting.packs"), 13, Ui.InkMuted));
            foreach (var pack in packs)
            {
                string who = string.IsNullOrEmpty(pack.Author) ? "" : " · " + pack.Author;
                col.AddChild(L($"• {pack.Name} {pack.Version}{who} · {pack.License}", 13));
            }
        }
        col.AddChild(VSpace(6));
        col.AddChild(L(T("setting.aboutThanks"), 13, Ui.InkStrong));
        return Card(col);
    }

    // ---- small builders ----------------------------------------------------------------

    /// <summary>An on/off switch with its label on the left.</summary>
    private static CheckButton Toggle(string label, bool value, Action<bool> changed)
    {
        var b = new CheckButton { Text = label, ButtonPressed = value, FocusMode = FocusModeEnum.None };
        b.Toggled += on => changed(on);
        return b;
    }

    /// <summary>A row of mutually exclusive chips.</summary>
    private static HFlowContainer Choice<T>(List<(string Label, T Value)> options, T current, Action<T> pick)
    {
        var flow = new HFlowContainer();
        flow.AddThemeConstantOverride("h_separation", 6);
        flow.AddThemeConstantOverride("v_separation", 6);
        foreach (var (label, value) in options)
        {
            bool on = EqualityComparer<T>.Default.Equals(value, current);
            var b = new Button
            {
                Text = label,
                ToggleMode = true,
                ButtonPressed = on,
                FocusMode = FocusModeEnum.None,
            };
            b.AddThemeFontSizeOverride("font_size", 14);
            b.AddThemeStyleboxOverride("normal", Ui.Chip(Ui.PanelAlt));
            b.AddThemeStyleboxOverride("hover", Ui.Chip(new Color("#e6ddff")));
            b.AddThemeStyleboxOverride("pressed", Ui.Chip(Ui.Primary));
            b.AddThemeStyleboxOverride("hover_pressed", Ui.Chip(Ui.PrimaryHover));
            b.AddThemeColorOverride("font_pressed_color", Ui.OnPrimary);
            b.Pressed += () => pick(value);
            flow.AddChild(b);
        }
        return flow;
    }
}
