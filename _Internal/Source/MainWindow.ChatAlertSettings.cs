namespace WorkChatMini;

public partial class MainWindow
{
    // Legacy ContextMenu and normal gear navigation share the same page.
    // No second Popup, so the existing Settings back button always works.
    private void OpenChatAlertSettings()
    {
        if (_isExiting) return;
        EnsureSettingsFlyout();
        if (_settingsFlyout is null) return;
        ShowSettingsPage("chat-alerts");
        _settingsFlyout.IsOpen = true;
    }

    private void AddChatAlertSettingsRows()
    {
        // Keep per-service preferences independent, and leave this page open
        // while background WebViews apply notification permissions asynchronously.
        foreach (MiniSite site in AlertSites)
        {
            MiniSite selectedSite = site;
            SettingsSwitch(site.ToString(), ChatAlertPreference(site),
                enabled => { _ = ApplyChatAlertChoiceAsync(selectedSite, enabled); }, IsLocked(site) ? "Locked: no alerts until you unlock it" : null, iconKey: $"{site}PixelIcon");
        }
        SettingsHint("An app that rests is checked every 10 minutes, so a message can be announced that late and a call does not ring. " +
            "To get everything at once, click the app on the Overview page until it stays on. " +
            "Alerts arrive while Tapple is open or in the tray, not while it is stopped.");
    }
}
