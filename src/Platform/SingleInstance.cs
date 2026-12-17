using System.Security.Cryptography;
using System.Text;

namespace DeskNest.Platform;

/// <summary>
/// One DeskNest per desktop: a second copy would add a second tray icon and a second keyboard
/// hook, and both would fight over the same save. The first process to take the mutex wins;
/// any later one exits. The key includes the user folder and the edition, so a test run with a
/// scratch folder, or the demo next to the full game, never trips over a running copy.
/// </summary>
public static class SingleInstance
{
    private static Mutex? _mutex;

    /// <summary>Name of the mutex for a given user folder and edition.</summary>
    public static string KeyFor(string userDir, string edition)
    {
        string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(System.IO.Path.GetFullPath(userDir).TrimEnd('\\', '/').ToUpperInvariant())))[..16];
        return "DeskNest." + edition + "." + hash;
    }

    /// <summary>True when this process is the only one for <paramref name="key"/>; false when another copy already runs.</summary>
    public static bool Acquire(string key)
    {
        if (!OperatingSystem.IsWindows()) return true;
        _mutex = new Mutex(initiallyOwned: true, @"Local\" + key, out bool createdNew);
        if (createdNew) return true;
        _mutex.Dispose();
        _mutex = null;
        return false;
    }
}
