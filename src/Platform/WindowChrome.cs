using Godot;

namespace DeskNest.Platform;

/// <summary>
/// Window tweaks Godot has no switch for on Windows: hide from the taskbar and Alt-Tab,
/// never steal focus, and pass clicks through everywhere except where a character is drawn.
/// </summary>
public static class WindowChrome
{
    public static bool IsSupported => OperatingSystem.IsWindows();

    public static nint HandleOf(Window window) =>
        IsSupported ? (nint)DisplayServer.WindowGetNativeHandle(DisplayServer.HandleType.WindowHandle, (int)window.GetWindowId()) : 0;

    /// <summary>Tool window: no taskbar button, no Alt-Tab entry, and clicks do not activate it.</summary>
    public static void MakeToolWindow(nint hwnd)
    {
        if (!IsSupported || hwnd == 0) return;
        long style = (long)Win32.GetWindowLongPtr(hwnd, Win32.GwlExStyle);
        style |= Win32.WsExToolWindow | Win32.WsExNoActivate;
        style &= ~Win32.WsExAppWindow;
        Win32.SetWindowLongPtr(hwnd, Win32.GwlExStyle, (nint)style);
        Win32.SetWindowPos(hwnd, nint.Zero, 0, 0, 0, 0, Win32.SwpNoMove | Win32.SwpNoSize | Win32.SwpNoZOrder | Win32.SwpFrameChanged | Win32.SwpNoActivate);
    }

    /// <summary>
    /// Show or hide the window's taskbar button. Windows only notices the style change on the next
    /// show, so the window is hidden and shown again; callers do this on an explicit setting change.
    /// </summary>
    public static void SetTaskbarButton(nint hwnd, bool show)
    {
        if (!IsSupported || hwnd == 0) return;
        long style = (long)Win32.GetWindowLongPtr(hwnd, Win32.GwlExStyle);
        style = show ? (style | Win32.WsExAppWindow) & ~Win32.WsExToolWindow : (style & ~Win32.WsExAppWindow) | Win32.WsExToolWindow;
        Win32.SetWindowLongPtr(hwnd, Win32.GwlExStyle, (nint)style);
        Win32.ShowWindow(hwnd, Win32.SwHide);
        Win32.ShowWindow(hwnd, Win32.SwShowNoActivate);
    }

    public static void SetTopmost(nint hwnd, bool topmost)
    {
        if (!IsSupported || hwnd == 0) return;
        Win32.SetWindowPos(hwnd, topmost ? Win32.HwndTopmost : nint.Zero, 0, 0, 0, 0,
            Win32.SwpNoMove | Win32.SwpNoSize | Win32.SwpNoActivate);
    }

    /// <summary>WS_EX_TRANSPARENT makes the whole window invisible to the mouse; toggled per frame as the cursor moves.</summary>
    public static void SetClickThrough(nint hwnd, bool passthrough)
    {
        if (!IsSupported || hwnd == 0) return;
        long style = (long)Win32.GetWindowLongPtr(hwnd, Win32.GwlExStyle);
        long wanted = passthrough ? style | Win32.WsExTransparent : style & ~Win32.WsExTransparent;
        if (wanted == style) return;
        Win32.SetWindowLongPtr(hwnd, Win32.GwlExStyle, (nint)wanted);
    }

    public static bool IsClickThrough(nint hwnd)
    {
        if (!IsSupported || hwnd == 0) return false;
        return ((long)Win32.GetWindowLongPtr(hwnd, Win32.GwlExStyle) & Win32.WsExTransparent) != 0;
    }

    /// <summary>Un-minimize and raise a normal window (the studio) without forcing focus forever.</summary>
    public static void BringToFront(nint hwnd)
    {
        if (!IsSupported || hwnd == 0) return;
        if (Win32.IsIconic(hwnd)) Win32.ShowWindow(hwnd, Win32.SwRestore);
        Win32.SetForegroundWindow(hwnd);
    }

    public static void HideFromCapture(Window window, bool hide)
    {
        // Keeps characters out of screen sharing when the user wants that.
        window.ExcludeFromCapture = hide;
    }
}
