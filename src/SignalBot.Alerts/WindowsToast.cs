#if WINDOWS
using System;
using System.Runtime.Versioning;

namespace SignalBot.Alerts;

/// <summary>
/// Minimal dependency-free balloon notification via System.Windows.Forms.NotifyIcon.
/// Only compiled and reachable on net8.0-windows targets.
/// </summary>
[SupportedOSPlatform("windows")]
internal static class WindowsToast
{
    public static void Show(string title, string body)
    {
        using var icon = new System.Windows.Forms.NotifyIcon
        {
            Icon = System.Drawing.SystemIcons.Information,
            Visible = true,
            BalloonTipTitle = title,
            BalloonTipText = body
        };
        icon.ShowBalloonTip(5000);
    }
}
#endif
