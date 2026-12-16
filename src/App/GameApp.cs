using System.Collections.Concurrent;
using System.Text.Json;
using DeskNest.App;
using DeskNest.Art;
using DeskNest.Core;
using DeskNest.Overlay;
using DeskNest.Platform;
using DeskNest.Studio;
using Godot;

namespace DeskNest;

/// <summary>
/// Root node (main scene). Owns game state, persistence, the overlay windows, the studio,
/// and the platform services (tray, keyboard hook, auto start).
/// </summary>
public sealed partial class GameApp : Node
{
    public static GameApp Instance { get; private set; } = null!;

    public GameState State { get; private set; } = null!;
    public PackLoader Art { get; } = new();
    public Sfx Sfx { get; private set; } = null!;
    public StudioWindow Studio { get; private set; } = null!;
    public IReadOnlyList<PetOverlay> Overlays => _overlays;
    public IReadOnlyList<string> Warnings => _warnings;
    public string Version => ProjectSettings.GetSetting("application/config/version", "0.0.0").AsString();

    private readonly List<PetOverlay> _overlays = [];
    private readonly List<string> _warnings = [];
    private readonly ConcurrentQueue<bool> _keys = new();
    private KeyboardHook? _hook;
    private TrayIcon? _tray;
    private double _saveCooldown;
    private double _time;
    private double _refitAt;
    private double _lightAt;
    private bool _dirty;
    private bool _quitting;
    private string _userDir = "";

    // Automation flags (tests and CI).
    private int _smokeFrame = -1;
    private int _shotFrame = -1;
    private string? _shotPath;
    private string _shotTarget = "overlay";

    private string? _startTab;
    private string? _startMode;
    private double _demoAt = -1;
    private int _debugLayout = -1;

    public string UserDir => _userDir;
    public string SavePath => System.IO.Path.Combine(_userDir, "save.json");

    public override void _Ready()
    {
        Instance = this;
        try
        {
            Start();
        }
        catch (Exception e)
        {
            Fail(e);
        }
    }

    /// <summary>
    /// Something is so wrong that the app cannot run (in practice: no art pack). Tell the player
    /// in plain words and exit, instead of limping on and throwing every frame.
    /// </summary>
    private void Fail(Exception e)
    {
        GD.PushError(e.ToString());
        SetProcess(false);
        if (_smokeFrame >= 0)
        {
            GD.Print("SMOKE FAILED: " + e.Message);
            GetTree().Quit(1);
            return;
        }
        const string message =
            "DeskNest 无法启动：找不到可用的素材包。\n请确认 DeskNest.exe 旁边有 packs\\default 文件夹（里面应有 pack.json）。\n\n" +
            "DeskNest could not start: no art pack was found.\nPlease keep the packs\\default folder (containing pack.json) next to DeskNest.exe.\n\n" +
            "Details / 详细信息: ";
        DisplayServer.DialogShow("DeskNest", message + e.Message, ["OK"], Callable.From<int, string>((_, _) => GetTree().Quit(1)));
    }

