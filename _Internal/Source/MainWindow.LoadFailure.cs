using Microsoft.Web.WebView2.Core;

namespace WorkChatMini;

// App views have no toolbar, so a page that failed to load is explained under it, with a Retry.
// Web tabs keep their toolbar and the browser's own error page. Recovery itself is unchanged.
public partial class MainWindow
{
    private MiniSite? _loadNoticeSite;
    private string? _loadNoticeText;

    private static string? DescribeLoadError(CoreWebView2WebErrorStatus status) => status switch
    {
        CoreWebView2WebErrorStatus.HostNameNotResolved => "the address was not found",
        CoreWebView2WebErrorStatus.Disconnected => "the network is disconnected",
        CoreWebView2WebErrorStatus.CannotConnect or CoreWebView2WebErrorStatus.ServerUnreachable => "the server could not be reached",
        CoreWebView2WebErrorStatus.Timeout => "the server took too long to answer",
        CoreWebView2WebErrorStatus.ConnectionAborted or CoreWebView2WebErrorStatus.ConnectionReset => "the connection was interrupted",
        CoreWebView2WebErrorStatus.CertificateCommonNameIsIncorrect or CoreWebView2WebErrorStatus.CertificateExpired or
            CoreWebView2WebErrorStatus.CertificateIsInvalid or CoreWebView2WebErrorStatus.CertificateRevoked =>
            "the secure connection could not be verified",
        _ => null
    };

    private void ReportSiteLoadFailure(MiniSite site, CoreWebView2WebErrorStatus status)
    {
        // A navigation replaced by another one is not something the user has to act on.
        if (status == CoreWebView2WebErrorStatus.OperationCanceled || !IsShownSite(site))
            return;
        ShowSiteLoadNotice(site, DescribeLoadError(status));
    }

    // Called after a switch: a view that gave up while hidden still says so.
    private void RefreshSiteLoadNotice()
    {
        if (_loadNoticeSite is { } shown && !IsShownSite(shown))
            ClearSiteLoadNotice(shown);
        if (_activeSite is not MiniSite.Web and not MiniSite.Story && _siteHealth[_activeSite].State == "Error")
            ShowSiteLoadNotice(_activeSite, null);
    }

    private bool IsShownSite(MiniSite site) => site == _activeSite || IsSplitVisible && _splitSecondarySite == site;

    private void ShowSiteLoadNotice(MiniSite site, string? reason)
    {
        bool retrying = _recoveryScheduledSites.Contains(site);
        string text = $"{site} could not load" + (reason is null ? "." : $": {reason}.") +
            (retrying ? " Trying again shortly." : string.Empty);
        _loadNoticeSite = site;
        _loadNoticeText = text;
        ShowNotice(text, "Retry", () =>
        {
            // The user asked, so automatic recovery gets its full budget again.
            ResetSiteRecovery(site);
            ReloadSite(site);
            return Task.CompletedTask;
        });
    }

    // Only removes the line if it is still this failure; another message may have replaced it.
    private void ClearSiteLoadNotice(MiniSite site)
    {
        if (_loadNoticeSite != site)
            return;
        _loadNoticeSite = null;
        if (NoticeText.Text == _loadNoticeText)
            HideNotice();
    }
}
