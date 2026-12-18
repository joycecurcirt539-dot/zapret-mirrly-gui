using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Windows.UI.ViewManagement;

namespace ZapretMirrlyGUI.Services;

/// <summary>
/// OS-integrated accessibility helpers for reduced motion and screen reader live announcements.
/// </summary>
public static class AccessibilityService
{
    private static readonly UISettings _uiSettings = new();

    public static bool AreAnimationsEnabled()
    {
        try
        {
            return _uiSettings.AnimationsEnabled;
        }
        catch
        {
            return true;
        }
    }

    public static void Announce(
        UIElement? anchor,
        string? message,
        AutomationNotificationProcessing processing = AutomationNotificationProcessing.MostRecent)
    {
        if (anchor == null || string.IsNullOrWhiteSpace(message)) return;
        try
        {
            var peer = FrameworkElementAutomationPeer.FromElement(anchor)
                       ?? FrameworkElementAutomationPeer.CreatePeerForElement(anchor);
            peer?.RaiseNotificationEvent(
                AutomationNotificationKind.Other,
                processing,
                message,
                "MirrlyStatusAnnouncement");
        }
        catch
        {
            // Screen-reader bridge may not be attached on headless builds.
        }
    }
}