    private void Start()
    {
        // Tests and screenshots point DESKNEST_USER_DIR at a scratch folder so they never touch a real save.
        _userDir = System.Environment.GetEnvironmentVariable("DESKNEST_USER_DIR") is { Length: > 0 } scratch
            ? scratch
            : ProjectSettings.GlobalizePath("user://");
        System.IO.Directory.CreateDirectory(_userDir);
        DirAccess.MakeDirRecursiveAbsolute(ProjectSettings.GlobalizePath("user://packs"));
        // Player-uploaded pieces live in the user folder and are indexed as if they were a pack named "custom".
        CustomPieces.Dir = System.IO.Path.Combine(_userDir, "custom-parts");
        DirAccess.MakeDirRecursiveAbsolute(CustomPieces.Dir);
        Art.RegisterPackDir("custom", CustomPieces.Dir);
        ParseArgs();

        // 1. Art, then the save (or a fresh one), then everything that depends on both.
        var (packs, packWarnings) = Art.LoadAll();
        _warnings.AddRange(packWarnings);
        var clock = new SystemClock();
        SaveData? save = null;
        try
        {
            save = LoadSave();
        }
        catch (Exception e)
        {
            _warnings.Add($"Save could not be read ({e.Message}); starting a fresh one. The unreadable file was kept as save.broken.json.");
            BackupBrokenSave();
        }

        var i18n = LoadI18n(save?.Settings.Locale ?? DetectLocale());
        if (save == null) save = GameState.NewSave(new Catalog(packs), clock, n => i18n.T("oc.defaultName", ("n", n)));
        var catalog = new Catalog(packs, save.CustomParts);
        State = new GameState(save, catalog, i18n, clock, Rng.FromRandom(), LoadInspirations());
        State.Emitted += OnGameEvents;
        State.Changed += () => _dirty = true;
        State.ApplyOfflineGain();
        if (!State.Data.TutorialDone && State.Data.Ocs.FirstOrDefault() is { } first) FirstRunHintOcId = first.Id;
        if (_importPng != null) ImportPng(_importPng);

        // 2. Presentation.
        Sfx = new Sfx { Mute = State.Data.Settings.Mute };
        AddChild(Sfx);
        SetupWindows();
        Studio = new StudioWindow(this);

        // 3. Platform services.
        SetupTray();
        if (State.Data.Settings.KeystrokeSync) StartHook();
        Engine.MaxFps = State.Data.Settings.MaxFps;

        if (_startMode is "stand" or "row" or "corner" && State.Data.Ocs.FirstOrDefault() is { } firstOc) firstOc.Mode = _startMode switch
        {
            "row" => Mode.Row,
            "corner" => Mode.Corner,
            _ => Mode.Stand,
        };
        if (_startTab != null) OpenStudio(_startTab);

        GD.Print($"DeskNest {Version} ready. {packs.Count} pack(s), {State.Data.Ocs.Count} character(s), save: {SavePath}");
        foreach (var w in _warnings) GD.PushWarning(w);
    }

    /// <summary>Character that greets the player on the very first run.</summary>
    public string? FirstRunHintOcId { get; private set; }

    // ---- start-up pieces ------------------------------------------------------

    private void ParseArgs()
    {
        foreach (var a in OS.GetCmdlineArgs().Concat(OS.GetCmdlineUserArgs()))
        {
            if (a == "--smoke-test") _smokeFrame = 180;
            else if (a.StartsWith("--screenshot=", StringComparison.Ordinal))
            {
                var parts = a["--screenshot=".Length..].Split('|');
                _shotPath = parts[0];
                _shotFrame = parts.Length > 1 && int.TryParse(parts[1], out var f) ? f : 150;
                if (parts.Length > 2) _shotTarget = parts[2];
            }
            else if (a.StartsWith("--studio=", StringComparison.Ordinal)) _startTab = a["--studio=".Length..];
            else if (a.StartsWith("--mode=", StringComparison.Ordinal)) _startMode = a["--mode=".Length..];
            else if (a == "--debug-layout") _debugLayout = 150;
            else if (a.StartsWith("--demo=", StringComparison.Ordinal)) _demoAt = double.Parse(a["--demo=".Length..], System.Globalization.CultureInfo.InvariantCulture);
            else if (a.StartsWith("--import-png=", StringComparison.Ordinal)) _importPng = a["--import-png=".Length..];
        }
    }

    private string? _importPng;

    /// <summary>Automation hook: import one PNG as a custom piece, put it on the first buddy, then open the dress-up page.</summary>
    private void ImportPng(string path)
    {
        var result = CustomPieces.Import(path, Slot.Custom, State.Catalog, State.Data.CustomParts);
        if (result.Part is not { } part)
        {
            GD.PushWarning($"--import-png failed: {result.Error}");
            return;
        }
        State.AddCustomPart(part);
        State.RefreshCatalog();
        if (State.Data.Ocs.FirstOrDefault() is { } oc) State.Equip(oc.Id, part.Id);
        _startTab = "dressup";
        GD.Print($"imported custom piece {part.Id} -> {part.File}");
    }

    private static Locale DetectLocale()
    {
        string locale = OS.GetLocale(); // e.g. zh_CN, zh_TW, ja_JP, en_US
        return I18n.FromCode(locale);
    }

    private SaveData? LoadSave()
    {
        if (!FileAccess.FileExists(SavePath)) return null;
        return SaveIO.ReadFile(SavePath);
    }

    private void BackupBrokenSave()
    {
        try
        {
            if (FileAccess.FileExists(SavePath))
                System.IO.File.Copy(SavePath, System.IO.Path.Combine(_userDir, "save.broken.json"), overwrite: true);
        }
        catch { /* best effort */ }
    }

