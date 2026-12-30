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
            SettingsSwitch(site.ToString(), ChatAlertsKeepAlive(site),
                enabled => { _ = ApplyChatAlertChoiceAsync(selectedSite, enabled); }, iconKey: $"{site}PixelIcon");
        }
        SettingsHint("An app that rests is checked every 10 minutes, so a message can be announced that late and a call does not ring. " +
            "To get everything at once, click the app on the Overview page to keep it on. " +
            "Alerts arrive while Tapple is open or in the tray, not while it is stopped.");
    }
}
