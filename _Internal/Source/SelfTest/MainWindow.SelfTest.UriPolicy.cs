using Microsoft.Web.WebView2.Core;

namespace WorkChatMini;

public partial class MainWindow
{
    // Every URI here is made up. Hand-over goes to a recording fake, so nothing is ever launched.
    private Task VerifyPageUriPolicySelfTest()
    {
        string?[] rejected =
        {
            null, "", "   ", "\t", " https://example.test/", "https://example.test/ ",
            "\u00A0https://example.test/", "https://exa\nmple.test/", "https://example.test/\r\nx",
            "https://example.test/\0", "wcm-selftest:a\tb",
            "https://", "https:", "http:example.test", "https:/example.test", "https:\\\\example.test",
            "https://exa mple.test/", "example.test", "www.example.test/path", "relative.html",
            "/relative/path", "//example.test/path", "?q=1", "#fragment", ":missing", "1abc:x",
            "C:\\Windows\\probe.txt", "c:/probe", "\\\\server\\share\\probe",
            "file:///C:/probe.txt", "FILE://server/share/probe", "file://messenger.com/share/probe",
            "javascript:alert(1)", "JaVaScRiPt:void(0)", "vbscript:probe"
        };
        string[] web =
        {
            "http://example.test", "https://example.test/", "HTTPS://EXAMPLE.TEST/PATH",
            "hTtP://example.test:8080/a?b=1#c", "https://[::1]:8443/", "https://user@example.test/",
            "https://example.test/a%20b?q=x%26y", "https://tiếng-việt.example.test/đường-dẫn",
            "https://accounts.example.test/o/oauth2/auth?redirect_uri=https%3A%2F%2Fapp.example.test%2Fcb&state=abc"
        };
        string[] pageContent =
        {
            "about:blank", "ABOUT:blank", "blob:https://example.test/00000000-0000", "data:text/plain,hello there"
        };
        string[] external =
        {
            "wcm-selftest:probe", "WCM-SelfTest://probe", "wcm-selftest://messenger.com/probe",
            "mailto:someone@example.invalid", "tel:+000000", "ftp://facebook.com/probe",
            "ms-wcm-selftest:probe?x=1"
        };

        var handedOver = new List<string>();
        void Expect(string? value, PageUriKind expected)
        {
            string label = value is null ? "(null)" : Uri.EscapeDataString(value);
            if (PageUriPolicy.Classify(value) != expected)
                throw new InvalidOperationException($"URI classified as {PageUriPolicy.Classify(value)}, expected {expected}: {label}");
            if (PageUriPolicy.IsWeb(value) != (expected == PageUriKind.Web) ||
                WorkChatCompanionPolicy.IsSafeWebNavigation(value) != (expected == PageUriKind.Web))
                throw new InvalidOperationException($"Pinned or companion web rule disagrees with the policy: {label}");

            handedOver.Clear();
            bool result = PageUriPolicy.TryHandToWebView2(value, handedOver.Add);
            bool shouldHandOver = expected == PageUriKind.ExternalApp;
            if (result != shouldHandOver || handedOver.Count != (shouldHandOver ? 1 : 0) ||
                (shouldHandOver && handedOver[0] != value))
                throw new InvalidOperationException($"External hand-over rule failed: {label}");
        }

        foreach (string? value in rejected) Expect(value, PageUriKind.Rejected);
        foreach (string value in web) Expect(value, PageUriKind.Web);
        foreach (string value in pageContent) Expect(value, PageUriKind.PageContent);
        foreach (string value in external) Expect(value, PageUriKind.ExternalApp);

        // Web popups from app views: app pages reach their app, sign-in steps stay linked to the
        // page that opened them, and look-alike hosts are ordinary websites.
        (string Uri, LinkAction Action, LinkApp App)[] routes =
        {
            ("https://www.messenger.com/groupcall/probe", LinkAction.OpenInApp, LinkApp.Messenger),
            ("https://fb.com/probe", LinkAction.OpenInApp, LinkApp.Facebook),
            ("https://youtu.be/probe", LinkAction.OpenInApp, LinkApp.YouTube),
            ("https://www.youtube.com/watch?v=probe", LinkAction.OpenInApp, LinkApp.YouTube),
            ("https://chat.zalo.me/", LinkAction.OpenInApp, LinkApp.Zalo),
            ("https://m.facebook.com/dialog/oauth?client_id=0", LinkAction.PopupTab, LinkApp.None),
            ("https://discord.com/oauth2/authorize?client_id=0", LinkAction.PopupTab, LinkApp.None),
            ("https://accounts.google.com/o/oauth2/v2/auth?client_id=0", LinkAction.PopupTab, LinkApp.None),
            ("https://messenger.com.example.test/", LinkAction.OpenInWeb, LinkApp.None),
            ("https://notfacebook.com/", LinkAction.OpenInWeb, LinkApp.None),
            ("https://discord.com@example.test/", LinkAction.OpenInWeb, LinkApp.None)
        };
        foreach ((string uri, LinkAction action, LinkApp app) in routes)
        {
            LinkDecision decision = LinkRouter.Decide(new LinkRequest(
                LinkSurface.PinnedApp, LinkApp.None, null, uri, Popup: true, UserInitiated: true));
            if (!PageUriPolicy.IsWeb(uri) || decision != new LinkDecision(action, app))
                throw new InvalidOperationException($"App popup route changed: {uri} -> {decision.Action}/{decision.Destination}");
        }
        return Task.CompletedTask;
    }

    // Runs a real, offline WebView2 popup through the pinned-app handler. The scheme is not
    // registered on any machine and the policy must stop it before anything else happens.
    private async Task VerifyPinnedPopupBlockingSelfTest()
    {
        if (_webEnvironment is null)
            throw new InvalidOperationException("WebView2 environment is not ready.");

        var view = new Microsoft.Web.WebView2.Wpf.WebView2();
        BrowserWebViewHost.Children.Add(view);
        try
        {
            await view.EnsureCoreWebView2Async(_webEnvironment);
            CoreWebView2 core = view.CoreWebView2;
            var loaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            core.NavigationCompleted += (_, _) => loaded.TrySetResult();
            core.NavigateToString("<!doctype html><title>popup probe</title>");
            await loaded.Task.WaitAsync(TimeSpan.FromSeconds(8));

            var popup = new TaskCompletionSource<(bool UserInitiated, bool Handled)>(TaskCreationOptions.RunContinuationsAsynchronously);
            core.NewWindowRequested += (_, e) =>
            {
                Core_NewWindowRequested(MiniSite.Discord, e);
                popup.TrySetResult((e.IsUserInitiated, e.Handled));
            };
            int blockedBefore = _popupsBlockedByUriPolicy;
            int tabsBefore = _browserTabs.Count;
            MiniSite siteBefore = _activeSite;
            await core.CallDevToolsProtocolMethodAsync("Runtime.evaluate",
                "{\"expression\":\"window.open('wcm-selftest://messenger.com/probe'); 0\",\"userGesture\":true}");
            (bool userInitiated, bool handled) = await popup.Task.WaitAsync(TimeSpan.FromSeconds(8));

            if (!userInitiated || !handled || _popupsBlockedByUriPolicy != blockedBefore + 1)
                throw new InvalidOperationException($"Pinned popup was not stopped by the policy | userInitiated={userInitiated} | handled={handled}");
            if (_browserTabs.Count != tabsBefore || _activeSite != siteBefore)
                throw new InvalidOperationException("Blocked popup still changed the visible surface.");
        }
        finally
        {
            BrowserWebViewHost.Children.Remove(view);
            view.Dispose();
        }
    }
}