    /// <summary>Terms for one locale: the UI strings plus every pack's own part names.</summary>
    private Dictionary<string, string> LoadTerms(Locale locale)
    {
        var terms = new Dictionary<string, string>(StringComparer.Ordinal);
        string path = $"res://i18n/{I18n.LocaleCode(locale)}.json";
        if (FileAccess.FileExists(path))
        {
            using var f = FileAccess.Open(path, FileAccess.ModeFlags.Read);
            foreach (var (k, v) in JsonSerializer.Deserialize<Dictionary<string, string>>(f.GetAsText()) ?? [])
                if (!string.IsNullOrEmpty(v)) terms[k] = v;
        }
        string code = I18n.LocaleCode(locale);
        void Merge(string key, Dictionary<string, string>? byLocale)
        {
            if (byLocale == null || terms.ContainsKey(key)) return;
            if (byLocale.TryGetValue(code, out var text) || byLocale.TryGetValue("en", out text)) terms[key] = text;
        }
        // Optional fragments, e.g. i18n/pages/*.json, let a feature carry its own strings.
        const string pages = "res://i18n/pages";
        if (DirAccess.DirExistsAbsolute(pages))
        {
            using var d = DirAccess.Open(pages);
            if (d != null)
            {
                foreach (var file in d.GetFiles().Where(f => f.EndsWith(".json")).Order(StringComparer.Ordinal))
                {
                    try
                    {
                        using var f = FileAccess.Open(pages.PathJoin(file), FileAccess.ModeFlags.Read);
                        var table = JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(f.GetAsText());
                        if (table != null) foreach (var (key, byLocale) in table) Merge(key, byLocale);
                    }
                    catch (Exception e)
                    {
                        _warnings.Add($"{file} could not be read: {e.Message}");
                    }
                }
            }
        }
        foreach (var dir in Art.FindPackDirs())
        {
            var namesPath = dir.PathJoin("names.json");
            if (!FileAccess.FileExists(namesPath)) continue;
            try
            {
                using var f = FileAccess.Open(namesPath, FileAccess.ModeFlags.Read);
                var table = JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(f.GetAsText());
                if (table == null) continue;
                if (table != null) foreach (var (key, byLocale) in table) Merge(key, byLocale);
            }
            catch (Exception e)
            {
                _warnings.Add($"names.json in {dir} could not be read: {e.Message}");
            }
        }
        return terms;
    }

    private I18n LoadI18n(Locale locale)
    {
        var en = LoadTerms(Locale.En);
        var own = locale == Locale.En ? new Dictionary<string, string>() : LoadTerms(locale);
        return new I18n(locale, own, en);
    }

    /// <summary>Switch UI language at runtime.</summary>
    public void SetLocale(Locale locale)
    {
        State.UpdateSettings(s => s.Locale = locale);
        State.SetI18n(LoadI18n(locale));
        Studio?.RebuildAll();
        RefreshTray();
    }

