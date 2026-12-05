using System.Runtime.InteropServices;

namespace WorkChatMini;

public partial class MainWindow
{
    private const int DwmUseImmersiveDarkMode = 20;
    private const int DwmWindowCornerPreference = 33;
    private const int DwmCornerRound = 2;

    [DllImport("dwmapi.dll", EntryPoint = "DwmSetWindowAttribute", ExactSpelling = true)]
    private static extern int DwmSetChromeAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    // Windows 11 DWM dark caption / rounded corners; Windows 10 uses native defaults.
    // Failure is cosmetic and never blocks app startup.
    private void TryUseModernWindowChrome() => ApplyDarkChrome(_windowHandle);

    // Secondary windows (companion, updates) get the same caption once their handle exists.
    internal static void UseDarkChrome(System.Windows.Window window) =>
        window.SourceInitialized += (_, _) =>
            ApplyDarkChrome(new System.Windows.Interop.WindowInteropHelper(window).Handle);

    private static void ApplyDarkChrome(IntPtr handle)
    {
        if (handle == IntPtr.Zero || !OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
            return;
        try
        {
            int dark = 1;
            _ = DwmSetChromeAttribute(handle, DwmUseImmersiveDarkMode, ref dark, sizeof(int));
            int corner = DwmCornerRound;
            _ = DwmSetChromeAttribute(handle, DwmWindowCornerPreference, ref corner, sizeof(int));
        }
        catch (DllNotFoundException) { }
        catch (EntryPointNotFoundException) { }
    }
}
