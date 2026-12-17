using DeskNest.App;
using DeskNest.Core;
using Godot;

namespace DeskNest.Overlay;

/// <summary>
/// The first-run card: how to pet a buddy, where the menu lives and what the studio is for.
/// It stays at the top of the desktop until the player dismisses it, or steps straight into the studio.
/// </summary>
public sealed partial class WelcomeCard : PanelContainer
{
    public event Action? Dismissed;
    public event Action? StudioRequested;

    private readonly Label _title;
    private readonly Label[] _lines = new Label[3];
    private readonly Button _studio;
    private readonly Button _gotIt;

    public bool IsOpen => Visible;

    public WelcomeCard()
    {
        Theme = Ui.Theme;
        TopLevel = true;
        ZIndex = 95;
        Visible = false;
        AddThemeStyleboxOverride("panel", Ui.Card());

        var box = new VBoxContainer { CustomMinimumSize = new Vector2(430, 0) };
        box.AddThemeConstantOverride("separation", 7);
        _title = Ui.Heading("", 19);
        box.AddChild(_title);
        for (int i = 0; i < _lines.Length; i++)
        {
            var line = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, SizeFlagsHorizontal = SizeFlags.ExpandFill };
            line.AddThemeColorOverride("font_color", Ui.Ink);
            _lines[i] = line;
            box.AddChild(line);
        }

        var buttons = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.End };
        buttons.AddThemeConstantOverride("separation", 8);
        _studio = new Button();
        _studio.Pressed += () => StudioRequested?.Invoke();
        _gotIt = Ui.PrimaryButton("");
        _gotIt.Pressed += () => Dismissed?.Invoke();
        buttons.AddChild(_studio);
        buttons.AddChild(_gotIt);
        var spacer = new Control { SizeFlagsVertical = SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(0, 6) };
        box.AddChild(spacer);
        box.AddChild(buttons);

        var margin = new MarginContainer();
        margin.AddThemeConstantOverride("margin_left", 22);
        margin.AddThemeConstantOverride("margin_right", 22);
        margin.AddThemeConstantOverride("margin_top", 18);
        margin.AddThemeConstantOverride("margin_bottom", 18);
        margin.AddChild(box);
        AddChild(margin);
    }

    /// <summary>Fill the card in the current language and show it above the desktop.</summary>
    public void ShowCard(I18n tr)
    {
        _title.Text = tr.T("welcome.title");
        for (int i = 0; i < _lines.Length; i++) _lines[i].Text = tr.T($"welcome.l{i + 1}");
        _studio.Text = tr.T("studio.open");
        _gotIt.Text = tr.T("welcome.gotIt");
        ResetSize();
        _fitFrames = 6;
        Visible = true;
    }

    /// <summary>Top-centre of the display, clear of the taskbar where the buddies walk.</summary>
    public void Place(Vector2 viewSize)
    {
        // Wrapping labels only learn their height once they have their width, so re-fit for a few frames.
        if (_fitFrames-- > 0) ResetSize();
        Position = new Vector2(Mathf.Round((viewSize.X - Size.X) / 2), 44);
    }

    private int _fitFrames;
}
