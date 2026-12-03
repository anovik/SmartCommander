using System;

namespace SmartCommander.Plugins;

// ListLoad ShowFlags, also the lc_newparams parameter of ListSendCommand (listplug.h lcp_*).
// Platform-neutral so the viewer's ViewModel can compute them on any OS.
public static class ListerShowFlags
{
    public const int WrapText = 1;
    public const int FitToWindow = 2;
    public const int FitLargerOnly = 32;
    public const int Center = 64;
    public const int DarkMode = 128;
    public const int DarkModeNative = 256;

    public static int From(bool wrapText, bool fitToWindow, bool fitLargerOnly, bool center, bool darkMode)
    {
        int flags = 0;
        if (wrapText)
        {
            flags |= WrapText;
        }
        if (fitToWindow)
        {
            flags |= FitToWindow;
            // SDK: lcp_fitlargeronly is only ever sent together with lcp_fittowindow.
            if (fitLargerOnly)
            {
                flags |= FitLargerOnly;
            }
        }
        if (center)
        {
            flags |= Center;
        }
        if (darkMode)
        {
            flags |= DarkMode;
            // Native dark controls (e.g. scroll bars) exist from Windows 10 1809.
            if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763))
            {
                flags |= DarkModeNative;
            }
        }
        return flags;
    }
}
