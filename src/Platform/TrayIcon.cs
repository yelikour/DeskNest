using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace DeskNest.Platform;

/// <summary>One entry of the tray menu. Checked items render with a tick.</summary>
public sealed record TrayItem(string Id, string Text, bool Enabled = true, bool Checked = false, bool SeparatorBefore = false);

/// <summary>
/// System tray icon on Windows. Runs its own hidden message window on a dedicated thread;
/// commands are queued and drained on the main thread with <see cref="TryDequeue"/>.
/// </summary>
public sealed class TrayIcon : IDisposable
{
    public const string OpenCommand = "open";

    private readonly ConcurrentQueue<string> _commands = new();
    private volatile List<TrayItem> _items = [];
    private volatile string _tooltip = "DeskNest";
    private Win32.WndProc? _proc;
    private Thread? _thread;
    private uint _threadId;
    private nint _wnd;
    private nint _icon;
    private bool _added;

    public bool IsRunning { get; private set; }
    public string? LastError { get; private set; }

    /// <param name="iconPng">PNG bytes of the tray icon (16..48 px).</param>
    public void Start(byte[] iconPng)
    {
        if (!OperatingSystem.IsWindows() || _thread != null) return;
        _thread = new Thread(() => Run(iconPng)) { IsBackground = true, Name = "DeskNest.Tray" };
        _thread.Start();
    }

    private void Run(byte[] iconPng)
    {
        _threadId = Win32.GetCurrentThreadId();
        _proc = WndProc;
        var hInstance = Win32.GetModuleHandleW(null);
        var wc = new Win32.WndClassW
        {
            style = 0,
            lpfnWndProc = _proc,
            hInstance = hInstance,
            hCursor = Win32.LoadCursorW(nint.Zero, new nint(32512)),
            lpszClassName = "DeskNestTrayWindow",
        };
        Win32.RegisterClassW(ref wc);
        _wnd = Win32.CreateWindowExW(0, "DeskNestTrayWindow", "DeskNest tray", 0, 0, 0, 0, 0,
            Win32.HwndMessageParent, nint.Zero, hInstance, nint.Zero);
        if (_wnd == nint.Zero)
        {
            LastError = $"CreateWindowEx failed with error {Marshal.GetLastWin32Error()}.";
            return;
        }

        _icon = Win32.CreateIconFromResourceEx(iconPng, (uint)iconPng.Length, true, 0x00030000, 0, 0, 0);
        var data = Data();
        _added = Win32.Shell_NotifyIconW(Win32.NimAdd, ref data);
        if (!_added) LastError = $"Shell_NotifyIcon failed with error {Marshal.GetLastWin32Error()}.";
        IsRunning = true;

        while (Win32.GetMessageW(out var msg, nint.Zero, 0, 0) > 0)
        {
            Win32.TranslateMessage(ref msg);
            Win32.DispatchMessageW(ref msg);
        }

        if (_added) Win32.Shell_NotifyIconW(Win32.NimDelete, ref data);
        Win32.DestroyWindow(_wnd);
        if (_icon != nint.Zero) Win32.DestroyIcon(_icon);
        _wnd = nint.Zero;
        IsRunning = false;
    }

    private Win32.NotifyIconData Data()
    {
        var tip = _tooltip;
        return new Win32.NotifyIconData
        {
            cbSize = (uint)Marshal.SizeOf<Win32.NotifyIconData>(),
            hWnd = _wnd,
            uID = 1,
            uFlags = Win32.NifMessage | Win32.NifIcon | Win32.NifTip,
            uCallbackMessage = Win32.WmApp,
            hIcon = _icon,
            szTip = tip.Length > 127 ? tip[..127] : tip,
            szInfo = "",
            szInfoTitle = "",
        };
    }

    private nint WndProc(nint hWnd, uint msg, UIntPtr wParam, nint lParam)
    {
        if (msg == Win32.WmDestroy)
        {
            Win32.PostQuitMessage(0);
            return nint.Zero;
        }
        if (msg == Win32.WmApp)
        {
            long lp = lParam;
            uint mouse = (uint)(lp & 0xFFFF);
            if (mouse is Win32.WmLButtonUp or Win32.WmLButtonDblClk)
            {
                _commands.Enqueue(OpenCommand);
            }
            else if (mouse is Win32.WmRButtonDown or Win32.WmNcRButtonUp)
            {
                ShowMenu(hWnd);
            }
            return nint.Zero;
        }
        return Win32.DefWindowProcW(hWnd, msg, wParam, lParam);
    }

    private void ShowMenu(nint hWnd)
    {
        var items = _items;
        var menu = Win32.CreatePopupMenu();
        try
        {
            uint id = 1;
            for (int i = 0; i < items.Count; i++)
            {
                var it = items[i];
                if (it.SeparatorBefore) Win32.InsertMenuW(menu, Win32.MfByPosition, Win32.MfSeparator, UIntPtr.Zero, null);
                uint flags = Win32.MfByPosition | Win32.MfString | (it.Checked ? Win32.MfChecked : 0) | (it.Enabled ? 0 : Win32.MfGrayed);
                Win32.InsertMenuW(menu, Win32.MfByPosition, flags, (UIntPtr)id++, it.Text);
            }
            // The menu needs a foreground window to close when the user clicks elsewhere.
            Win32.SetForegroundWindow(hWnd);
            Win32.GetCursorPos(out var pt);
            int cmd = Win32.TrackPopupMenu(menu, Win32.TpmRightButton | Win32.TpmReturnCmd | Win32.TpmBottomAlign | Win32.TpmLeftAlign | Win32.TpmNoNotify,
                pt.X, pt.Y, 0, hWnd, nint.Zero) & 0xFFFF;
            if (cmd >= 1 && cmd <= items.Count) _commands.Enqueue(items[(int)cmd - 1].Id);
        }
        finally
        {
            Win32.DestroyMenu(menu);
        }
    }

    /// <summary>Replace the menu snapshot. Call this on the main thread whenever state changes.</summary>
    public void SetMenu(IReadOnlyList<TrayItem> items) => _items = [.. items];

    public void SetTooltip(string tooltip)
    {
        _tooltip = string.IsNullOrEmpty(tooltip) ? "DeskNest" : tooltip;
        if (!IsRunning) return;
        var data = Data();
        Win32.Shell_NotifyIconW(Win32.NimModify, ref data);
    }

    /// <summary>Show a balloon tip above the icon (best effort; Windows may suppress it).</summary>
    public void ShowBalloon(string title, string text)
    {
        if (!IsRunning) return;
        var data = Data();
        data.uFlags |= Win32.NifInfo;
        data.szInfoTitle = title.Length > 63 ? title[..63] : title;
        data.szInfo = text.Length > 255 ? text[..255] : text;
        data.dwInfoFlags = 1; // NIIF_INFO
        Win32.Shell_NotifyIconW(Win32.NimModify, ref data);
    }

    public bool TryDequeue(out string command) => _commands.TryDequeue(out command!);

    public void Dispose()
    {
        if (_thread == null) return;
        if (_threadId != 0) Win32.PostThreadMessageW(_threadId, Win32.WmQuit, UIntPtr.Zero, nint.Zero);
        _thread.Join(TimeSpan.FromSeconds(2));
        _thread = null;
    }
}
