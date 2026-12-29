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
        SettingsRule();
        SettingsSwitch("Rest idle chat apps", _settings.ChatRestEnabled, SetChatRest, "Closes after 10 minutes, checks every 10");
        SettingsHint("Resting saves RAM, but a message can be announced 10 minutes late and a call to a resting app does not ring. " +
            "Alerts arrive while Tapple is open or in the tray, not while it is stopped.");
    }
}
