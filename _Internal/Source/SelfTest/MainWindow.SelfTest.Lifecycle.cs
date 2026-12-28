using System.ComponentModel;

namespace WorkChatMini;

// Windows session end (shut down, restart, sign out). The in-app case checks the close policy;
// the "lifecycle" mode waits for _Internal/Updater/Test-SessionEnd.ps1 to send the real
// WM_QUERYENDSESSION / WM_ENDSESSION messages and then end the process the way Windows may.
public partial class MainWindow
{
    internal const string LifecycleReadyLogText = "Lifecycle ready for session-end messages";
    private static readonly TimeSpan LifecycleWaitLimit = TimeSpan.FromSeconds(90);

    private Task VerifySessionEndClosePolicySelfTest()
    {
        Require(SessionLifecycle.ShouldHideToTrayOnClose(appExiting: false, sessionEnding: false),
            "A normal close no longer hides WorkChat to the tray.");
        Require(!SessionLifecycle.ShouldHideToTrayOnClose(appExiting: true, sessionEnding: false),
            "Exit from the tray menu would hide to the tray instead of exiting.");
        Require(!SessionLifecycle.ShouldHideToTrayOnClose(appExiting: false, sessionEnding: true),
            "Windows ending the session would hide WorkChat to the tray.");

        Require(SessionLifecycle.IsSessionEndMessage(SessionLifecycle.WmEndSession, new IntPtr(1)),
            "WM_ENDSESSION(TRUE) is not recognised as the end of the session.");
        Require(!SessionLifecycle.IsSessionEndMessage(SessionLifecycle.WmEndSession, IntPtr.Zero),
            "WM_ENDSESSION(FALSE) (shutdown cancelled) is treated as the end of the session.");
        Require(!SessionLifecycle.IsSessionEndMessage(SessionLifecycle.WmQueryEndSession, new IntPtr(1)),
            "A query alone is treated as the end of the session.");
        Require(SessionLifecycle.DescribeEndSessionFlags(IntPtr.Zero) == "shutdown" &&
                SessionLifecycle.DescribeEndSessionFlags(new IntPtr(1)) == "closeapp" &&
                SessionLifecycle.DescribeEndSessionFlags(new IntPtr(unchecked((int)0x80000000))) == "logoff",
            "Session-end reasons are described wrongly.");

        // The real Closing handler, while Windows ends the session: the close must go through.
        Require(!SessionLifecycle.IsEnding, "A previous case left the session marked as ending.");
        try
        {
            Require(SessionLifecycle.TryBegin("selftest"), "The session end did not start.");
            Require(!SessionLifecycle.TryBegin("selftest-again"), "The session-end save could run twice.");
            var during = new CancelEventArgs();
            MainWindow_Closing(this, during);
            Require(!during.Cancel, "The window refused to close while Windows ends the session.");
            Require(IsVisible, "The window was hidden to the tray while Windows ends the session.");
        }
        finally
        {
            SessionLifecycle.ResetForSelfTest();
        }

        // And without a session end, the same handler keeps the app running in the tray.
        var normal = new CancelEventArgs();
        MainWindow_Closing(this, normal);
        Require(normal.Cancel, "A normal close was not cancelled; the app would exit.");
        Require(!IsVisible, "A normal close did not hide the window.");
        return Task.CompletedTask;
    }

    // Lifecycle mode: no cases run. The app stays up until the test script ends the session.
    private async Task WaitForSessionEndMessagesAsync()
    {
        CrashDiagnostics.UpdateContext("SelfTest", string.Empty, "lifecycle-waiting");
        _settings.Save();   // A queued settings write, like a real session has.
        AppLogger.Info("SELFTEST", LifecycleReadyLogText);
        await Task.Delay(LifecycleWaitLimit);
        if (SessionLifecycle.IsEnding)
            return;
        AppLogger.Warn("SELFTEST", "Lifecycle mode got no session-end message; exiting");
        _isExiting = true;
        System.Windows.Application.Current.Shutdown(2);
    }
}