    private List<InspirationDef> LoadInspirations()
    {
        const string path = "res://data/inspirations.json";
        if (!FileAccess.FileExists(path)) return [];
        try
        {
            using var f = FileAccess.Open(path, FileAccess.ModeFlags.Read);
            var options = new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                PropertyNameCaseInsensitive = true,
                Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
            };
            return JsonSerializer.Deserialize<List<InspirationDef>>(f.GetAsText(), options) ?? [];
        }
        catch (Exception e)
        {
            _warnings.Add($"inspirations.json could not be read: {e.Message}");
            return [];
        }
    }

    // ---- windows -----------------------------------------------------------------

    private static void FitToWorkArea(Window w, int screen)
    {
        var area = DisplayServer.ScreenGetUsableRect(screen);
        w.Position = area.Position;
        w.Size = area.Size;
    }

    private void SetupWindows()
    {
        int primary = DisplayServer.GetPrimaryScreen();
        var root = GetTree().Root;
        root.Borderless = true;
        root.TransparentBg = true;
        root.AlwaysOnTop = State.Data.Settings.AlwaysOnTop;
        root.Unresizable = true;
        root.Unfocusable = true;
        root.Title = "DeskNest";
        FitToWorkArea(root, primary);
        AddOverlay(root, primary);

        if (State.Data.Settings.Displays == "all")
        {
            for (int i = 0; i < DisplayServer.GetScreenCount(); i++)
            {
                if (i == primary) continue;
                var w = new Window { Borderless = true, TransparentBg = true, Unresizable = true, Unfocusable = true, AlwaysOnTop = State.Data.Settings.AlwaysOnTop, Title = "DeskNest" };
                AddChild(w);
                FitToWorkArea(w, i);
                AddOverlay(w, i);
            }
        }
    }

    private void AddOverlay(Window host, int screen)
    {
        var overlay = new PetOverlay(host, screen);
        AddChild(overlay);
        _overlays.Add(overlay);
    }

    /// <summary>Re-apply the display choice, always-on-top and opacity after a settings change.</summary>
    public void ReconfigureWindows()
    {
        int primary = DisplayServer.GetPrimaryScreen();
        bool all = State.Data.Settings.Displays == "all";
        var root = GetTree().Root;
        root.AlwaysOnTop = State.Data.Settings.AlwaysOnTop;
        FitToWorkArea(root, primary);

        foreach (var overlay in _overlays.ToList())
        {
            if (overlay.Host == root) continue;
            if (all && overlay.ScreenIndex < DisplayServer.GetScreenCount()) continue;
            _overlays.Remove(overlay);
            overlay.QueueFree();
        }
        if (all)
        {
            for (int i = 0; i < DisplayServer.GetScreenCount(); i++)
            {
                if (i == primary || _overlays.Any(o => o.ScreenIndex == i)) continue;
                var w = new Window { Borderless = true, TransparentBg = true, Unresizable = true, Unfocusable = true, AlwaysOnTop = State.Data.Settings.AlwaysOnTop, Title = "DeskNest" };
                AddChild(w);
                FitToWorkArea(w, i);
                AddOverlay(w, i);
            }
        }
        foreach (var overlay in _overlays) overlay.ApplySettings();
    }

    private void RefitWindows()
    {
        foreach (var overlay in _overlays) FitToWorkArea(overlay.Host, overlay.ScreenIndex);
    }

    // ---- tray, hook, auto start --------------------------------------------------

    private byte[] TrayIconPng()
    {
        int size = OperatingSystem.IsWindows() ? Win32.GetSystemMetrics(49) : 16; // SM_CXSMICON
        var img = new Image();
        using (var f = FileAccess.Open("res://assets/icons/icon.svg", FileAccess.ModeFlags.Read))
        {
            if (f == null || img.LoadSvgFromBuffer(f.GetBuffer(checked((long)f.GetLength())), Math.Max(16, size) / 128f) != Error.Ok)
                img = Image.CreateEmpty(16, 16, false, Image.Format.Rgba8);
        }
        return img.SavePngToBuffer();
    }

    private void SetupTray()
    {
        if (!OperatingSystem.IsWindows()) return;
        _tray = new TrayIcon();
        _tray.Start(TrayIconPng());
        RefreshTray();
    }

    private void RefreshTray()
    {
        if (_tray == null) return;
        var tr = State.I18n;
        var s = State.Data.Settings;
        _tray.SetTooltip(tr.T("app.name"));
        _tray.SetMenu(
        [
            new TrayItem("open", tr.T("studio.open")),
            new TrayItem("modes", tr.T("tray.modes"), Enabled: false),
            new TrayItem("mode:stand", tr.T("mode.stand"), Checked: State.Data.Ocs.Any(o => o.Active && o.Mode == Mode.Stand)),
            new TrayItem("mode:row", tr.T("mode.row"), Checked: State.Data.Ocs.Any(o => o.Active && o.Mode == Mode.Row)),
            new TrayItem("mode:corner", tr.T("mode.corner"), Checked: State.Data.Ocs.Any(o => o.Active && o.Mode == Mode.Corner)),
            new TrayItem("sep1", "", SeparatorBefore: true, Enabled: false),
            new TrayItem("focus:25", tr.T("tray.focus25")),
            new TrayItem("focus:50", tr.T("tray.focus50")),
            new TrayItem("focus:stop", tr.T("tray.focusStop"), Enabled: State.Data.Focus.Running),
            new TrayItem("sep2", "", SeparatorBefore: true, Enabled: false),
            new TrayItem("toggle:top", tr.T("setting.alwaysOnTop"), Checked: s.AlwaysOnTop),
            new TrayItem("toggle:sync", tr.T("setting.keystrokeSync"), Checked: s.KeystrokeSync),
            new TrayItem("toggle:mute", tr.T("setting.mute"), Checked: s.Mute),
            new TrayItem("sep3", "", SeparatorBefore: true, Enabled: false),
            new TrayItem("settings", tr.T("menu.settings")),
            new TrayItem("quit", tr.T("menu.quit")),
        ]);
    }

    private void OnTrayCommand(string cmd)
    {
        switch (cmd)
        {
            case TrayIcon.OpenCommand: OpenStudio(); break;
            case "settings": OpenStudio("settings"); break;
            case "quit": RequestQuit(); break;
            case "mode:stand": State.SetModeAll(Mode.Stand); break;
            case "mode:row": State.SetModeAll(Mode.Row); break;
            case "mode:corner": State.SetModeAll(Mode.Corner); break;
            case "focus:25": StartFocus(25); break;
            case "focus:50": StartFocus(50); break;
            case "focus:stop": State.StopFocus(); break;
            case "toggle:top":
                State.UpdateSettings(s => s.AlwaysOnTop = !s.AlwaysOnTop);
                ReconfigureWindows();
                break;
            case "toggle:sync":
                State.UpdateSettings(s => s.KeystrokeSync = !s.KeystrokeSync);
                if (State.Data.Settings.KeystrokeSync) StartHook(); else _hook?.Stop();
                break;
            case "toggle:mute":
                State.UpdateSettings(s => s.Mute = !s.Mute);
                Sfx.Mute = State.Data.Settings.Mute;
                break;
        }
        RefreshTray();
    }

    private void StartFocus(int minutes)
    {
        try
        {
            State.StartFocus(minutes);
            if (State.Data.Ocs.All(o => o.Mode != Mode.Row)) State.SetModeAll(Mode.Row);
            Toast(I18nText("toast.focusStart", ("n", minutes)));
        }
        catch (GameRuleException e) { Toast(I18nText(e.Reason)); }
    }

    private string I18nText(string key, params (string, object?)[] args) => args.Length == 0 ? State.I18n.T(key) : State.I18n.T(key, args);

    private void StartHook()
    {
        if (_hook != null) return;
        _hook = new KeyboardHook();
        _hook.KeyPressed += left => _keys.Enqueue(left);
        _hook.Start();
        if (_hook.LastError != null) _warnings.Add(_hook.LastError);
    }

    /// <summary>The command line that launches DeskNest, used for "start at login".</summary>
    public string LaunchCommand()
    {
        string exe = OS.GetExecutablePath().Replace('\\', '/');
        if (OS.HasFeature("editor"))
            return $"\"{exe}\" --path \"{ProjectSettings.GlobalizePath("res://").TrimEnd('/').Replace('\\', '/')}\"";
        return $"\"{exe}\"";
    }

    // ---- frame loop ----------------------------------------------------------------

    public override void _Process(double delta)
    {
        if (_quitting || State == null) return;
        _time += delta;
        State.Tick(delta);

        bool sync = State.Data.Settings.KeystrokeSync;
        int drained = 0;
        while (_keys.TryDequeue(out bool left) && drained++ < 400)
        {
            if (!sync) continue;
            State.OnKeystroke();
            foreach (var overlay in _overlays) overlay.OnKeystroke(left);
        }

        if (_tray != null)
            while (_tray.TryDequeue(out var cmd)) OnTrayCommand(cmd);

        if (_dirty)
        {
            _saveCooldown -= delta;
            if (_saveCooldown <= 0)
            {
                _dirty = false;
                _saveCooldown = 5;
                Save();
            }
        }
        else _saveCooldown = 5;

        if (_time >= _refitAt)
        {
            _refitAt = _time + 5;
            RefitWindows();
        }
        if (_time >= _lightAt)
        {
            _lightAt = _time + 0.25;
            Studio?.TickLight();
        }

        if (_debugLayout >= 0 && _debugLayout-- <= 0)
        {
            _debugLayout = -1;
            Studio?.DumpLayout();
        }
        if (_demoAt >= 0 && _time >= _demoAt)
        {
            _demoAt = -1;
            foreach (var overlay in _overlays) overlay.RunDemo();
        }
        if (_shotPath != null && _shotFrame-- <= 0)
        {
            try
            {
                Viewport target = _shotTarget == "studio" && Studio != null ? Studio.GetViewport() : GetViewport();
                target.GetTexture().GetImage().SavePng(_shotPath);
                GD.Print($"Screenshot saved to {_shotPath}");
            }
            catch (Exception e) { GD.PushWarning($"Screenshot failed: {e.Message}"); }
            _shotPath = null;
        }
        if (_smokeFrame >= 0 && _smokeFrame-- <= 0 && _shotPath == null) FinishSmokeTest();
    }

    public override void _Notification(int what)
    {
        if (what == NotificationWMCloseRequest)
        {
            Save();
            GetTree().Quit();
        }
        else if (what == NotificationExitTree)
        {
            if (State != null) Save();
        }
    }

    // ---- saving ----------------------------------------------------------------------

    public void Save()
    {
        try
        {
            State.Data.LastSeen = State.Clock.NowMs;
            SaveIO.WriteFile(SavePath, State.Data);
            _dirty = false;
        }
        catch (Exception e)
        {
            GD.PushWarning($"Could not save: {e.Message}");
        }
    }

    // ---- commands from UI ----------------------------------------------------------------

    public void OpenStudio(string tab = "", string? ocId = null)
    {
        if (ocId != null) State.SelectOc(ocId);
        Studio.Show(tab);
    }

    public void RequestQuit()
    {
        if (_quitting) return;
        _quitting = true;
        Save();
        _hook?.Dispose();
        _tray?.Dispose();
        GetTree().Quit();
    }

    // ---- settings hooks used by the settings page ------------------------------------------

    public void SetKeystrokeSync(bool on)
    {
        State.UpdateSettings(s => s.KeystrokeSync = on);
        if (on) StartHook();
        else
        {
            _hook?.Stop();
            _hook = null;
        }
        RefreshTray();
    }

    public void SetMute(bool mute)
    {
        State.UpdateSettings(s => s.Mute = mute);
        Sfx.Mute = mute;
        RefreshTray();
    }

    public void SetAlwaysOnTop(bool on)
    {
        State.UpdateSettings(s => s.AlwaysOnTop = on);
        ReconfigureWindows();
        RefreshTray();
    }

    public void SetLaunchAtLogin(bool on)
    {
        State.UpdateSettings(s => s.LaunchAtLogin = on);
        AutoStart.Set(on, LaunchCommand());
    }

    /// <summary>Font size, frame cap and motion settings take effect immediately.</summary>
    public void ApplyDisplaySettings()
    {
        Ui.FontScale = State.Data.Settings.FontSize;
        Engine.MaxFps = State.Data.Settings.MaxFps;
        ApplyOverlaySettings();
        Studio.RebuildAll();
    }

    /// <summary>Push opacity and motion settings to the desktop overlays without touching the studio.</summary>
    public void ApplyOverlaySettings()
    {
        foreach (var overlay in _overlays) overlay.ApplySettings();
    }

    public void OpenSaveFolder() => OS.ShellShowInFileManager(SavePath);

    public void ExportSave(string destination)
    {
        Save();
        System.IO.File.Copy(SavePath, destination, overwrite: true);
    }

    /// <summary>Wipe the save and start a fresh process (the tray icon and hook are released on exit).</summary>
    public void ResetProgress()
    {
        _quitting = true;
        foreach (var name in new[] { "save.json", "save.json.bak", "save.json.tmp" })
        {
            string path = System.IO.Path.Combine(_userDir, name);
            if (System.IO.File.Exists(path)) System.IO.File.Delete(path);
        }
        _hook?.Dispose();
        _tray?.Dispose();
        string exe = OS.GetExecutablePath();
        string[] args = OS.HasFeature("editor")
            ? ["--path", ProjectSettings.GlobalizePath("res://")]
            : [];
        OS.CreateProcess(exe, args, openConsole: false);
        GetTree().Quit();
    }

    /// <summary>Transient message shown on the first character and in the studio.</summary>
    public void Toast(string text)
    {
        if (string.IsNullOrEmpty(text)) return;
        foreach (var overlay in _overlays) overlay.ShowToast(text);
        Studio?.ShowToast(text);
    }

    private void OnGameEvents(IReadOnlyList<GameEvent> events)
    {
        bool structureChanged = false;
        foreach (var e in events)
        {
            switch (e.Kind)
            {
                case EventKind.Milestone when e.Text != null:
                    Toast(I18nText("toast.milestone", ("n", e.Text)));
                    break;
                case EventKind.FocusDone:
                    Toast(I18nText("toast.focusDone", ("n", e.Amount)));
                    structureChanged = true;
                    break;
                case EventKind.Item or EventKind.Capsule:
                    structureChanged = true;
                    break;
            }
        }
        if (structureChanged) RefreshTray();
    }

    // ---- automation used by tests and CI ----------------------------------------------------

    private void FinishSmokeTest()
    {
        Save();
        int views = _overlays.Sum(o => o.GetChildCount());
        GD.Print($"SMOKE OK overlays={_overlays.Count} children={views} ocs={State.Data.Ocs.Count} parts={State.Catalog.Parts.Count} hook={_hook?.IsRunning} tray={_tray?.IsRunning}");
        GetTree().Quit(0);
    }
}
