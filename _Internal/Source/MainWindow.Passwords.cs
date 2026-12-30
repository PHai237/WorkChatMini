using System.Windows;
using Microsoft.Web.WebView2.Core;
using WpfMessageBox = System.Windows.MessageBox;

namespace WorkChatMini;

// WebView2 can offer to save a password and fill it in later, as Edge does. It asks each time and keeps
// them encrypted in its own profile. Tapple only switches this on or off and never sees a password.
public partial class MainWindow
{
    private void ApplyPasswordSaving(CoreWebView2 core) => 
        core.Settings.IsPasswordAutosaveEnabled = _settings.SavePasswordsEnabled && !core.Profile.IsInPrivateModeEnabled;

    // Every live view of the profile that keeps data; private tabs have their own.
    private IEnumerable<CoreWebView2> LiveCores() => StatusSites.Where(site => site != MiniSite.Web && IsSiteInitialized(site))
        .Select(site => GetWebView(site).CoreWebView2)
        .Concat(_browserTabs.Where(tab => tab.Initialized && !tab.Closing && !tab.Private).Select(tab => tab.WebView.CoreWebView2))
        .OfType<CoreWebView2>();

    private void SetPasswordSaving(bool enabled)
    {
        _settings.SavePasswordsEnabled = enabled;
        _settings.Save();
        foreach (CoreWebView2 core in LiveCores())
            ApplyPasswordSaving(core);
        AppLogger.Info("BROWSER", $"Password saving | enabled={enabled}");
    }

    private void AddPasswordSettingsRows()
    {
        SettingsSwitch("Offer to save passwords", _settings.SavePasswordsEnabled, SetPasswordSaving, "Asks each time, then fills them in for you");
        SettingsAction("Delete saved passwords", () => _ = DeleteSavedPasswordsAsync());
        SettingsHint("Saved passwords are encrypted for your Windows account and stay on this PC. Tapple cannot read or show them. " +
            "Anyone who uses your Windows account can sign in with them.");
    }

    private async Task DeleteSavedPasswordsAsync()
    {
        if (LiveCores().FirstOrDefault() is not { } core)
        {
            ShowNotice("Open an app first, then delete the passwords.");
            return;
        }
        if (WpfMessageBox.Show(this, "Delete every password saved in Tapple? This cannot be undone. You stay signed in where you are now.",
                "Tapple · Passwords", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes)
            return;
        try
        {
            await core.Profile.ClearBrowsingDataAsync(CoreWebView2BrowsingDataKinds.PasswordAutosave);
            AppLogger.Info("BROWSER", "Saved passwords deleted");
            ShowNotice("Saved passwords deleted.");
        }
        catch (Exception ex)
        {
            AppLogger.Warn("BROWSER", $"Saved passwords not deleted | {ex.Message}");
            ShowNotice("The passwords could not be deleted. Try again.");
        }
    }
}
