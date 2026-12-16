using System.Text;

namespace DeskNest.Platform;

/// <summary>"Launch at login" through the per-user Run registry key (no admin rights needed).</summary>
public static class AutoStart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "DeskNest";

    public static bool IsSupported => OperatingSystem.IsWindows();

    public static bool IsEnabled
    {
        get
        {
            if (!IsSupported) return false;
            if (Win32.RegOpenKeyExW(Win32.HkeyCurrentUser, RunKey, 0, Win32.KeySetValue, out var key) != 0) return false;
            try
            {
                return Win32.RegQueryValueExW(key, ValueName, 0, out _, null, out var size) == 0 && size > 2;
            }
            finally
            {
                Win32.RegCloseKey(key);
            }
        }
    }

    public static void Set(bool enable, string command)
    {
        if (!IsSupported) return;
        if (Win32.RegCreateKeyExW(Win32.HkeyCurrentUser, RunKey, 0, nint.Zero, Win32.RegOptionNonVolatile, Win32.KeySetValue, nint.Zero, out var key, out _) != 0)
            return;
        try
        {
            if (enable)
            {
                var bytes = Encoding.Unicode.GetBytes(command.Trim() + "\0");
                Win32.RegSetValueExW(key, ValueName, 0, Win32.RegSz, bytes, (uint)bytes.Length);
            }
            else
            {
                Win32.RegDeleteValueW(key, ValueName);
            }
        }
        finally
        {
            Win32.RegCloseKey(key);
        }
    }
}
