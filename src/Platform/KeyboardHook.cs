using System.Collections.Concurrent;
using System.Runtime.InteropServices;

namespace DeskNest.Platform;

/// <summary>
/// Counts keystrokes system-wide so characters can type along with the user.
///
/// Privacy by construction: the hook only ever decides whether a key sits on the left or
/// the right half of the keyboard. The key itself is never stored, logged or passed on,
/// and only the timing of the press reaches the game. Nothing is sent over the network.
/// </summary>
public sealed class KeyboardHook : IDisposable
{
    /// <summary>Pressed the left half of the keyboard (QWERTASDFG...).</summary>
    public event Action<bool>? KeyPressed;

    private readonly ConcurrentQueue<bool> _queue = new();
    private Win32.HookProc? _proc;
    private nint _hook;
    private uint _threadId;
    private Thread? _thread;
    private volatile bool _stopping;

    public bool IsRunning { get; private set; }
    public string? LastError { get; private set; }

    public void Start()
    {
        if (!OperatingSystem.IsWindows() || _thread != null) return;
        _stopping = false;
        _thread = new Thread(Run) { IsBackground = true, Name = "DeskNest.KeyboardHook" };
        _thread.Start();
    }

    private void Run()
    {
        _threadId = Win32.GetCurrentThreadId();
        _proc = Callback;
        _hook = Win32.SetWindowsHookExW(Win32.WhKeyboardLl, _proc, Win32.GetModuleHandleW(null), 0);
        if (_hook == nint.Zero)
        {
            LastError = $"SetWindowsHookEx failed with error {Marshal.GetLastWin32Error()}.";
            return;
        }
        IsRunning = true;
        // Low level hooks need a message loop on the thread that installed them.
        while (Win32.GetMessageW(out var msg, nint.Zero, 0, 0) > 0)
        {
            Win32.TranslateMessage(ref msg);
            Win32.DispatchMessageW(ref msg);
        }
        Win32.UnhookWindowsHookEx(_hook);
        _hook = nint.Zero;
        IsRunning = false;
    }

    public void Stop()
    {
        if (_thread == null || _stopping) return;
        _stopping = true;
        if (_threadId != 0) Win32.PostThreadMessageW(_threadId, Win32.WmQuit, UIntPtr.Zero, nint.Zero);
        _thread.Join(TimeSpan.FromSeconds(2));
        _thread = null;
    }

    /// <summary>Deliver everything queued since the last call, on the main thread.</summary>
    public void Pump()
    {
        var handler = KeyPressed;
        if (handler == null)
        {
            _queue.Clear();
            return;
        }
        int n = 0;
        while (_queue.TryDequeue(out bool left) && n++ < 512) handler(left);
    }

    private nint Callback(int nCode, nint wParam, nint lParam)
    {
        if (nCode >= 0 && (wParam == (nint)Win32.WmKeyDown || wParam == (nint)Win32.WmSysKeyDown))
        {
            var info = Marshal.PtrToStructure<Win32.KbdLlHookStruct>(lParam);
            // Ignore synthetic input (shortcuts, macro tools) so we never feed back into ourselves.
            if ((info.flags & Win32.LlkhfInjected) == 0 && _queue.Count < 256)
                _queue.Enqueue(IsLeftSide(info.vkCode));
        }
        return Win32.CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    /// <summary>Physical half of the keyboard for a virtual-key code.</summary>
    internal static bool IsLeftSide(uint vk)
    {
        if (vk is >= 0x31 and <= 0x36) return true;                 // 1-6
        if (vk is 0x37 or 0x38 or 0x39 or 0x30) return false;        // 7 8 9 0
        if (vk is >= 0x60 and <= 0x6F) return vk is 0x60 or 0x61 or 0x62 or 0x64 or 0x65 or 0x66 or 0x4B or 0x4C or 0x4D or 0x4F; // numpad by column
        if (vk is 0x21 or 0x24 or 0x25 or 0x26) return true;         // PgUp Home Left Up
        if (vk is 0x22 or 0x23 or 0x27 or 0x28) return false;        // PgDn End Right Down
        return vk switch
        {
            0x51 or 0x57 or 0x45 or 0x52 or 0x54 => true,           // Q W E R T
            0x59 or 0x55 or 0x49 or 0x4F or 0x50 => false,          // Y U I O P
            0x41 or 0x53 or 0x44 or 0x46 or 0x47 => true,           // A S D F G
            0x48 or 0x4A or 0x4B or 0x4C => false,                  // H J K L
            0x5A or 0x58 or 0x43 or 0x56 or 0x42 => true,           // Z X C V B
            0x4E or 0x4D => false,                                  // N M
            0x09 or 0x14 or 0xA0 or 0xA2 or 0xA1 => true,           // Tab Caps LShift LCtrl LAlt
            0x0D or 0x08 or 0xA3 or 0xA4 or 0xA5 => false,          // Enter Backspace RCtrl RShift RAlt
            0x1B or 0x2C or 0x90 => false,                          // Esc PrintScreen NumLock
            0xBE or 0xBC or 0xBF or 0xBD or 0xBB => false,          // . , / - =
            0xDB or 0xDC or 0xDD or 0xDE => false,                  // [ \ ] '
            0xC0 => true,                                           // `
            0x20 => false,                                          // Space (thumbs: the right one counts)
            0x03 or 0x04 or 0x05 or 0x06 => true,                   // Cancel, middle/x buttons
            _ => false,
        };
    }

    public void Dispose() => Stop();
}
